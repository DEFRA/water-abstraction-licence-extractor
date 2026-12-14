using WALE.ProcessFile.Core.Models;
using WRADI.Services.AbstractionLicence.Tests.Helper;
using WRADI.Core.AbstractionLicence.Helpers;

namespace WRADI.Services.AbstractionLicence.Tests.UnitTests;

public class TrailingAggregateHeadingTests
{
    private const string Heading = "The aggregate quantity of water authorised to be abstracted under this";

    private static LabelGroupResult Clause(params string[] lines) =>
        LabelGroupResultBuilder.A().Saying(lines).Build();

    private static string[] TextOf(LabelGroupResult clause) =>
        (clause.Text ?? []).Select(l => l.Text).ToArray();

    [Fact]
    public void WhenTheHeadingFollowsTheClausesOwnValues_ItMovesToTheClauseBelow()
    {
        var withValues = Clause("6.3 For purpose 4.2", "35,000 cubic metres per year", Heading, "licence shall not exceed:");
        var below = Clause("6.4 25 cubic metres per hour");

        LimitQualifierHelper.MoveTrailingAggregateHeadingToNextClause([withValues, below]);

        Assert.Equal(["6.3 For purpose 4.2", "35,000 cubic metres per year"], TextOf(withValues));
        Assert.Equal([Heading, "licence shall not exceed:", "6.4 25 cubic metres per hour"], TextOf(below));
    }

    // 9/40/04/0043/SR and MD/028/0073/004: the heading introduces this clause's own limits.
    [Fact]
    public void WhenTheHeadingFollowsTheClauseNumberWithNoValuesYet_ItStays()
    {
        var introduced = Clause("6.3 Up to and including 31 March 2028:", Heading, "licence shall not exceed:", "253.7 cubic metres per hour");
        var below = Clause("6.4 something else");

        LimitQualifierHelper.MoveTrailingAggregateHeadingToNextClause([introduced, below]);

        Assert.Equal(4, TextOf(introduced).Length);
        Assert.Equal(["6.4 something else"], TextOf(below));
    }

    [Fact]
    public void WhenTheHeadingOpensTheClause_ItStays()
    {
        var opens = Clause("6.5 " + Heading, "licence shall not exceed 125,000 cubic metres");
        var below = Clause("6.6 something else");

        LimitQualifierHelper.MoveTrailingAggregateHeadingToNextClause([opens, below]);

        Assert.Equal(2, TextOf(opens).Length);
        Assert.Equal(["6.6 something else"], TextOf(below));
    }

    [Fact]
    public void TheLastClauseHasNowhereToMoveTo()
    {
        var last = Clause("6.5 For purpose 4.2", "35,000 cubic metres per year", Heading);

        LimitQualifierHelper.MoveTrailingAggregateHeadingToNextClause([last]);

        Assert.Equal(3, TextOf(last).Length);
    }


    private const string PurposeHeading = "For the purpose of spray irrigation from 1 April 2027:";

    // 2/27/18/055 typesets each purpose heading above the clause number it belongs to, so every
    // heading arrives at the end of the clause before it and each clause reads as the wrong purpose.
    [Fact]
    public void APurposeHeadingAfterTheClausesOwnValuesMovesToTheClauseBelow()
    {
        var withValues = Clause(
            "6.1 For the purpose of spray irrigation until 31 March 2027:",
            "128 cubic metres per hour",
            PurposeHeading);
        var below = Clause("6.2 68 cubic metres per hour", "1,630 cubic metres per day");

        LimitQualifierHelper.MoveTrailingAggregateHeadingToNextClause([withValues, below]);

        Assert.Equal(
            ["6.1 For the purpose of spray irrigation until 31 March 2027:", "128 cubic metres per hour"],
            TextOf(withValues));
        Assert.Equal(
            [PurposeHeading, "6.2 68 cubic metres per hour", "1,630 cubic metres per day"],
            TextOf(below));
    }

    // A heading ends in a colon. Without that, "for the purpose of" also reads as a trailing
    // qualifier of the clause's own values, and moving one takes the values with it.
    [Fact]
    public void ATrailingPurposeQualifierWithNoColonStays()
    {
        var qualified = Clause(
            "6.1 25 cubic metres per hour",
            "For the purpose of spray irrigation only");
        var below = Clause("6.2 something else");

        LimitQualifierHelper.MoveTrailingAggregateHeadingToNextClause([qualified, below]);

        Assert.Equal(2, TextOf(qualified).Length);
        Assert.Equal(["6.2 something else"], TextOf(below));
    }

    [Fact]
    public void APurposeHeadingBeforeAnyValuesIntroducesThisClause()
    {
        var introduced = Clause("6.1 " + PurposeHeading, "128 cubic metres per hour");
        var below = Clause("6.2 something else");

        LimitQualifierHelper.MoveTrailingAggregateHeadingToNextClause([introduced, below]);

        Assert.Equal(2, TextOf(introduced).Length);
        Assert.Equal(["6.2 something else"], TextOf(below));
    }
}
