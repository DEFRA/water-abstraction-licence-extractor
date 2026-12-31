using WRADI.Core.AbstractionLicence.Enums;
using WRADI.Core.AbstractionLicence.Helpers;
using WRADI.Core.AbstractionLicence.Models;
using WRADI.Services.AbstractionLicence.Tests.Helper;

namespace WRADI.Services.AbstractionLicence.Tests.UnitTests;

/// <summary>
/// From a view's perspective, additional / missing describe what the view has compared with the aggregate. The
/// labels are for display, so shouldn't affect how similar the two are or whether they get grouped.
/// </summary>
public class ViewLinkedLicenceLabelTests
{
    private static (bool SimilarEnough, int? Percentage, AggregateDifferenceName[] Names) Compare(
        string[] aggregateLinks,
        string[] viewLinks,
        ReasonPerspective perspective)
    {
        var aggregate = AggregateBuilder.An().For("1/2/3").LinkedTo(aggregateLinks).Build();
        var view = AggregateBuilder.An().For("1/2/3").LinkedTo(viewLinks).Build();

        var similarEnough = AggregateHelper.AreAggregatesSimilarEnoughToGroup(
            aggregate, view, false, perspective, out var percentage, out var reasons);

        return (similarEnough, percentage, reasons.Select(r => r.Name).ToArray());
    }

    [Fact]
    public void WhenTheViewHasMoreLicences_ThenTheyAreAdditional_AndItIsStillSimilarEnough()
    {
        var (similarEnough, percentage, names) = Compare(["A", "B"], ["A", "B", "C"], ReasonPerspective.View);

        Assert.Equal([AggregateDifferenceName.AdditionalLinkedLicences], names);
        Assert.Equal(95, percentage);
        Assert.True(similarEnough);
    }

    [Fact]
    public void WhenTheViewHasFewerLicences_ThenTheyAreMissing()
    {
        var (similarEnough, percentage, names) = Compare(["A", "B", "C"], ["A", "B"], ReasonPerspective.View);

        Assert.Equal([AggregateDifferenceName.MissingLinkedLicences], names);
        Assert.Equal(95, percentage);
        Assert.True(similarEnough);
    }

    [Fact]
    public void WhenTheViewHasBothAdditionalAndMissing_ThenBothAreListed_ButTheScoreIsOnlyReducedOnce()
    {
        var (similarEnough, percentage, names) = Compare(["A", "B"], ["A", "C"], ReasonPerspective.View);

        Assert.Equal(
            [AggregateDifferenceName.MissingLinkedLicences, AggregateDifferenceName.AdditionalLinkedLicences],
            names);
        Assert.Equal(90, percentage);
        Assert.True(similarEnough);
    }

    [Fact]
    public void WhenFromTheAggregatesPerspective_ThenNothingHasChanged()
    {
        var viewHasMore = Compare(["A", "B"], ["A", "B", "C"], ReasonPerspective.Aggregate);

        Assert.Equal([AggregateDifferenceName.MissingLinkedLicences], viewHasMore.Names);
        Assert.Equal(95, viewHasMore.Percentage);
        Assert.True(viewHasMore.SimilarEnough);

        var aggregateHasMore = Compare(["A", "B", "C"], ["A", "B"], ReasonPerspective.Aggregate);

        Assert.Equal([AggregateDifferenceName.AdditionalLinkedLicences], aggregateHasMore.Names);
        Assert.False(aggregateHasMore.SimilarEnough);

        var both = Compare(["A", "B"], ["A", "C"], ReasonPerspective.Aggregate);

        Assert.Equal(90, both.Percentage);
        Assert.False(both.SimilarEnough);
    }
}
