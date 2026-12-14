using System.Text.Json;
using System.Text.RegularExpressions;
using FakeItEasy;
using Microsoft.Extensions.Caching.Memory;
using WALE.ProcessFile.Core.Configuration;
using WALE.ProcessFile.Core.Enums;
using WALE.ProcessFile.Core.Helpers;
using WALE.ProcessFile.Core.Helpers;
using WALE.ProcessFile.Core.Interfaces;
using WALE.ProcessFile.Core.Models.Dms;
using WALE.ProcessFile.Database.PostgreSQL.Services;
using WALE.ProcessFile.Services.Cache;
using WALE.ProcessFile.Services.Docnet;
using WALE.ProcessFile.Services.Output;
using WALE.ProcessFile.Services.PdfPig;
using WALE.ProcessFile.Services.Services;
using WALE.ProcessFile.Services.Tesseract;
using WRADI.Core.AbstractionLicence.Interfaces;
using WRADI.Database.PostgreSQL.AbstractionLicence.Services;
using WRADI.DocumentType.AbstractionLicence.Configuration;
using WRADI.DocumentType.AbstractionLicence.Converters;
using WRADI.DocumentType.AbstractionLicence.Interfaces;
using WRADI.DocumentType.AbstractionLicence.Services;
using WRADI.Services.AbstractionLicence.Tests.Config;
using WRADI.Services.AbstractionLicence.Tests.Helper;
using WRADI.Services.Cache.AbstractionLicence;
using WRADI.Services.Output.AbstractionLicence;
using Xunit.Abstractions;
using WALE.ProcessFile.Tests.Shared;

namespace WRADI.Services.AbstractionLicence.Tests.IntegrationTests;

/// Scores the aggregate/individual split against a hand-labelled golden set held outside
/// the repo, the way Wr51GroundTruthAccuracyTests does for WR51.
public class AbstractionLicenceAggregateGroundTruthTests(ITestOutputHelper testOutputHelper)
{
    static AbstractionLicenceAggregateGroundTruthTests()
    {
        var realCacheService = new FileSystemCacheService(TestConfig.CacheFolder);
        var realAbsLicCacheService = new FileSystemAbstractionLicenceCacheService(TestConfig.CacheFolder);
        var realAbsLicOutputService = new FileSystemAbstractionLicenceOutputService(TestConfig.CacheFolder);

        (CacheService, AbsLicCacheService, AbsLicOutputService) = GeneralTestsHelper.GetFakeCacheService(
            realCacheService,
            realAbsLicCacheService,
            realAbsLicOutputService,
            [],
            []);

        // The file-system cache throws on an impoundment lookup, taking the whole document down
        // with it, so answer that one call from the database - local NALD holds them.
        A.CallTo(() => AbsLicCacheService.GetNaldImpoundmentLicenceAsync(A<string>._, A<int>._))
            .ReturnsLazily(call => DatabaseCacheService.GetNaldImpoundmentLicenceAsync(
                (string)call.Arguments[0]!,
                (int)call.Arguments[1]!));

        NaldDataLookupService = new NaldDataLookupService(
            AbsLicCacheService,
            AbsLicOutputService,
            new MemoryCache(new MemoryCacheOptions()));

        OcrServices = OcrAvailable
            ?
            [
                new TesseractOcrDataExtractorService(
                    TestConfig.TesseractPath, PageSegMode.SparseTextOsd, CacheService, OutputService,
                    TestConfig.DotnetPath, TestConfig.TesseractExeName, TestConfig.TesseractExeDirectory),
                new TesseractOcrDataExtractorService(
                    TestConfig.TesseractPath, PageSegMode.Auto, CacheService, OutputService,
                    TestConfig.DotnetPath, TestConfig.TesseractExeName, TestConfig.TesseractExeDirectory)
            ]
            : [];
    }

    private static readonly ICacheService CacheService;
    private static readonly IAbstractionLicenceCacheService AbsLicCacheService;
    private static readonly IAbstractionLicenceOutputService AbsLicOutputService;
    private static readonly INaldDataLookupService NaldDataLookupService;
    private static readonly IOutputService OutputService = new FileSystemOutputService("Output/");
    private static readonly INoOcrPdfDocumentService DocumentService = new PdfPigNoOcrPdfDocumentService();

    private static readonly INoOcrAlternativePdfDocumentService DocnetAlternativeDocumentService =
        new DocnetNoOcrAlternativePdfDocumentService();

