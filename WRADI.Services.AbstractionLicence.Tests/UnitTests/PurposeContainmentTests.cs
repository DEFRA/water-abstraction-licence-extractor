using WRADI.Core.AbstractionLicence.Helpers;
using WRADI.Core.AbstractionLicence.Models;
using Xunit;

namespace WRADI.Services.AbstractionLicence.Tests.UnitTests;

public class PurposeContainmentTests
{
    private static Purpose Named(string description) => new() { Description = description };

    [Fact]
    public void APurposeNamedOnlyInsideALongerOneIsDropped()
    {
        var kept = LimitQualifierHelper.WithoutPurposesOnlyMatchedInsideAnother(
            [Named("Agriculture other than spray irrigation"), Named("Spray irrigation")],
            "For the purpose of agriculture other than spray irrigation:");

        Assert.Equal(["Agriculture other than spray irrigation"], kept.Select(p => p.Description));
    }

    [Fact]
    public void APurposeNamedSeparatelyAsWellIsKept()
    {
        var kept = LimitQualifierHelper.WithoutPurposesOnlyMatchedInsideAnother(
            [Named("Agriculture other than spray irrigation"), Named("Spray irrigation")],
            "For agriculture other than spray irrigation, and for spray irrigation:");

        Assert.Equal(2, kept.Count);
    }

    [Fact]
    public void TwoUnrelatedPurposesAreBothKept()
    {
        var kept = LimitQualifierHelper.WithoutPurposesOnlyMatchedInsideAnother(
            [Named("Mineral washing"), Named("Dust suppression")],
            "For the purposes of mineral washing and dust suppression:");

        Assert.Equal(2, kept.Count);
    }

    [Fact]
    public void APurposeThatMatchesNowhereIsLeftAlone()
    {
        var kept = LimitQualifierHelper.WithoutPurposesOnlyMatchedInsideAnother(
            [Named("Wheel washing"), Named("Spray irrigation")],
            "For the purpose of something else entirely:");

        Assert.Equal(2, kept.Count);
    }

    private static PurposeOfAbstraction Licence(string description) => new() { Description = description };

    [Fact]
    public void AClauseNamingThePurposesTailBindsIt()
    {
        var found = LimitQualifierHelper.UniquelyNamedByTrailingPhrase(
            [Licence("Mineral washing"), Licence("Dust suppression"), Licence("Industrial wheel washing")],
            "For the purpose of wheel washing:");

        Assert.Equal("Industrial wheel washing", found?.Description);
    }

    [Fact]
    public void ATailSharedByTwoPurposesBindsNeither()
    {
        var found = LimitQualifierHelper.UniquelyNamedByTrailingPhrase(
            [Licence("Spray irrigation"), Licence("Trickle irrigation")],
            "For the purpose of irrigation:");

        Assert.Null(found);
    }

    [Fact]
    public void AClauseNamingNoPurposeBindsNothing()
    {
        var found = LimitQualifierHelper.UniquelyNamedByTrailingPhrase(
            [Licence("Mineral washing"), Licence("Industrial wheel washing")],
            "The aggregate quantity of water authorised to be abstracted:");

        Assert.Null(found);
    }

    [Fact]
    public void TwoClausesNamingDifferentTailsBindNeitherRatherThanGuess()
    {
        var found = LimitQualifierHelper.UniquelyNamedByTrailingPhrase(
            [Licence("Industrial wheel washing"), Licence("Heavy mineral washing")],
            "For the purposes of wheel washing and mineral washing:");

        Assert.Null(found);
    }
}
