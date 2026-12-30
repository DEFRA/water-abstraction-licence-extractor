using System.Net;
using System.Text.Json;
using WALE.ProcessFile.Core.Enums;
using WALE.ProcessFile.Core.Helpers;
using WALE.ProcessFile.Core.Models;
using WRADI.Core.AbstractionLicence.Enums;
using WRADI.Core.AbstractionLicence.Models;
using WRADI.Services.Output.AbstractionLicence;

namespace WRADI.Services.AbstractionLicence.Tests.UnitTests;

public class ApiAbstractionLicenceOutputServiceTests
{
    private const string SaveLicences = "/Extractor/Licence/SaveLicences";
    private const string SaveLicence = "/Extractor/Licence/Save";

    private static ApiAbstractionLicenceOutputService CreateService(FakeApi api) =>
        new(new HttpClient(api) { BaseAddress = new Uri("http://localhost") });

    private static Licence CreateLicence(int number) => new()
    {
        LicenceNumber = new ValueWithConfidence<string> { Value = $"01/{number:000}" },
        Status = ScrapeStatus.Ok,
        LicenceVersion = new LicenceVersion { EffectiveDate = new DateTime(2001, 2, 3) },
        Filename = "large content",
        NoneSchemaData = new Dictionary<string, object?> { ["licenceId"] = number, ["other"] = "large content" }
    };

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task LicenceIdsComeBackInTheOrderTheLicencesWereGiven(bool apiHasBatchEndpoint)
    {
        var api = new FakeApi((path, body) => path switch
        {
            SaveLicences when apiHasBatchEndpoint => JsonSerializer.Serialize(
                body.GetProperty("licences").EnumerateArray().Select(l => IdFor(l.GetString()!))),
            SaveLicence => IdFor(body.GetProperty("licence").GetString()!).ToString(),
            _ => null
        });

        var licences = Enumerable.Range(1, 60).Select(CreateLicence).ToList();
        var licenceIds = await CreateService(api).SaveLicencesAsync(licences, 1);

        Assert.Equal(Enumerable.Range(1, 60), licenceIds);
        Assert.Equal(3, api.Requests.Count(r => r.Path == SaveLicences));
        Assert.Equal(apiHasBatchEndpoint ? 0 : 60, api.Requests.Count(r => r.Path == SaveLicence));

        static int IdFor(string json) => int.Parse(
            JsonSerializer.Deserialize<Licence>(json, JsonHelper.GetSerializerOptions())!.LicenceNumber!.Value![3..]);
    }

    [Fact]
    public async Task ASetKeepsEverythingThatIsStoredWithoutTheLicenceContent()
    {
        var api = new FakeApi((_, _) => string.Empty);

        var licenceSet = new LicenceSet
        {
            LicenceSetType = LicenceSetType.LicencesGroupedByAbstractionLimits,
            Licences = [CreateLicence(1), CreateLicence(2)],
            AggregateSets = [new Aggregate { SourceLicenceNumber = "01/001", LinkedLicences = ["01/002"] }]
        };

        await CreateService(api).SaveLicenceSetAsync(licenceSet, 7);

        var request = Assert.Single(api.Requests);
        Assert.Equal("/Extractor/Licence/SaveLicenceSets", request.Path);
        Assert.Equal(7, request.Body.GetProperty("processRunId").GetInt32());

        var json = request.Body.GetProperty("licenceSets").GetString()!;
        Assert.DoesNotContain("large content", json);

        var sent = Assert.Single(JsonSerializer.Deserialize<Dictionary<string, LicenceSet>>(
            json,
            JsonHelper.GetSerializerOptions())!).Value;

        Assert.Equal(licenceSet.LicenceSetId, sent.LicenceSetId);
        Assert.Equal(licenceSet.ShortLicenceSetId, sent.ShortLicenceSetId);
        Assert.Equal(licenceSet.LicenceSetType, sent.LicenceSetType);
        Assert.Equal(licenceSet.AggregateSets[0].Id, Assert.Single(sent.AggregateSets!).Id);
        Assert.Equal([1, 2], sent.Licences.Select(l => ((JsonElement)l.NoneSchemaData["licenceId"]!).GetInt32()));
        Assert.Equal(
            licenceSet.Licences.Select(l => l.LicenceVersion.LicenceVersionId),
            sent.Licences.Select(l => l.LicenceVersion.LicenceVersionId));
    }

    private class FakeApi(Func<string, JsonElement, string?> respond) : HttpMessageHandler
    {
        public List<(string Path, JsonElement Body)> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.AbsolutePath;
            var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellationToken)).RootElement;

            lock (Requests)
            {
                Requests.Add((path, body));
            }

            var response = respond(path, body);

            return response == null
                ? new HttpResponseMessage(HttpStatusCode.NotFound)
                : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(response) };
        }
    }
}