    private static readonly IMessageQueueService MessageQueueService = A.Fake<IMessageQueueService>();

    // A third of this set is scanned with no text layer, so Tesseract is not optional. Azure
    // AI Vision is left out deliberately - it is metered and the run loops the whole set.
    // Assigned in the static constructor: field initialisers run first, so one here would
    // capture CacheService while it is still null and every OCR call would throw.
    private static readonly List<IOcrDataExtractorService> OcrServices;

    private readonly IPdfDataExtractorService _pdfDataExtractor = new PdfDataExtractorService(
        new PdfPigNoOcrDataExtractorService(),
        OcrServices,
        CacheService,
        OutputService,
        DocumentService,
        DocnetAlternativeDocumentService,
        MessageQueueService);

    private static readonly NpgsqlDataSourceProvider NpgsqlDataSourceProvider =
        new(TestConfig.PostgresHost,
            TestConfig.PostgresPort,
            TestConfig.PostgresDbName,
            TestConfig.PostgresUsername,
            TestConfig.PostgresPassword);

    private static IAbstractionLicenceDatabaseReadService ReadService =>
        new PostgresAbstractionLicenceReadService(NpgsqlDataSourceProvider);

    private static readonly IAbstractionLicenceCacheService DatabaseCacheService =
        new DatabaseAbstractionLicenceCacheService(ReadService, null!);

    private static string GroundTruthFolder => $"{TestConfig.PdfFolder}/truth-abstraction-licence";

    // A missing or stale TesseractExeDirectory produces no OCR and no error, which would score
    // every scanned document as zero aggregates, so check the directory rather than trusting it.
    private static bool OcrAvailable =>
        !string.IsNullOrWhiteSpace(TestConfig.TesseractExeDirectory)
        && File.Exists(Path.Combine(TestConfig.TesseractExeDirectory, TestConfig.TesseractExeName));

    private static readonly JsonSerializerOptions JsonOptions =
        new() { PropertyNameCaseInsensitive = true };

    private class TruthFile
    {
        public string? SourceFile { get; set; }
        public string? LicenceNumber { get; set; }
        public int RegionId { get; set; }
        public bool Scanned { get; set; }
        public int AggregateCount { get; set; }
        public List<string>? AggregateIdentifiers { get; set; }
        public string? Confidence { get; set; }
        public string? Notes { get; set; }
        public List<string>? HumanConfirmedAggregateIdentifiers { get; set; }
        public List<string>? NotAggregateIdentifiers { get; set; }
        public string? HumanVerificationSource { get; set; }

        /// Set to the reason when a document cannot be scored at all - an unread scan, or a count
        /// the OCR cannot reach. Scoring it anyway reports a pass or a miss that means nothing.
        public string? NotScoreable { get; set; }
        public string? LabelledBy { get; set; }
        public string? AdjudicatedBy { get; set; }

        /// A harvest records per-clause judgements, so it can say a clause is an aggregate and
        /// that another is not - but never how many a licence has, because nobody opened the
        /// items no one judged. Its aggregateCount is 0 for want of a value, not as a claim.
        public bool CountIsAnAssertion =>
            LabelledBy != null || AdjudicatedBy != null || HumanVerificationSource == null;
    }

    private record Row(
        string LicenceNumber,
        string Confidence,
        int Truth,
        int Extracted,
        string Outcome,
        string? Error,
        bool LicenceMatched = true,
        int LicencesFound = 0,
        string? FalsePositives = null,
        string? FalseNegatives = null,
        bool IdsComparable = false,
        bool CountIsAnAssertion = true,
        int ConfirmedFound = 0,
        int ConfirmedTotal = 0,
        int ContradictedCount = 0,
        string? Contradicted = null);

    /// Truth identifiers are the document's own clause numbers where it has them. Older
    /// templates number nothing, so those files carry placeholders and compare on count only.
    private static bool IsClauseNumber(string id) => Regex.IsMatch(id, @"^[0-9]+(\.[0-9]+)*$");

