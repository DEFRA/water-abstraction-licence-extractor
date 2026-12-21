using WALE.ProcessFile.Core.Models;
using WALE.ProcessFile.Services.Helpers;

namespace WALE.ProcessFile.Services.Tests.UnitTests;

/// <summary>
/// IfMultiplePreferLast took the later copy of a repeated section, so 2/27/24/007 reported its
/// future schedule's single point against the three the licence has.
/// </summary>
public class PreferMatchesNearestGroupTests
{
    private static LabelGroupResult At(int page, int line, string? groupName = null) =>
        new() { LabelStartPageNumber = page, LabelStartLineNumber = line, LabelGroupName = groupName };

    private static LabelToMatch AnchoredOn(string? groupName) =>
        new() { Name = "DocumentPointsAll", PreferMatchesNearestLabelGroup = groupName };

    [Fact]
    public void TheCopyInTheSameScheduleAsTheAnchorWins()
    {
        var scheduleA = At(4, 7);
        var scheduleB = At(8, 7);

        var kept = FindLabelGroupMatchesHelper.PreferMatchesNearestGroup(
            [scheduleA, scheduleB],
            AnchoredOn("AbstractionLimits"),
            [At(4, 26, "AbstractionLimits")]);

        Assert.Same(scheduleA, Assert.Single(kept));
    }

    [Fact]
    public void WhenTheAnchorSitsInTheLaterScheduleThatCopyWins()
    {
        var scheduleA = At(4, 7);
        var scheduleB = At(8, 7);

        var kept = FindLabelGroupMatchesHelper.PreferMatchesNearestGroup(
            [scheduleA, scheduleB],
            AnchoredOn("AbstractionLimits"),
            [At(8, 20, "AbstractionLimits")]);

        Assert.Same(scheduleB, Assert.Single(kept));
    }

    [Fact]
    public void WithoutAnAnchorMatchEveryCandidateSurvives()
    {
        List<LabelGroupResult> candidates = [At(4, 7), At(8, 7)];

        var kept = FindLabelGroupMatchesHelper.PreferMatchesNearestGroup(
            candidates,
            AnchoredOn("AbstractionLimits"),
            [At(4, 26, "Purposes")]);

        Assert.Equal(2, kept.Count);
    }

    [Fact]
    public void ALabelThatDoesNotAskForItIsLeftAlone()
    {
        List<LabelGroupResult> candidates = [At(4, 7), At(8, 7)];

        var kept = FindLabelGroupMatchesHelper.PreferMatchesNearestGroup(
            candidates,
            AnchoredOn(null),
            [At(4, 26, "AbstractionLimits")]);

        Assert.Equal(2, kept.Count);
    }

    [Fact]
    public void ASingleCopyIsKeptHoweverFarFromTheAnchor()
    {
        var only = At(8, 7);

        var kept = FindLabelGroupMatchesHelper.PreferMatchesNearestGroup(
            [only],
            AnchoredOn("AbstractionLimits"),
            [At(4, 26, "AbstractionLimits")]);

        Assert.Same(only, Assert.Single(kept));
    }
}
