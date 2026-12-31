using System.Net;
using System.Text;
using System.Text.Json;
using FakeItEasy;
using WALE.ProcessFile.Core.Helpers;
using WALE.ProcessFile.Core.Interfaces;
using WALE.ProcessFile.Core.Models;
using WALE.ProcessFile.Core.Models.Dms;
using WALE.ProcessFile.Services.Cache;
using WALE.ProcessFile.Services.Output;
using WALE.ProcessFile.Services.Services;

namespace WALE.ProcessFile.Services.Tests.UnitTests;

/// <summary>
/// The API is rate limited, so the number of requests per file is what bounds a run
/// </summary>
public class FewerApiRequestsTests
{
    private const string SaveWithMatches = "/Extractor/MatchResult/SaveWithMatches";
    private const string AllFileData = "/Extractor/Dms/GetAllFileData";
    private const string FileData = "/Extractor/Dms/GetFileData";
    private const string FileIds = "/Extractor/Dms/GetFileIds";
    private const string FileIdInformation = "/Extractor/Dms/GetFileIdInformation";

    private sealed class FakeApi(Dictionary<string, object?> responses) : HttpMessageHandler
    {
        public List<string> Paths { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.AbsolutePath;

            lock (Paths)
            {
                Paths.Add(path);
            }

            return Task.FromResult(responses.TryGetValue(path, out var body)
                ? new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(
                        JsonSerializer.Serialize(body, JsonHelper.GetSerializerOptions()),
                        Encoding.UTF8,
                        "application/json")
                }
                : new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("") });
        }

        public HttpClient CreateClient() => new(this) { BaseAddress = new Uri("https://localhost/") };
    }

    private static MatchesResult Result() => new()
    {
        Filename = "a.pdf",
        Matches =
        [
            new LabelGroupResult { LabelGroupName = "Group1", MatchedLabelName = "Label1", LabelStartPageNumber = 1 },
            new LabelGroupResult { LabelGroupName = "Group2", MatchedLabelName = "Label \"2\" é", LabelStartPageNumber = 2 }
        ]
    };

    [Fact]
    public async Task AResultAndItsMatchesAreSentOnce()
    {
        var api = new FakeApi(new() { [SaveWithMatches] = 12 });

        var id = await new ApiOutputService(api.CreateClient())
            .SaveMatchResultWithMatchesAsync(Result(), Guid.NewGuid(), 1, false);

        Assert.Equal(12, id);
        Assert.Equal([SaveWithMatches], api.Paths);
    }

    [Fact]
    public async Task AnOlderApiIsSentTheMatchesSeparately()
    {
        var api = new FakeApi(new()
        {
            ["/Extractor/MatchResult/Save"] = 12,
            ["/Extractor/Match/SaveMultiple"] = null
        });

        var id = await new ApiOutputService(api.CreateClient())
            .SaveMatchResultWithMatchesAsync(Result(), Guid.NewGuid(), 1, false);

        Assert.Equal(12, id);
        Assert.Equal(
            [SaveWithMatches, "/Extractor/MatchResult/Save", "/Extractor/Match/SaveMultiple"],
            api.Paths);
    }

    [Fact]
    public async Task EachMatchIsStoredAsItWouldBeIfSerialisedByItself()
    {
        var writeService = A.Fake<IDatabaseWriteService>();
        IReadOnlyCollection<(string? LabelName, string? LabelGroupName, string Data)>? saved = null;

        A.CallTo(() => writeService.SaveMatchesResultAsync(A<string>._, A<Guid>._, 1, true)).Returns(12);
        A.CallTo(() => writeService.SaveMatchesAsync(
                12, A<IReadOnlyCollection<(string? LabelName, string? LabelGroupName, string Data)>>._))
            .Invokes((int _, IReadOnlyCollection<(string? LabelName, string? LabelGroupName, string Data)> matches) =>
                saved = matches);

        var result = Result();

        var id = await new DatabaseOutputService(
                A.Fake<IDatabaseReadService>(), writeService, A.Fake<IImageService>())
            .SaveMatchResultWithMatchesAsync(result, Guid.NewGuid(), 1, true);

        Assert.Equal(12, id);
        Assert.Equal(
            result.Matches!.Select(match => (
                match.MatchedLabelName,
                match.LabelGroupName,
                JsonSerializer.Serialize(match, JsonHelper.GetSerializerOptions()))),
            saved!);
    }

    [Fact]
    public async Task WhenTheMatchTableIsTurnedOff_OnlyTheResultIsStored()
    {
        var writeService = A.Fake<IDatabaseWriteService>();
        A.CallTo(() => writeService.SaveMatchesResultAsync(A<string>._, A<Guid>._, 1, false)).Returns(12);

        var service = new DatabaseOutputService(
            A.Fake<IDatabaseReadService>(), writeService, A.Fake<IImageService>(), saveToMatchTable: false);

        var id = await service.SaveMatchResultWithMatchesAsync(Result(), Guid.NewGuid(), 1, false);

        // Older clients send the matches separately
        await service.SaveMatchesAsync([new MatchToSave { MatchesResultId = 12, Data = Result().Matches![0] }]);
        await service.SaveMatchAsync(12, "Label1", "Group1", Result().Matches![0]);

        Assert.Equal(12, id);
        A.CallTo(writeService).MustHaveHappenedOnceExactly();
    }

    [Fact]
    public async Task FileDataIsFetchedOnceForEveryLicence()
    {
        var fileData = new DmsFileData { FileId = Guid.NewGuid(), PermitNumber = "1" };
        var api = new FakeApi(new()
        {
            [AllFileData] = new Dictionary<string, DmsFileData> { ["NE/001"] = fileData }
        });

        var cacheService = new ApiCacheService(api.CreateClient());
        var lookupService = new DmsLookupService(loadAllUpFront: true);

        var found = await Task.WhenAll(
            lookupService.GetDmsFileDataAsync("NE/001", cacheService),
            lookupService.GetDmsFileDataAsync("NE/001 ", cacheService),
            lookupService.GetDmsFileDataAsync("NE/002", cacheService));

        Assert.Equal([fileData.FileId, fileData.FileId, null], found.Select(data => data?.FileId));
        Assert.Equal([AllFileData], api.Paths);
    }

    [Fact]
    public async Task FileDataIsLookedUpByLicenceFromAnOlderApi()
    {
        var fileData = new DmsFileData { FileId = Guid.NewGuid() };
        var api = new FakeApi(new() { [FileData] = fileData });

        var found = await new DmsLookupService(loadAllUpFront: true)
            .GetDmsFileDataAsync("NE/001", new ApiCacheService(api.CreateClient()));

        Assert.Equal(fileData.FileId, found!.FileId);
        Assert.Equal([AllFileData, FileData], api.Paths);
    }

    [Fact]
    public async Task FileHistoryIsFetchedOnceAndIncludesWhatIsAddedAfterwards()
    {
        var known = new DmsFileIdInformation { FileId = Guid.NewGuid(), Status = "FirstSeen" };
        var added = new DmsFileIdInformation { FileId = Guid.NewGuid(), Status = "FirstSeen" };

        var api = new FakeApi(new()
        {
            [FileIds] = new[] { known },
            ["/Extractor/Dms/AddFileIdInformation"] = null
        });

        var cacheService = new ApiCacheService(api.CreateClient(), loadDmsFileIdsUpFront: true);

        Assert.Equal("FirstSeen", Assert.Single(await cacheService.GetDmsFileIdInformationAsync(known.FileId)).Status);
        Assert.Empty(await cacheService.GetDmsFileIdInformationAsync(added.FileId));

        await cacheService.AddDmsFileIdInformationAsync(added);

        Assert.Single(await cacheService.GetDmsFileIdInformationAsync(added.FileId));
        Assert.Equal(1, api.Paths.Count(path => path == FileIds));
        Assert.DoesNotContain(FileIdInformation, api.Paths);
    }

    [Fact]
    public async Task FileHistoryIsLookedUpByFileIfItCannotAllBeFetched()
    {
        var known = new DmsFileIdInformation { FileId = Guid.NewGuid(), Status = "FirstSeen" };
        var api = new FakeApi(new() { [FileIdInformation] = new[] { known } });
        var cacheService = new ApiCacheService(api.CreateClient(), loadDmsFileIdsUpFront: true);

        Assert.Single(await cacheService.GetDmsFileIdInformationAsync(known.FileId));
        Assert.Equal([FileIds, FileIdInformation], api.Paths);
    }
}
