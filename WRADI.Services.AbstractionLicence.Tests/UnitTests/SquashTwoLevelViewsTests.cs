using WALE.ProcessFile.Core.Enums;
using WRADI.DocumentType.AbstractionLicence.Helpers;
using WRADI.Services.AbstractionLicence.Tests.Helper;

namespace WRADI.Services.AbstractionLicence.Tests.UnitTests;

/// <summary>
/// Flattening a view's own views up into its parent's list.
/// </summary>
public class SquashTwoLevelViewsTests
{
    [Fact]
    public void WhenNoViewIsNested_ThenTheListComesBackUnchanged()
    {
        var squashed = AggregateViewHelper.SquashTwoLevelViews(
        [
            AggregateBuilder.An().For("1/2/3").BuildView(),
            AggregateBuilder.An().For("4/5/6").BuildView()
        ]);

        Assert.Equal(2, squashed.Count);
    }

    [Fact]
    public void WhenAViewIsNested_ThenItIsPromotedAndItsParentIsEmptied()
    {
        var parent = AggregateBuilder.An()
            .For("1/2/3")
            .Varying(AggregateBuilder.An().For("4/5/6").BuildView())
            .BuildView();

        var squashed = AggregateViewHelper.SquashTwoLevelViews([parent]);

        Assert.Equal(2, squashed.Count);
        Assert.Null(parent.OtherLicenceViews);
    }

    [Fact]
    public void WhenTheNestedViewIsAlreadyInTheList_ThenItIsNotPromotedAgain()
    {
        var parent = AggregateBuilder.An()
            .For("1/2/3")
            .Varying(AggregateBuilder.An().For("4/5/6").BuildView())
            .BuildView();

        var squashed = AggregateViewHelper.SquashTwoLevelViews(
            [parent, AggregateBuilder.An().For("4/5/6").BuildView()]);

        Assert.Equal(2, squashed.Count);
    }

    // Containment is tested against the list that came in, not the list being built, so a child
    // nested under two different parents is promoted once for each of them.
    [Fact]
    public void WhenTwoParentsNestTheSameChild_ThenItIsPromotedTwice()
    {
        var firstParent = AggregateBuilder.An()
            .For("1/2/3")
            .Varying(AggregateBuilder.An().For("7/8/9").BuildView())
            .BuildView();

        var secondParent = AggregateBuilder.An()
            .For("4/5/6")
            .Varying(AggregateBuilder.An().For("7/8/9").BuildView())
            .BuildView();

        var squashed = AggregateViewHelper.SquashTwoLevelViews(
            [firstParent, secondParent]);

        Assert.Equal(2, squashed.Count(v => v.SourceLicenceNumber == "7/8/9"));
    }

    // Only the top level is flattened. A promoted child keeps its own views, which is the
    // shape AssertNoMultipleLevelViews throws on.
    [Fact]
    public void WhenViewsAreThreeDeep_ThenThePromotedChildKeepsItsOwn()
    {
        var grandchild = AggregateBuilder.An().For("7/8/9").BuildView();

        var child = AggregateBuilder.An().For("4/5/6").Varying(grandchild).BuildView();
        var parent = AggregateBuilder.An().For("1/2/3").Varying(child).BuildView();

        var squashed = AggregateViewHelper.SquashTwoLevelViews([parent]);

        Assert.Equal(2, squashed.Count);
        Assert.Same(grandchild, Assert.Single(child.OtherLicenceViews!));
    }

    [Fact]
    public void WhenALicencesAggregateHasNestedViews_ThenTheyArePromoted()
    {
        var parent = AggregateBuilder.An()
            .For("1/2/3")
            .Varying(AggregateBuilder.An().For("4/5/6").BuildView())
            .BuildView();

        var aggregate = AggregateBuilder.An().For("1/1/1").Varying(parent).Build();

        AggregateViewHelper.SquashTwoLevelViews(
            [LicenceBuilder.A().Holding(aggregate).Build()]);

        Assert.Equal(2, aggregate.OtherLicenceViews!.Length);
    }

    // Unlike the de-duplication passes, this one has no status filter.
    [Theory]
    [InlineData(ScrapeStatus.Error)]
    [InlineData(ScrapeStatus.TransientError)]
    public void WhenTheLicenceDidNotExtractCleanly_ThenItsViewsAreStillSquashed(ScrapeStatus status)
    {
        var parent = AggregateBuilder.An()
            .For("1/2/3")
            .Varying(AggregateBuilder.An().For("4/5/6").BuildView())
            .BuildView();

        var aggregate = AggregateBuilder.An().For("1/1/1").Varying(parent).Build();

        AggregateViewHelper.SquashTwoLevelViews(
        [
            LicenceBuilder.A().ThatDidNotExtractCleanly(status).Holding(aggregate).Build()
        ]);

        Assert.Equal(2, aggregate.OtherLicenceViews!.Length);
    }

    [Fact]
    public void WhenALicenceHasNoAggregates_ThenSquashingDoesNothing()
    {
        var licence = LicenceBuilder.A().Build();

        AggregateViewHelper.SquashTwoLevelViews([licence]);

        Assert.Null(licence.AbstractionLimits.Aggregates);
    }

    [Fact]
    public void WhenALicenceSetHasAggregateSets_ThenBothItsLicencesAndItsSetsAreSquashed()
    {
        var licenceParent = AggregateBuilder.An()
            .For("1/2/3")
            .Varying(AggregateBuilder.An().For("4/5/6").BuildView())
            .BuildView();

        var licenceAggregate = AggregateBuilder.An().For("1/1/1").Varying(licenceParent).Build();

        var setParent = AggregateBuilder.An()
            .For("2/3/4")
            .Varying(AggregateBuilder.An().For("5/6/7").BuildView())
            .BuildView();

        var setAggregate = AggregateBuilder.An().For("1/1/1").Varying(setParent).Build();

        AggregateViewHelper.SquashTwoLevelViews(
        [
            LicenceSetBuilder.A()
                .Containing(LicenceBuilder.A().Holding(licenceAggregate).Build())
                .WithAggregateSets(setAggregate)
                .Build()
        ]);

        Assert.Equal(2, licenceAggregate.OtherLicenceViews!.Length);
        Assert.Equal(2, setAggregate.OtherLicenceViews!.Length);
    }

    [Fact]
    public void WhenALicenceSetHasNoAggregateSets_ThenItsLicencesAreStillSquashed()
    {
        var parent = AggregateBuilder.An()
            .For("1/2/3")
            .Varying(AggregateBuilder.An().For("4/5/6").BuildView())
            .BuildView();

        var aggregate = AggregateBuilder.An().For("1/1/1").Varying(parent).Build();

        AggregateViewHelper.SquashTwoLevelViews(
        [
            LicenceSetBuilder.A()
                .Containing(LicenceBuilder.A().Holding(aggregate).Build())
                .Build()
        ]);

        Assert.Equal(2, aggregate.OtherLicenceViews!.Length);
    }
}