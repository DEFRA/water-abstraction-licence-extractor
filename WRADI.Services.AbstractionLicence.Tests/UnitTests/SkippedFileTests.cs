using FakeItEasy;
using WALE.ProcessFile.Core.Configuration;
using WALE.ProcessFile.Core.Enums;
using WALE.ProcessFile.Core.Exceptions;
using WALE.ProcessFile.Core.Interfaces;
using WALE.ProcessFile.Core.Models;
using WALE.ProcessFile.Core.Models.Dms;
using WRADI.Core.AbstractionLicence.Enums;
using WRADI.Core.AbstractionLicence.Interfaces;
using WRADI.Core.AbstractionLicence.Models;
using WRADI.DocumentType.AbstractionLicence.Helpers;
using WRADI.DocumentType.AbstractionLicence.Interfaces;
using WRADI.Services.ProcessFile.AbstractionLicence;
using WRADI.Services.ProcessFile.AbstractionLicence.Implementations;

namespace WRADI.Services.AbstractionLicence.Tests.UnitTests;

public class SkippedFileTests
{
    private const int ProcessRunId = 10;
    private const int MatchesResultId = 20;
    private const int RegionCode = 3;
    private const string LicenceNumber = "NE/027/0022/037";

    private static readonly Guid FileId = Guid.Parse("555270ed-0eee-28cb-153b-d9969ef69a56");
    private static readonly string Filename = $"ne0270022037__{FileId}.pdf";

    private readonly IAbstractionLicenceOutputService _licenceOutput = A.Fake<IAbstractionLicenceOutputService>();
    private readonly IOutputService _output = A.Fake<IOutputService>();
    private readonly IPdfDataExtractorService _extractor = A.Fake<IPdfDataExtractorService>();
    private readonly INaldDataLookupService _nald = A.Fake<INaldDataLookupService>();

    public SkippedFileTests()
    {
        A.CallTo(() => _nald.GetNaldAbstractionDataLineAsync(LicenceNumber, RegionCode, A<bool>._))
            .Returns(new NaldAbstractionData { AsrcCode = "S", FgacRegionCode = RegionCode });

        NoLicenceSavedYet();
    }

    public static TheoryData<Exception, string> Skips => new()
    {
        { new TooManyPagesException("skipped", 51), "Skipped: 51 pages" },
        { new TooManyImagesException("skipped", 217, 13), "Skipped: 217 images on one page of 13" }
    };

    [Theory]
    [MemberData(nameof(Skips))]
    public async Task WhenAFileIsSkipped_ThenItsLicenceIsSavedAsNotScraped(Exception skip, string reason)
    {
        ExtractorCall().Throws(skip);

        A.CallTo(() => _output.SaveErrorMatchesResultAsync(
                Filename, FileId, ProcessRunId, reason, A<bool>._, ScrapeStatus.NotScraped))
            .Returns(MatchesResultId);

        Assert.True(await RunAsync());

        AssertSkippedLicenceSaved();

        A.CallTo(() => _output.ReportErrorProcessRunFileAsync(
                A<ProcessRunFile>.That.Matches(file => file.ErrorMessage == reason)))
            .MustHaveHappenedOnceExactly();
        A.CallTo(() => _output.MarkProcessRunFileCompleteAsync(A<ProcessRunFile>._))
            .MustHaveHappenedOnceExactly();
    }

    [Fact]
    public async Task WhenALinkingLicenceAlreadyCausedTheSkip_ThenTheLicenceIsStillSaved()
    {
        ExtractorCall().Returns((false, true, SkippedResult()));

        Assert.True(await RunAsync());

        AssertSkippedLicenceSaved();
    }

    [Fact]
    public async Task WhenAnotherLicenceAlreadySavedAPlaceholder_ThenItGetsTheFileAndKeepsItsSets()
    {
        var licenceSets = new[] { new LicenceSetReference { LicenceSetId = "set" } };
        var linkedLicences = new[] { new LinkedLicence { LicenceNumber = "1/2/3" } };

        AlreadySaved(new Licence
        {
            LicenceId = 5,
            Status = ScrapeStatus.NotScraped,
            LicenceSets = licenceSets,
            LinkedLicences = linkedLicences
        });

        await SharedHelper.SaveSkippedLicenceAsync(await SkippedLicenceAsync(), _licenceOutput, ProcessRunId);

        A.CallTo(() => _licenceOutput.UpdateLicenceAsync(
                A<Licence>.That.Matches(licence =>
                    licence.DmsFileId == FileId
                    && licence.LicenceSets == licenceSets
                    && licence.LinkedLicences == linkedLicences),
                5,
                ProcessRunId))
            .MustHaveHappenedOnceExactly();
        A.CallTo(() => _licenceOutput.SaveLicenceAsync(A<Licence>._, A<int>._)).MustNotHaveHappened();
    }

