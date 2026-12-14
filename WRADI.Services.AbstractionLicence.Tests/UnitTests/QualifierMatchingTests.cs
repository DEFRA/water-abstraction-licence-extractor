using WALE.ProcessFile.Core.Models;
using WRADI.Core.AbstractionLicence.Models;
using WRADI.Core.AbstractionLicence.Helpers;

namespace WRADI.Services.AbstractionLicence.Tests.UnitTests;

public class QualifierMatchingTests
{
    private const string Purposes = "purposes?";
    private const string Points = "points?";

    [Theory]
    [InlineData("6.1 For Purpose 4.1: 25 cubic metres per hour", "4.1", true)]
    [InlineData("6.1 For Purpose 4.1: 25 cubic metres per hour", "4.2", false)]
    [InlineData("6.2 For Purpose 4.2, 4.3 and 4.4: 20 cubic metres per day", "4.2", true)]
    [InlineData("6.2 For Purpose 4.2, 4.3 and 4.4: 20 cubic metres per day", "4.3", true)]
    [InlineData("6.2 For Purpose 4.2, 4.3 and 4.4: 20 cubic metres per day", "4.4", true)]
    [InlineData("6.2 For Purpose 4.2, 4.3 and 4.4: 20 cubic metres per day", "4.1", false)]
    public void CitedDirectly_BindsEveryIdentifierInTheList(string text, string identifier, bool expected) =>
        Assert.Equal(expected, LimitQualifierHelper.CitedDirectly(text, Purposes, identifier));

    // The run stops at the colon, so a measurement below the qualifier cannot bind a purpose.
    [Fact]
    public void CitedDirectly_DoesNotReachPastTheQualifierIntoTheValues() =>
        Assert.False(LimitQualifierHelper.CitedDirectly(
            "6.1 For Purpose 4.1: at an instantaneous rate not exceeding 4.2 litres per second",
            Purposes,
            "4.2"));

    [Fact]
    public void CitedDirectly_IgnoresAnIdentifierThatIsPartOfALongerNumber() =>
        Assert.False(LimitQualifierHelper.CitedDirectly(
            "6.1 For Purpose 4.12", Purposes, "4.1"));

    [Theory]
    [InlineData("6.1 From point of abstraction 2.1: 10 cubic metres per hour", "2.1", true)]
    [InlineData("6.1 From point of abstraction 2.1: 10 cubic metres per hour", "2.2", false)]
    [InlineData("6.3 From points of abstraction 2.1 and 2.2: 5 cubic metres per hour", "2.1", true)]
    [InlineData("6.3 From points of abstraction 2.1 and 2.2: 5 cubic metres per hour", "2.2", true)]
    [InlineData("6.1 From point of abstraction 2.10: 10 cubic metres per hour", "2.1", false)]
    [InlineData("6.1 10 cubic metres per hour", "2.1", false)]
    public void CitedDirectly_BindsAPointNamedWithoutTheConditionKeyword(
        string text, string identifier, bool expected) =>
        Assert.Equal(expected, LimitQualifierHelper.CitedDirectly(text, Points, identifier));

    [Theory]
    [InlineData("6.1 For the purpose of condition 4.1", "4.1", true)]
    [InlineData("6.1 For the purpose of condition 4.1", "4.2", false)]
    [InlineData("6.3 for the points specified in conditions 2.1 and 2.2 shall not exceed", "2.1", true)]
    [InlineData("6.3 for the points specified in conditions 2.1 and 2.2 shall not exceed", "2.2", true)]
    public void CitedByConditionNumber_BindsACrossReference(string text, string identifier, bool expected) =>
        Assert.Equal(
            expected,
            LimitQualifierHelper.CitedByConditionNumber(
                text, text.Contains("point") ? Points : Purposes, identifier));

    // Without the qualifier word in front, a bare condition reference is not about points.
    [Fact]
    public void CitedByConditionNumber_NeedsTheQualifierWordBeforeTheCondition() =>
        Assert.False(LimitQualifierHelper.CitedByConditionNumber(
            "6.2 Discharge subject to condition 9.2.1", Points, "9.2.1"));

