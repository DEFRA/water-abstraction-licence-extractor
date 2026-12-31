using System.Net;
using System.Text.Json;
using FakeItEasy;
using WALE.ProcessFile.Core.Enums;
using WALE.ProcessFile.Core.Helpers;
using WALE.ProcessFile.Core.Interfaces;
using WALE.ProcessFile.Core.Models;
using WALE.ProcessFile.Core.Models.NoOcrService;
using WALE.ProcessFile.Core.Models.OcrService;
using WALE.ProcessFile.Services.Cache;
using WALE.ProcessFile.Services.Output;

namespace WALE.ProcessFile.Services.Tests.UnitTests;

/// <summary>
/// JSON the API is sent is stored as it is, as deserialising it first is slower and can lose data
/// </summary>
public class StoredAsSentTests
{
    private readonly IDatabaseReadService _readService = A.Fake<IDatabaseReadService>();
    private readonly IDatabaseWriteService _writeService = A.Fake<IDatabaseWriteService>();

    private DatabaseOutputService OutputService() => new(_readService, _writeService, A.Fake<IImageService>());

    private DatabaseCacheService CacheService() => new(_readService, _writeService, A.Fake<IImageService>());

    private static string Serialise<T>(T value) => JsonSerializer.Serialize(value, JsonHelper.GetSerializerOptions());

    private static LabelGroupResult MatchWithConfidence() => new()
    {
        LabelGroupName = "Group1",
        MatchedLabel = new LabelToMatch
        {
            Name = "Label1",
            ConfidenceType = ConfidenceType.Static,
            ConfidenceIfMatched = 80
        }
    };

    [Fact]
    public async Task AMatchResultKeepsTheConfidenceThatDeserialisingItWouldLose()
    {
        var matchJson = Serialise(MatchWithConfidence());
        var json = Serialise(new MatchesResult { Matches = [MatchWithConfidence()] });

        Assert.Contains("\"confidence\":80", json);
        Assert.DoesNotContain(
            "\"confidence\"",
            Serialise(JsonSerializer.Deserialize<MatchesResult>(json, JsonHelper.GetSerializerOptions())));

        IReadOnlyCollection<(string? LabelName, string? LabelGroupName, string Data)>? saved = null;

        A.CallTo(() => _writeService.SaveMatchesResultAsync(json, A<Guid>._, 1, false)).Returns(12);
        A.CallTo(() => _writeService.SaveMatchesAsync(
                12, A<IReadOnlyCollection<(string? LabelName, string? LabelGroupName, string Data)>>._))
            .Invokes((int _, IReadOnlyCollection<(string? LabelName, string? LabelGroupName, string Data)> matches) =>
                saved = matches);

        var id = await OutputService().SaveMatchResultWithMatchesAsync(json, Guid.NewGuid(), 1, false);

        Assert.Equal(12, id);
        Assert.Equal(("Label1", "Group1", matchJson), Assert.Single(saved!));
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"matches":null}""")]
    [InlineData("""{"matches":[]}""")]
    public async Task AMatchResultWithoutMatchesOnlyStoresTheResult(string json)
    {
        await OutputService().SaveMatchResultWithMatchesAsync(json, Guid.NewGuid(), 1, false);

        A.CallTo(() => _writeService.SaveMatchesResultAsync(json, A<Guid>._, 1, false)).MustHaveHappenedOnceExactly();
        A.CallTo(() => _writeService.SaveMatchesAsync(
                A<int>._, A<IReadOnlyCollection<(string? LabelName, string? LabelGroupName, string Data)>>._))
            .MustNotHaveHappened();
    }

    [Fact]
    public async Task PagesMetadataIsStoredTheSameWhicheverWayItIsGiven()
    {
        var stored = new List<string>();
        A.CallTo(() => _readService.GetNoOcrPagesMetadataAsync(A<NoOcrServiceMetadataCacheRequest>._))
            .Returns((string?)null);
        A.CallTo(() => _writeService.SaveNoOcrPagesMetadata(A<NoOcrServiceMetadataCacheRequest>._, A<string>._, 1))
            .Invokes((NoOcrServiceMetadataCacheRequest _, string data, int _) => stored.Add(data));

        var request = new NoOcrServiceMetadataCacheRequest { FileId = Guid.NewGuid(), ProcessRunId = 1 };
        List<Dictionary<string, object>> pages = [new() { ["number"] = 1, ["name"] = "a \"b\" é {0}" }];

        await CacheService().SaveNoOcrPagesMetadataAsync(request, pages);
        await CacheService().SaveNoOcrPagesMetadataAsync(request, Serialise(pages));

        Assert.Equal(2, stored.Count);
        Assert.Equal(stored[0], stored[1]);
    }

    private sealed class EmptyOkHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
    }

    [Fact]
    public async Task PagesMetadataSavedThroughTheApiIsReturnedThoughTheReplyIsEmpty()
    {
        var request = new NoOcrServiceMetadataCacheRequest { FileId = Guid.NewGuid(), ProcessRunId = 1 };
        List<Dictionary<string, object>> pages = [new() { ["number"] = 1 }];

        var service = new ApiCacheService(
            new HttpClient(new EmptyOkHandler()) { BaseAddress = new Uri("https://localhost/") });

        var saved = await service.SaveNoOcrPagesMetadataAsync(request, pages);

        Assert.Equal("""{"pages":[{"number":1}],"allTextFilename":"pages-all.txt"}""", Serialise(saved));
    }

    [Fact]
    public async Task ImagesMetadataThatExistsIsNotStoredAgain()
    {
        A.CallTo(() => _readService.GetNoOcrImagesMetadata(A<NoOcrServiceMetadataCacheRequest>._)).Returns("{}");

        await CacheService().SaveNoOcrImagesMetadataAsync(new NoOcrServiceMetadataCacheRequest(), """{"pages":[]}""");

        A.CallTo(() => _writeService.SaveNoOcrImagesMetadata(
            A<NoOcrServiceMetadataCacheRequest>._, A<string>._, A<int>._)).MustNotHaveHappened();
    }

    [Fact]
    public async Task ACacheWithoutItsOwnStringOverloadIsGivenTheType()
    {
        var cache = A.Fake<ICacheService>();
        A.CallTo(() => cache.SaveTemporaryOcrImageTextAsync(A<OcrServiceImageTextCacheRequest>._, A<string>._))
            .CallsBaseMethod();

        await cache.SaveTemporaryOcrImageTextAsync(
            new OcrServiceImageTextCacheRequest(),
            """[{"words":[{"text":"hello"}]}]""");

        A.CallTo(() => cache.SaveTemporaryOcrImageTextAsync(
                A<OcrServiceImageTextCacheRequest>._,
                A<List<LineAndWords>>.That.Matches(lines => lines.Single().Text == "hello")))
            .MustHaveHappenedOnceExactly();
    }
}