    [Fact]
    public async Task WhenScoringAggregatesAgainstHandLabelledGoldenSet_ThenReportsPrecisionAndRecall()
    {
        if (!Directory.Exists(GroundTruthFolder))
        {
            testOutputHelper.WriteLine(
                $"Ground-truth folder not found at {GroundTruthFolder} - this is an external, "
                + "non-git-tracked golden set that only exists on the machine it was labelled on. "
                + "Copy the truth files there (a /truth-abstraction-licence subfolder of this "
                + "project's PdfFolder dotnet user-secret) to run this test. Returning without failure.");
            return;
        }

        var truthPaths = Directory.GetFiles(GroundTruthFolder, "*.truth.json");
        Assert.True(truthPaths.Length > 0, $"No .truth.json files found in {GroundTruthFolder}");

        var rows = new List<Row>();

        foreach (var truthPath in truthPaths.OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
        {
            var truth = JsonSerializer.Deserialize<TruthFile>(
                await File.ReadAllTextAsync(truthPath), JsonOptions);

            if (truth?.SourceFile == null || truth.LicenceNumber == null)
            {
                rows.Add(new Row(Path.GetFileName(truthPath), "?", 0, 0, "unreadable-truth", null));
                continue;
            }

            // Scored without OCR this reads as correct whenever the truth is also 0.
            if (truth.Scanned && !OcrAvailable)
            {
                rows.Add(new Row(truth.LicenceNumber, truth.Confidence ?? "?", truth.AggregateCount, 0,
                    "skipped-no-ocr", null));
                continue;
            }

            if (!File.Exists(Path.Combine(TestConfig.PdfFolder, truth.SourceFile)))
            {
                rows.Add(new Row(truth.LicenceNumber, truth.Confidence ?? "?", truth.AggregateCount, 0,
                    "pdf-missing", null));
                continue;
            }

            try
            {
                var (extractedIds, matched, found) = await ExtractAggregateIdsAsync(
                    truth.SourceFile, truth.LicenceNumber, truth.RegionId);

                var truthIds = truth.AggregateIdentifiers ?? [];
                var comparable = truthIds.Count > 0 && truthIds.All(IsClauseNumber);

                var falsePositives = comparable
                    ? extractedIds.Where(id => !truthIds.Contains(id)).ToList()
                    : [];

                var falseNegatives = comparable
                    ? truthIds.Where(id => !extractedIds.Contains(id)).ToList()
                    : [];

                var confirmed = truth.HumanConfirmedAggregateIdentifiers ?? [];
                var confirmedFound = confirmed.Count(id => extractedIds.Contains(id));

                // The only negative anything in the corpus expresses: a person looked at this
                // clause and said it is not an aggregate, so extracting it is definitely wrong.
                var contradicted = (truth.NotAggregateIdentifiers ?? [])
                    .Where(id => extractedIds.Contains(id))
                    .ToList();

                rows.Add(new Row(
                    truth.LicenceNumber,
                    truth.Confidence ?? "?",
                    truth.AggregateCount,
                    extractedIds.Count,
                    truth.NotScoreable != null ? "not-scoreable"
                        : !truth.CountIsAnAssertion ? "per-clause"
                        : extractedIds.Count == truth.AggregateCount ? "match"
                        : extractedIds.Count > truth.AggregateCount ? "over" : "under",
                    truth.NotScoreable,
                    matched,
                    found,
                    falsePositives.Count > 0 ? string.Join(",", falsePositives) : null,
                    falseNegatives.Count > 0 ? string.Join(",", falseNegatives) : null,
                    comparable,
                    truth.CountIsAnAssertion,
                    confirmedFound,
                    confirmed.Count,
                    contradicted.Count,
                    contradicted.Count > 0 ? string.Join(",", contradicted) : null));
            }
            catch (Exception exception)
            {
                rows.Add(new Row(truth.LicenceNumber, truth.Confidence ?? "?", truth.AggregateCount, 0,
                    "extraction-failed", exception.Message));
            }
        }

        Report(rows);
    }

    private async Task<(List<string> Ids, bool Matched, int LicencesFound)> ExtractAggregateIdsAsync(
        string fileName, string licenceNumber, int regionCode)
    {
        var config = await LookupConfigurationAsync(regionCode, TestConfig.PdfFolder);

        var matches = (await _pdfDataExtractor.GetMatchesAsync(
            fileName,
            new DmsFileData { FileId = FileHelper.ExtractFileId(fileName) ?? GuidHelper.GetConsistentFileIdFromFilename(fileName) },
            config,
            [fileName],
            0)).Item!;

        var licenceSets = await AbstractionLicenceSchemaConverter.ToLicenceSetsAsync(
            matches,
            _pdfDataExtractor,
            0,
            config,
            AbsLicCacheService,
            NaldDataLookupService);

        var licences = licenceSets.SelectMany(set => set.Licences).ToList();

        // Score the document, not a licence instance: one document can yield the same licence
        // twice, once under a mis-parsed number, with the limits on only one of them. Distinct
        // ids across the document is the comparable number.
        var aggregates = licences
            .SelectMany(l => l.AbstractionLimits.Aggregates ?? [])
            .GroupBy(a => a.Id)
            .Select(g => g.First())
            .ToList();

        var identifiers = aggregates
            .Select(a => a.DocumentIdentifier ?? "(none)")
            .OrderBy(x => x, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var matched = licences.Any(l => Normalise(l.LicenceNumber?.Value) == Normalise(licenceNumber));

        return (identifiers, matched, licences.Count);
    }

    private static string Normalise(string? licenceNumber) =>
        new((licenceNumber ?? string.Empty)
            .Where(char.IsLetterOrDigit)
            .Select(char.ToUpperInvariant)
            .ToArray());

    private static async Task<LookupConfiguration> LookupConfigurationAsync(int regionCode, string pdfFolder)
    {
        var baseFixture = new BaseFixture();

        return new LookupConfiguration(
            AbstractionLicenceLabelConfiguration.GetLabels(),
            await CompanyNameHelper.GetFirstNamesCsvFromFileAsync(),
            new LocalFileService(pdfFolder),
            CacheService,
            OutputService,
            await baseFixture.GetLicenceNumbersServiceAsync((short)regionCode, DatabaseCacheService),
            null,
            null,
            new DmsLookupService(),
            regionCode,
            DateTime.Now,
            useLockExclusivity: false);
    }

    private void ReportPopulation(string label, List<Row> population)
    {
        if (population.Count == 0)
        {
            return;
        }

        var truth = population.Sum(r => r.Truth);
        var extracted = population.Sum(r => r.Extracted);
        var hits = population.Sum(r => Math.Min(r.Truth, r.Extracted));

        testOutputHelper.WriteLine(
            $"  {label,-22} {population.Count,2} docs, truth {truth,3}, got {extracted,3}"
            + (truth == 0 ? ", recall    n/a" : $", recall {100.0 * hits / truth,5:0.0}%")
            + $", documents yielding nothing {population.Count(r => r.Extracted == 0),2}");
    }

    private void Report(List<Row> rows)
    {
        testOutputHelper.WriteLine($"{"licence",-18} {"conf",-7} {"truth",5} {"got",5}  outcome");

        foreach (var row in rows.OrderBy(r => r.Outcome).ThenBy(r => r.LicenceNumber))
        {
            testOutputHelper.WriteLine(
                $"{row.LicenceNumber,-18} {row.Confidence,-7} {row.Truth,5} {row.Extracted,5}  {row.Outcome,-18}"
                + $" licences={row.LicencesFound} matched={row.LicenceMatched}"
                + (row.Error == null ? "" : $" - {row.Error}"));
        }

        var perClause = rows.Where(r => r.Outcome == "per-clause").ToList();

        if (perClause.Count > 0)
        {
            var confirmedTotal = perClause.Sum(r => r.ConfirmedTotal);
            var confirmedFound = perClause.Sum(r => r.ConfirmedFound);
            var contradicted = perClause.Sum(r => r.ContradictedCount);

            testOutputHelper.WriteLine("");
            testOutputHelper.WriteLine(
                $"--- {perClause.Count} documents scored per clause (harvested verifications) ---");
            testOutputHelper.WriteLine($"clauses a person confirmed  : {confirmedTotal}");
            testOutputHelper.WriteLine(
                $"...extracted as aggregates  : {confirmedFound}"
                + (confirmedTotal == 0 ? "" : $"  ({100.0 * confirmedFound / confirmedTotal:0.0}%)"));
            testOutputHelper.WriteLine(
                $"clauses a person rejected   : {perClause.Sum(r => r.Contradicted == null ? 0 : 1)} documents, "
                + $"{contradicted} extracted anyway");

            foreach (var row in perClause.Where(r => r.Contradicted != null).OrderBy(r => r.LicenceNumber))
            {
                testOutputHelper.WriteLine($"  contradicted  {row.LicenceNumber,-20} {row.Contradicted}");
            }

            foreach (var row in perClause
                         .Where(r => r.ConfirmedTotal > r.ConfirmedFound)
                         .OrderBy(r => r.LicenceNumber))
            {
                testOutputHelper.WriteLine(
                    $"  missed        {row.LicenceNumber,-20} {row.ConfirmedFound} of {row.ConfirmedTotal}");
            }
        }

        var scored = rows.Where(r => r.Outcome is "match" or "over" or "under").ToList();

        if (scored.Count == 0)
        {
            testOutputHelper.WriteLine("nothing scored");
            return;
        }

        var truthTotal = scored.Sum(r => r.Truth);
        var extractedTotal = scored.Sum(r => r.Extracted);

        // Counts alone cannot say which extracted aggregate is the right one, so the true
        // positives are bounded by the smaller of the two per licence.
        var truePositives = scored.Sum(r => Math.Min(r.Truth, r.Extracted));

        testOutputHelper.WriteLine("");
        testOutputHelper.WriteLine(
            "--- documents whose truth states a count (hand-labelled or adjudicated) ---");
        var notScoreable = rows.Where(r => r.Outcome == "not-scoreable").ToList();

        if (notScoreable.Count > 0)
        {
            testOutputHelper.WriteLine($"not scoreable    : {notScoreable.Count}");

            foreach (var row in notScoreable)
            {
                testOutputHelper.WriteLine($"  {row.LicenceNumber,-18} {row.Error}");
            }
        }

        testOutputHelper.WriteLine($"documents scored : {scored.Count}");
        testOutputHelper.WriteLine(
            $"skipped (scanned): {rows.Count(r => r.Outcome == "skipped-no-ocr")}");
        testOutputHelper.WriteLine($"exact match      : {scored.Count(r => r.Outcome == "match")}");
        testOutputHelper.WriteLine($"over-reported    : {scored.Count(r => r.Outcome == "over")}");
        testOutputHelper.WriteLine($"under-reported   : {scored.Count(r => r.Outcome == "under")}");
        testOutputHelper.WriteLine($"truth aggregates : {truthTotal}");
        testOutputHelper.WriteLine($"extracted        : {extractedTotal}");
        testOutputHelper.WriteLine(
            $"precision        : {(extractedTotal == 0 ? 0 : 100.0 * truePositives / extractedTotal):0.0}%"
            + "   (all scored documents, by count)");
        testOutputHelper.WriteLine(
            $"recall           : {(truthTotal == 0 ? 0 : 100.0 * truePositives / truthTotal):0.0}%"
            + "   (all scored documents, by count)");

        // These populations have a different denominator to the totals above: a document whose
        // aggregate the licence never numbers cannot be scored by identifier at all.
        ReportPopulation("clauses numbered", scored.Where(r => r.IdsComparable).ToList());
        ReportPopulation(
            "truth ids descriptive",
            scored.Where(r => !r.IdsComparable && r.Truth > 0).ToList());
        ReportPopulation("no aggregate in truth", scored.Where(r => r.Truth == 0).ToList());

        var byId = scored.Where(r => r.IdsComparable).ToList();

        if (byId.Count > 0)
        {
            testOutputHelper.WriteLine("");
            testOutputHelper.WriteLine(
                $"--- per-aggregate, {byId.Count} documents whose clauses are numbered ---");

            foreach (var row in byId.Where(r => r.FalsePositives != null || r.FalseNegatives != null)
                         .OrderBy(r => r.LicenceNumber))
            {
                testOutputHelper.WriteLine(
                    $"{row.LicenceNumber,-18} wrongly aggregate: {row.FalsePositives ?? "-",-22}"
                    + $" missed: {row.FalseNegatives ?? "-"}");
            }

            var idFalsePositives = byId.Sum(r => r.FalsePositives?.Split(',').Length ?? 0);
            var idFalseNegatives = byId.Sum(r => r.FalseNegatives?.Split(',').Length ?? 0);
            var idExtracted = byId.Sum(r => r.Extracted);
            var idTruth = byId.Sum(r => r.Truth);

            testOutputHelper.WriteLine(
                $"  clauses wrongly called aggregates : {idFalsePositives} of {idExtracted} reported");
            testOutputHelper.WriteLine(
                $"  genuine aggregates missed         : {idFalseNegatives} of {idTruth} truth");
        }

        var highConfidence = scored.Where(r => r.Confidence == "high").ToList();

        if (highConfidence.Count > 0)
        {
            testOutputHelper.WriteLine(
                $"high-confidence only: {highConfidence.Count(r => r.Outcome == "match")}"
                + $" of {highConfidence.Count} exact");
        }
    }
}
