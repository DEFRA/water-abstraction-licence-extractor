using System.Text.Json;
using Dapper;
using WALE.ProcessFile.Core.Helpers;
using WALE.ProcessFile.Services.Helpers;
using WALE.ProcessFile.Core.Interfaces;
using WALE.ProcessFile.Services.AwsS3;
using WALE.ProcessFile.Database.PostgreSQL.Services;
using WALE.Tools.Config;

namespace WALE.Tools._2ndHalf;

/// <summary>
/// Writes the aggregate judgements people made in the portal into the accuracy harness's ground
/// truth: Confirmed, Added and Edited as clauses that are aggregates, Removed as clauses that are
/// not. Nothing else we hold expresses the negative.
///
/// Reads whichever database KeyConfig points at, which is normally dev - verifications are made
/// in the portal, so they do not exist locally except where they were copied.
/// </summary>
public static class HarvestAggregateVerifications
{
    // Auto* are the machine's own judgements, so harvesting them would score the extractor against
    // itself. Only these four are a person's.
    private const string HumanVerificationTypes = "'Confirmed','Edited','Added','Removed'";

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    private static readonly System.Text.RegularExpressions.Regex ClauseShape =
        new(@"^\d{1,2}(\.\d{1,2})+$");

    public static async Task<int> RunAsync(string groundTruthFolder, string? pdfFolder = null)
    {
        pdfFolder ??= KeyConfig.PdfFolder;

        ConsoleHelper.WriteLine(
            $"Reading removed aggregates from {KeyConfig.PostgresHost}/{KeyConfig.PostgresDbName}");

        NpgsqlDataSourceProvider dataSourceProvider = new(
            KeyConfig.PostgresHost,
            KeyConfig.PostgresPort,
            KeyConfig.PostgresDbName,
            KeyConfig.PostgresUsername,
            KeyConfig.PostgresPassword);

        await using var dataSource = dataSourceProvider.DataSource;
        await using var connection = dataSource.CreateConnection();

        // The clause comes from the item id where it carries one - the marker between the licence
        // version and the clause varies (IL, ILPU, ILNS), so it is matched loosely - and otherwise
        // from documentIdentifier on the stored aggregate. An Added row has no scraped value, only
        // an override, so both are tried.
        var rows = (await connection.QueryAsync<RemovedRow>(
            $"""
             SELECT source_licence_number        AS LicenceNumber,
                    process_run_id               AS ProcessRunId,
                    licence_section_item_id      AS ItemId,
                    licence_file_id              AS FileId,
                    (SELECT MAX(i.filename)
                     FROM licence_list_item i
                     WHERE i.licence_number = v.source_licence_number) AS IngressName,
                    verification_type            AS VerificationType,
                    created_date_time_utc        AS JudgedUtc,
                    COALESCE(
                        REPLACE(SUBSTRING(licence_section_item_id FROM '-I[A-Z]+-([0-9_]+)'), '_', '.'),
                        licence_section_scraped_value::jsonb ->> 'documentIdentifier',
                        licence_section_override_value::jsonb ->> 'documentIdentifier')
                                                 AS Clause
             FROM licence_section_verification v
             WHERE licence_section_name = 'Aggregates'
               AND verification_type IN ({HumanVerificationTypes})
               AND deleted_date_time_utc IS NULL
               AND source_licence_number IS NOT NULL
             ORDER BY source_licence_number, created_date_time_utc;
             """)).ToList();

        // documentIdentifier is not always a condition number - some rows carry a licence number or
        // a bare figure - so only a dotted clause like 6.1 or 6.2.2 is taken. Anything else names
        // something that cannot be scored against a condition.
        var usable = rows
            .Where(r => r.Clause is not null && ClauseShape.IsMatch(r.Clause))
            .ToList();

        ConsoleHelper.WriteLine(
            $"{rows.Count} judgement(s) across {rows.Select(r => r.LicenceNumber).Distinct().Count()} "
            + $"licence(s); {usable.Count} name a clause and can be scored");

        if (usable.Count == 0)
        {
            return 0;
        }

        Directory.CreateDirectory(groundTruthFolder);

        var missing = new List<string>();

        var written = 0;

        foreach (var group in usable.GroupBy(r => r.LicenceNumber!))
        {
            var path = Path.Combine(
                groundTruthFolder,
                $"{group.Key.Replace('/', '_').Replace('*', 'x')}.truth.json");

            // A clause carries every judgement made about it, and people revise within a single
            // session - Added then Removed then Added then Confirmed happens. The later judgement
            // stands; without this a clause comes out both an aggregate and not one.
            var latestPerClause = group
                .GroupBy(r => r.Clause!)
                .Select(c => c.OrderByDescending(r => r.ProcessRunId).ThenByDescending(r => r.JudgedUtc).First())
                .ToList();

            var superseded = group
                .GroupBy(r => r.Clause!)
                .Where(c => c.Select(r => r.VerificationType).Distinct().Count() > 1)
                .Select(c => $"{c.Key} was "
                    + string.Join(" then ", c
                        .OrderBy(r => r.ProcessRunId).ThenBy(r => r.JudgedUtc)
                        .Select(r => $"{r.VerificationType} on run {r.ProcessRunId}")))
                .ToArray();

            string[] ClausesFor(params string[] types) => latestPerClause
                .Where(r => types.Contains(r.VerificationType))
                .Select(r => r.Clause!)
                .OrderBy(c => c, StringComparer.Ordinal)
                .ToArray();

            // Confirmed, Added and Edited all say the clause is an aggregate; only the reason differs.
            var areAggregates = ClausesFor("Confirmed", "Added", "Edited");
            var clauses = ClausesFor("Removed");
            var judged = group.Max(r => r.JudgedUtc);
            var runs = group.Select(r => r.ProcessRunId).Distinct().OrderBy(r => r).ToArray();

            // Merge rather than overwrite: a hand-labelled file holds a complete positive list and
            // the clause text, and neither is derivable from per-clause judgements.
            var document = File.Exists(path)
                ? JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(
                      await File.ReadAllTextAsync(path)) ?? []
                : new Dictionary<string, JsonElement>
                {
                    ["licenceNumber"] = Json(group.Key),
                    ["aggregateCount"] = Json(0),
                    ["aggregateIdentifiers"] = Json(Array.Empty<string>())
                };

            var sourceFile = SourceFileName(group.First().IngressName);

            if (sourceFile is not null)
            {
                document["sourceFile"] = Json(sourceFile);

                if (!File.Exists(Path.Combine(pdfFolder, sourceFile)))
                {
                    missing.Add(sourceFile);
                }
            }

            var wording = await ReadLimitsConditionAsync(connection, group.First().FileId);

            if (wording is not null && !document.ContainsKey("limitsWordingTranscribed"))
            {
                document["limitsWordingTranscribed"] = Json(
                    "FROM OUR OWN EXTRACTION'S CACHED PAGE TEXT, NOT TRANSCRIBED FROM THE DOCUMENT.\n\n"
                    + wording);
            }

            if (areAggregates.Length > 0)
            {
                document["humanConfirmedAggregateIdentifiers"] = Json(areAggregates);
            }

            if (clauses.Length > 0)
            {
                document["notAggregateIdentifiers"] = Json(clauses);
            }

            if (superseded.Length > 0)
            {
                document["humanVerificationChanged"] = Json(superseded);
            }

            document["humanVerificationSource"] = Json(
                $"portal verifications against process run(s) {string.Join(", ", runs)}, most recently "
                + $"{judged:yyyy-MM-dd}: "
                + string.Join(", ", group
                    .GroupBy(r => r.VerificationType)
                    .Select(t => $"{t.Count()} {t.Key}")));

            await File.WriteAllTextAsync(path, JsonSerializer.Serialize(document, Indented));

            ConsoleHelper.WriteLine(
                $"  {group.Key,-22} aggregate: {(areAggregates.Length > 0 ? string.Join(",", areAggregates) : "-"),-18}"
                + $" not aggregate: {(clauses.Length > 0 ? string.Join(",", clauses) : "-")}");
            written++;
        }

        ConsoleHelper.WriteLine($"Wrote {written} truth file(s) to {groundTruthFolder}");

        if (missing.Count > 0)
        {
            // Written rather than fetched: this tool authenticates with the keys in user secrets,
            // which are not the SSO credentials a developer's shell holds, and the bucket answers
            // to the latter. The manifest is what `aws s3 cp` needs and nothing more.
            var manifest = Path.Combine(groundTruthFolder, "documents-to-fetch.txt");

            await File.WriteAllLinesAsync(manifest, missing.Distinct().OrderBy(m => m));

            ConsoleHelper.WriteLine(
                $"{missing.Distinct().Count()} document(s) are not in {pdfFolder} and cannot be "
                + $"scored until they are. Names written to {manifest}");
        }

        return written;
    }