    [Theory]
    [InlineData("Abstraction Point 1 (The Ings): Between NGR SE 60663 and SE 62705", "The Ings")]
    [InlineData("At National Grid Reference SE 61259 marked 'E' on the map", null)]
    [InlineData("Abstraction Point 2 (ab)", null)]
    public void PointLabelFromDescription_TakesTheParenthesisedLabel(string description, string? expected) =>
        Assert.Equal(expected, LimitQualifierHelper.PointLabelFromDescription(description));

    [Theory]
    [InlineData("6.1", "6")]
    [InlineData("6.1.1", "6")]
    [InlineData("9.3", "9")]
    [InlineData("G.rate", null)]
    [InlineData(null, null)]
    public void LeadingClauseNumber_ReadsTheCondition(string? identifier, string? expected) =>
        Assert.Equal(expected, LimitQualifierHelper.LeadingClauseNumber(identifier));


    [Fact]
    public void CitedDirectly_ReadsAFigureCarryingAUnitAsAQuantityNotAPurpose() =>
        Assert.False(LimitQualifierHelper.CitedDirectly(
            "6.3 The quantity for all purposes shall not exceed 4.2 litres per second",
            Purposes,
            "4.2"));

    [Fact]
    public void CitedDirectly_StillBindsAnIdentifierThatIsNotFollowedByAUnit() =>
        Assert.True(LimitQualifierHelper.CitedDirectly(
            "6.3 The quantity for purposes 4.2 and 4.3 shall not exceed 10 cubic metres per hour",
            Purposes,
            "4.2"));

    private static PurposeOfAbstraction Purpose(string id, string description) =>
        new() { Id = id, Description = description };

    [Fact]
    public void UniquelyNamedByLeadingPhrase_BindsAPurposeNamedByItsOpeningWords()
    {
        PurposeOfAbstraction[] purposes =
        [
            Purpose("4.1", "Power production: hydro-electric power generation"),
            Purpose("4.2", "Fish farming")
        ];

        var found = LimitQualifierHelper.UniquelyNamedByLeadingPhrase(
            purposes,
            "6.1 For the purpose of power production up to and including 31 March 2027:");

        Assert.Equal("4.1", found?.Id);
    }

    [Fact]
    public void UniquelyNamedByLeadingPhrase_BindsNothingWhenTheHeadStartsTwoPurposes()
    {
        PurposeOfAbstraction[] purposes =
        [
            Purpose("4.1", "Spray irrigation of grassland"),
            Purpose("4.2", "Spray irrigation of arable crops")
        ];

        Assert.Null(LimitQualifierHelper.UniquelyNamedByLeadingPhrase(
            purposes,
            "6.1 For the purpose of spray irrigation:"));
    }

    // A purpose description can absorb the date heading above it, which then heads a clause too.
    [Fact]
    public void UniquelyNamedByLeadingPhrase_BindsNothingOnADate()
    {
        PurposeOfAbstraction[] purposes =
        [
            Purpose("4.1", "Spray irrigation"),
            Purpose("4.2", "From 01 April 2027: Filling a reservoir for subsequent spray irrigation")
        ];

        Assert.Null(LimitQualifierHelper.UniquelyNamedByLeadingPhrase(
            purposes,
            "6.3 From 01 April 2027:"));
    }


    // AN/032/0011/063's purpose description absorbed the page footer, and every clause carries
    // that footer, so the tail bound a purpose to text that names no purpose at all.
    [Fact]
    public void UniquelyNamedByTrailingPhrase_BindsNothingOnAFigureTheDescriptionAbsorbed()
    {
        PurposeOfAbstraction[] purposes =
        [
            Purpose("4.2", "Spray irrigation Licence Serial No: AN/032/0011/063"),
            Purpose("4.4", "Spray irrigation")
        ];

        Assert.Null(LimitQualifierHelper.UniquelyNamedByTrailingPhrase(
            purposes,
            "For the purpose specified in condition 4.4: 50 cubic metres per hour "
            + "Licence Serial No: AN/032/0011/063"));
    }
}