    [Fact]
    public async Task WhenTheLicenceWasScrapedInTheRun_ThenItIsLeftAlone()
    {
        AlreadySaved(new Licence { LicenceId = 5, Status = ScrapeStatus.Ok });

        await SharedHelper.SaveSkippedLicenceAsync(await SkippedLicenceAsync(), _licenceOutput, ProcessRunId);

        A.CallTo(() => _licenceOutput.UpdateLicenceAsync(A<Licence>._, A<int>._, A<int>._)).MustNotHaveHappened();
        A.CallTo(() => _licenceOutput.SaveLicenceAsync(A<Licence>._, A<int>._)).MustNotHaveHappened();
    }

    [Fact]
    public async Task WhenASkippedLicenceIsListed_ThenItsRowHasItsFileAndNaldStatus()
    {
        var line = JsOutputHelper.ToOutputLine(await SkippedLicenceAsync(), []);
        var row = Assert.Single(JsOutputHelper.ToListData([line], ProcessRunId, []));

        Assert.Equal(ScrapeStatus.NotScraped, row.scrapeStatus);
        Assert.Equal(LicenceNumber, row.licenceNumber);
        Assert.Equal("Live", row.status);
        Assert.Equal(FileId, row.fileId);
        Assert.Equal(Path.GetFileNameWithoutExtension(Filename), row.filename);
    }

    /// A failed extraction also has no matches, and must not be mistaken for a skip.
    [Theory]
    [InlineData(ScrapeStatus.NotScraped, true)]
    [InlineData(ScrapeStatus.Error, false)]
    [InlineData(ScrapeStatus.Ok, false)]
    public void WhenASavedResultIsEmpty_ThenOnlyNotScrapedCountsAsSkipped(ScrapeStatus status, bool expected)
    {
        Assert.Equal(expected, SkippedFileHelper.WasSkipped(new MatchesResult { Status = status }));
    }

    private static MatchesResult SkippedResult() => new()
    {
        Filename = Filename,
        MatchesResultId = MatchesResultId,
        Status = ScrapeStatus.NotScraped
    };

    private Task<Licence> SkippedLicenceAsync() => SkippedFileHelper.ToLicenceAsync(
        Filename,
        new DmsFileData { FileId = FileId },
        LicenceNumber,
        RegionCode,
        MatchesResultId,
        ProcessRunId,
        _nald);

    private FakeItEasy.Configuration.IReturnValueArgumentValidationConfiguration<
        Task<(bool, bool?, MatchesResult?)>> ExtractorCall() =>
        A.CallTo(() => _extractor.GetMatchesAsync(
            A<string>._, A<DmsFileData>._, A<LookupConfiguration>._, A<List<string>>._, A<int>._));

    private void AlreadySaved(Licence licence) =>
        A.CallTo(() => _licenceOutput.GetLicenceAsync(LicenceNumber, ProcessRunId, A<bool>._)).Returns(licence);

    private void NoLicenceSavedYet() =>
        A.CallTo(() => _licenceOutput.GetLicenceAsync(LicenceNumber, ProcessRunId, A<bool>._)).Returns((Licence?)null);

    private void AssertSkippedLicenceSaved() =>
        A.CallTo(() => _licenceOutput.SaveLicenceAsync(
                A<Licence>.That.Matches(licence =>
                    licence.Status == ScrapeStatus.NotScraped
                    && licence.LicenceNumber!.Value == LicenceNumber
                    && licence.DmsFileId == FileId
                    && licence.Filename == Filename
                    && licence.MatchesResultId == MatchesResultId
                    && licence.NaldStatus == NaldLicenceStatus.Live),
                ProcessRunId))
            .MustHaveHappenedOnceExactly();

    private Task<bool> RunAsync()
    {
        var licenceCache = A.Fake<IAbstractionLicenceCacheService>();

        A.CallTo(() => licenceCache.GetLicenceFinderResultAsync(FileId)).Returns(new LicenceFinderResult
        {
            FileId = FileId.ToString(),
            PermitNumber = "ne0270022037",
            LicenseNumber = LicenceNumber,
            Region = "North East",
            FileUrl = "https://example.test/file.pdf"
        });

        A.CallTo(() => _output.AddProcessRunFileAsync(A<ProcessRunFile>._))
            .ReturnsLazily((ProcessRunFile file) => file);
        A.CallTo(() => _output.MarkProcessRunCompleteIfCompleteAsync(A<ProcessRun>._))
            .ReturnsLazily((ProcessRun run) => run);

        var service = new FileProcessSingleService(
            A.Fake<FileProcessAppSettings>(),
            licenceCache,
            A.Fake<ICacheService>(),
            _licenceOutput,
            _output,
            A.Fake<IFileService>(),
            _extractor,
            _nald);

        return service.RunAsync(
            new FileProcessSingleRequest
            {
                FilePath = Filename,
                ProcessRunId = ProcessRunId,
                RegionId = RegionCode
            },
            CancellationToken.None);
    }
}