    private static string? SourceFileName(string? ingressName) =>
        string.IsNullOrWhiteSpace(ingressName)
            ? null
            : ingressName.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)
                ? ingressName
                : $"{ingressName}.pdf";

    // The condition that holds the limits, so a reviewer can see whether a judged clause names one
    // point and one purpose without opening the licence. Taken from the cached page text rather
    // than from the extracted aggregates: the extraction is what is under question.
    private static async Task<string?> ReadLimitsConditionAsync(
        System.Data.Common.DbConnection connection,
        Guid fileId)
    {
        var text = await connection.QuerySingleOrDefaultAsync<string>(
            """
            SELECT string_agg(line, E'\n') FROM (
                SELECT (
                    SELECT string_agg(w->>'text', ' ')
                    FROM jsonb_array_elements(j->'columns') c,
                         jsonb_array_elements(c->'words') w
                ) AS line
                FROM all_pages_text a,
                     LATERAL jsonb_array_elements(a.data::jsonb) WITH ORDINALITY t(j, ord)
                WHERE a.file_id = @FileId
                ORDER BY t.ord
            ) x;
            """,
            new { FileId = fileId });

        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var lines = text.Split('\n');

        var start = Array.FindIndex(
            lines, l => l.Contains("MAXIMUM QUANTITY OF WATER", StringComparison.OrdinalIgnoreCase));

        if (start < 0)
        {
            return null;
        }

        var end = Array.FindIndex(
            lines, start + 1, l => System.Text.RegularExpressions.Regex.IsMatch(l, @"^\s*\d+\.\s+[A-Z]"));

        if (end < 0)
        {
            end = Math.Min(lines.Length, start + 60);
        }

        return string.Join(
            "\n",
            lines[start..end]
                .Where(l => !l.Contains("Page ", StringComparison.Ordinal)
                            && !l.Contains("Licence Serial No", StringComparison.Ordinal)));
    }

    private static JsonElement Json<T>(T value) =>
        JsonSerializer.SerializeToElement(value);

    private sealed class RemovedRow
    {
        public string? LicenceNumber { get; init; }
        public int ProcessRunId { get; init; }
        public string? ItemId { get; init; }
        public Guid FileId { get; init; }
        public string? VerificationType { get; init; }
        public string? IngressName { get; init; }
        public DateTime JudgedUtc { get; init; }
        public string? Clause { get; init; }
    }
}
