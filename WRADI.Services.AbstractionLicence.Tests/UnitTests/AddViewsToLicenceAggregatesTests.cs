using WALE.ProcessFile.Core.Enums;
using WRADI.Core.AbstractionLicence.Enums;
using WRADI.Core.AbstractionLicence.Models;
using WRADI.DocumentType.AbstractionLicence.Helpers;
using WRADI.Services.AbstractionLicence.Tests.Helper;

namespace WRADI.Services.AbstractionLicence.Tests.UnitTests;

/// <summary>
/// Cross-licence view building: one licence's aggregate picking up another licence's
/// equivalent aggregate as a view.
/// </summary>
public class AddViewsToLicenceAggregatesTests
{
    [Fact]
    public void WhenAnotherLicenceHoldsTheSameLinkTheOtherWayRound_ThenItBecomesAView()
    {
        var aggregate = AggregateBuilder.An().For("1/2/3").LinkedTo("4/5/6").Build();
        var mirrored = AggregateBuilder.An().For("4/5/6").LinkedTo("1/2/3").Build();

        AggregateViewHelper.UpdateLicenceAggregatesToBestAndAddViews(
        [
            LicenceBuilder.A().Holding(aggregate).Build(),
            LicenceBuilder.A().Holding(mirrored).Build()
        ]);

        var view = Assert.Single(aggregate.OtherLicenceViews!);
        Assert.Equal(mirrored.Id, view.Id);
        Assert.Equal(AggregateDifferenceName.DifferentOrderOnly, view.Differences[0].Name);
    }

    [Fact]
    public void WhenTheOtherAggregateIsNotEquivalent_ThenNoViewsIsAdded()
    {
        var aggregate = AggregateBuilder.An().For("1/2/3").LinkedTo("4/5/6").Build();
        var unrelated = AggregateBuilder.An().For("7/8/9").LinkedTo("0/0/0").Build();

        AggregateViewHelper.UpdateLicenceAggregatesToBestAndAddViews(
        [
            LicenceBuilder.A().Holding(aggregate).Build(),
            LicenceBuilder.A().Holding(unrelated).Build()
        ]);

        Assert.Null(aggregate.OtherLicenceViews);
    }

    // A view carrying the host aggregate's own Id is dropped, so two licences holding the
    // identical aggregate produce no view at all.
    [Fact]
    public void WhenTheTwoAggregatesAreIdentical_ThenNoViewSurvives()
    {
        var aggregate = AggregateBuilder.An().For("1/2/3").LinkedTo("4/5/6").Build();
        var identical = AggregateBuilder.An().For("1/2/3").LinkedTo("4/5/6").Build();

        AggregateViewHelper.UpdateLicenceAggregatesToBestAndAddViews(
        [
            LicenceBuilder.A().Holding(aggregate).Build(),
            LicenceBuilder.A().Holding(identical).Build()
        ]);

        Assert.Null(aggregate.OtherLicenceViews);
    }

    [Fact]
    public void WhenTheViewIsAlreadyHeld_ThenItIsNotAddedAgain()
    {
        var mirrored = AggregateBuilder.An().For("4/5/6").LinkedTo("1/2/3").Build();

        var aggregate = AggregateBuilder.An()
            .For("1/2/3")
            .LinkedTo("4/5/6")
            .Varying(AggregateView.FromAggregate(
                mirrored,
                [new AggregateDifference { Name = AggregateDifferenceName.CombinedTotalDifferent }],
                null))
            .Build();

        AggregateViewHelper.UpdateLicenceAggregatesToBestAndAddViews(
        [
            LicenceBuilder.A().Holding(aggregate).Build(),
            LicenceBuilder.A().Holding(mirrored).Build()
        ]);

        var view = Assert.Single(aggregate.OtherLicenceViews!);
        Assert.Equal(AggregateDifferenceName.CombinedTotalDifferent, view.Differences[0].Name);
    }

    // No status filter here, unlike the de-duplication passes.
    [Theory]
    [InlineData(ScrapeStatus.Error)]
    [InlineData(ScrapeStatus.TransientError)]
    public void WhenNeitherLicenceExtractedCleanly_ThenTheViewIsStillAdded(ScrapeStatus status)
    {
        var aggregate = AggregateBuilder.An().For("1/2/3").LinkedTo("4/5/6").Build();
        var mirrored = AggregateBuilder.An().For("4/5/6").LinkedTo("1/2/3").Build();

        AggregateViewHelper.UpdateLicenceAggregatesToBestAndAddViews(
        [
            LicenceBuilder.A().ThatDidNotExtractCleanly(status).Holding(aggregate).Build(),
            LicenceBuilder.A().ThatDidNotExtractCleanly(status).Holding(mirrored).Build()
        ]);

        Assert.Single(aggregate.OtherLicenceViews!);
    }

    [Fact]
    public void WhenTheOtherLicenceHasNoAggregates_ThenNothingIsAdded()
    {
        var aggregate = AggregateBuilder.An().For("1/2/3").LinkedTo("4/5/6").Build();

        AggregateViewHelper.UpdateLicenceAggregatesToBestAndAddViews(
        [
            LicenceBuilder.A().Holding(aggregate).Build(),
            LicenceBuilder.A().Build()
        ]);

        Assert.Null(aggregate.OtherLicenceViews);
    }
}
