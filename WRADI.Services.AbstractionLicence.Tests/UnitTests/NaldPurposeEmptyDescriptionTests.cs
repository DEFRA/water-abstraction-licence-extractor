using WRADI.Core.AbstractionLicence.Models;
using WRADI.DocumentType.AbstractionLicence.Services;

namespace WRADI.Services.AbstractionLicence.Tests.UnitTests;

public class NaldPurposeEmptyDescriptionTests
{
    // The emptiness test sits before the first use of any dependency, so none is needed.
    private static readonly NaldDataLookupService Service = new(null!, null!, null!);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(".")]
    [InlineData("-")]
    public async Task WhenTheDescriptionHasNoWords_ThenThereIsNoMatchRatherThanAThrow(string? description)
    {
        var (purposes, matchType) = await Service.GetRelevantNaldPurposesAsync(
            [Purpose("1")],
            description,
            [],
            "2/27/18/123",
            saveMatches: false);

        Assert.Empty(purposes);
        Assert.Null(matchType);
    }

    // Without this, a regression that emptied every result would leave the test above green.
    [Fact]
    public async Task WhenEveryPurposeIsExcluded_ThenThereIsNoMatch()
    {
        var (purposes, _) = await Service.GetRelevantNaldPurposesAsync(
            [Purpose("1")],
            "Spray irrigation",
            ["1"],
            "2/27/18/123",
            saveMatches: false);

        Assert.Empty(purposes);
    }

    private static NaldPurposeData Purpose(string id)
    {
        return new NaldPurposeData { Id = id, CombinedCode = $"A/B/{id}" };
    }
}
