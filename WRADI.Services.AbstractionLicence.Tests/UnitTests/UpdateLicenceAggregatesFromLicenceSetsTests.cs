using WRADI.Core.AbstractionLicence.Enums;
using WRADI.Core.AbstractionLicence.Helpers;
using WRADI.Core.AbstractionLicence.Models;
using WRADI.Services.AbstractionLicence.Tests.Helper;

namespace WRADI.Services.AbstractionLicence.Tests.UnitTests;

/// <summary>
/// Pushing a licence set's aggregates back down onto the licences the set names.
/// </summary>
public class UpdateLicenceAggregatesFromLicenceSetsTests
{
    [Fact]
    public void WhenTheLicenceAlreadyLinksToEverythingTheSetAggregateNames_ThenItGainsThatAggregate()
    {
        var setAggregate = AggregateBuilder.An().For("1/2/3").LinkedTo("4/5/6").Build();
        var ownAggregate = AggregateBuilder.An().For("1/2/3").Limited(50).Build();

        var licence = LicenceBuilder.A()
            .Numbered("1/2/3")
            .LinkedTo(LicenceBuilder.LinkTo("4/5/6"))
            .Holding(ownAggregate)
            .Build();

        AggregateHelper.UpdateLicenceAggregatesFromLicenceSets(
            [LicenceSetBuilder.A().Containing(licence).WithAggregateSets(setAggregate).Build()],
            [licence]);

        Assert.Equal(2, licence.AbstractionLimits.Aggregates!.Length);
        Assert.Equal(setAggregate.Id, licence.AbstractionLimits.Aggregates![1].Id);
    }

    [Fact]
    public void WhenTheLicenceAlreadyHoldsAnEquivalentAggregate_ThenTheSetAggregateIsNotAdded()
    {
        var setAggregate = AggregateBuilder.An().For("1/2/3").LinkedTo("4/5/6").Build();
        var ownAggregate = AggregateBuilder.An().For("1/2/3").LinkedTo("4/5/6").Build();

        var licence = LicenceBuilder.A()
            .Numbered("1/2/3")
            .LinkedTo(LicenceBuilder.LinkTo("4/5/6"))
            .Holding(ownAggregate)
            .Build();

        AggregateHelper.UpdateLicenceAggregatesFromLicenceSets(
            [LicenceSetBuilder.A().Containing(licence).WithAggregateSets(setAggregate).Build()],
            [licence]);

        Assert.Single(licence.AbstractionLimits.Aggregates!);
        Assert.Equal(ownAggregate.Id, licence.AbstractionLimits.Aggregates![0].Id);
    }

    [Fact]
    public void WhenTheLicencesAggregateIsAViewOfTheSetsAndLinksAreMissing_ThenItIsReplaced()
    {
        var ownAggregate = AggregateBuilder.An().For("1/2/3").Build();
        var diffReason = new AggregateDifference
        {
            Name = AggregateDifferenceName.CombinedTotalDifferent
        };

        var setAggregate = AggregateBuilder.An()
            .For("1/2/3")
            .LinkedTo("4/5/6")
            .Varying(AggregateView.FromAggregate(ownAggregate, [diffReason], null))
            .Build();

        var licence = LicenceBuilder.A().Numbered("1/2/3").Holding(ownAggregate).Build();

        AggregateHelper.UpdateLicenceAggregatesFromLicenceSets(
            [LicenceSetBuilder.A().Containing(licence).WithAggregateSets(setAggregate).Build()],
            [licence]);

        Assert.Single(licence.AbstractionLimits.Aggregates!);
        Assert.Equal(setAggregate.Id, licence.AbstractionLimits.Aggregates![0].Id);
    }

    [Fact]
    public void WhenALinkIsMissing_ThenItIsSynthesisedFromAnotherLicenceInTheSet()
    {
        var setAggregate = AggregateBuilder.An().For("1/2/3").LinkedTo("4/5/6").Build();

        var licence = LicenceBuilder.A()
            .Numbered("1/2/3")
            .Holding(AggregateBuilder.An().For("1/2/3").Build())
            .Build();

        var donor = LicenceBuilder.A()
            .Numbered("9/9/9")
            .LinkedTo(LicenceBuilder.LinkTo(
                "4/5/6",
                [AggregateBuilder.SeenIn("Schedule", linkReason: "named in the aggregate")]))
            .Build();

        AggregateHelper.UpdateLicenceAggregatesFromLicenceSets(
        [
            LicenceSetBuilder.A().Containing(licence, donor).WithAggregateSets(setAggregate).Build()
        ],
        [licence, donor]);

        var synthesised = Assert.Single(licence.LinkedLicences);
        Assert.Equal("4/5/6", synthesised.LicenceNumber);
        Assert.True(synthesised.IsBecauseOfAggregate);
        Assert.Equal("Schedule", synthesised.ContainedIn![0].SectionName);
        Assert.Equal("named in the aggregate", synthesised.ContainedIn![0].LinkReason);
        Assert.Equal(InformationDirection.ReferencedAlongside, synthesised.ContainedIn![0].Direction);
        Assert.Equal("9/9/9", synthesised.ContainedIn![0].SourceLicence);

        // The entry is cloned from the donor's, so only Direction and SourceLicence are set here -
        // Source stays as the donor saw it.
        Assert.Equal(InformationSource.Document, synthesised.ContainedIn![0].Source);
    }

    // The licence's own aggregate covers fewer licences for the same total, so the set aggregate
    // counts as its superset and absorbs it rather than sitting beside it.
    [Fact]
    public void WhenTheSetAggregateCoversTheLicencesOwn_ThenTheOwnBecomesAViewOfIt()
    {
        var setAggregate = AggregateBuilder.An().For("1/2/3").LinkedTo("4/5/6").Build();
        var ownAggregate = AggregateBuilder.An().For("1/2/3").Build();

        var licence = LicenceBuilder.A().Numbered("1/2/3").Holding(ownAggregate).Build();

        var donor = LicenceBuilder.A()
            .Numbered("9/9/9")
            .LinkedTo(LicenceBuilder.LinkTo("4/5/6", [AggregateBuilder.SeenIn()]))
            .Build();

        AggregateHelper.UpdateLicenceAggregatesFromLicenceSets(
        [
            LicenceSetBuilder.A().Containing(licence, donor).WithAggregateSets(setAggregate).Build()
        ],
        [licence, donor]);

        Assert.Single(licence.AbstractionLimits.Aggregates!);
        Assert.Equal("123--LLPO-456-C100", licence.AbstractionLimits.Aggregates![0].Id);
        Assert.Equal(setAggregate.Id, licence.AbstractionLimits.Aggregates![0].Id);
        Assert.NotNull(licence.AbstractionLimits.Aggregates![0].OtherLicenceViews);
        Assert.Single(licence.AbstractionLimits.Aggregates![0].OtherLicenceViews!);
        Assert.Equal("123--LLPO-C100", licence.AbstractionLimits.Aggregates![0].OtherLicenceViews![0].Id);
        Assert.Equal(ownAggregate.Id, licence.AbstractionLimits.Aggregates![0].OtherLicenceViews![0].Id);

        // NOTE - This function is just updating the licences aggregates, NOT the licence sets aggregates,
        // so the following property is not set
        Assert.Null(setAggregate.OtherLicenceViews);
    }

    [Fact]
    public void WhenTheDonorLinkHasNoContainedInEntries_ThenTheSynthesisedLinkHasNoneEither()
    {
        var setAggregate = AggregateBuilder.An().For("1/2/3").LinkedTo("4/5/6").Build();

        var licence = LicenceBuilder.A()
            .Numbered("1/2/3")
            .Holding(AggregateBuilder.An().For("1/2/3").Build())
            .Build();

        var donor = LicenceBuilder.A()
            .Numbered("9/9/9")
            .LinkedTo(LicenceBuilder.LinkTo("4/5/6", []))
            .Build();

        AggregateHelper.UpdateLicenceAggregatesFromLicenceSets(
        [
            LicenceSetBuilder.A()
                .Containing(licence, donor)
                .WithAggregateSets(setAggregate)
                .Build()
        ],
        [licence, donor]);

        var synthesised = Assert.Single(licence.LinkedLicences);
        Assert.Equal("4/5/6", synthesised.LicenceNumber);
        Assert.Empty(synthesised.ContainedIn!);
    }

    // Licences are matched on the number exactly as written, unlike Aggregate.Id, which strips
    // separators first - so the same licence written two ways is not found.
    [Fact]
    public void WhenTheLicenceNumberIsWrittenWithDifferentSeparators_ThenTheLicenceIsNotFound()
    {
        var setAggregate = AggregateBuilder.An().For("1/2/3").LinkedTo("4/5/6").Build();
        var ownAggregate = AggregateBuilder.An().For("1/2/3").Limited(50).Build();

        var licence = LicenceBuilder.A()
            .Numbered("1 2 3")
            .LinkedTo(LicenceBuilder.LinkTo("4/5/6"))
            .Holding(ownAggregate)
            .Build();

        AggregateHelper.UpdateLicenceAggregatesFromLicenceSets(
            [LicenceSetBuilder.A().Containing(licence).WithAggregateSets(setAggregate).Build()],
            [licence]);

        Assert.Same(ownAggregate, Assert.Single(licence.AbstractionLimits.Aggregates!));
    }

    [Fact]
    public void WhenTheSetHasNoAggregateSets_ThenNothingChanges()
    {
        var ownAggregate = AggregateBuilder.An().For("1/2/3").Build();
        var licence = LicenceBuilder.A().Numbered("1/2/3").Holding(ownAggregate).Build();

        AggregateHelper.UpdateLicenceAggregatesFromLicenceSets(
            [LicenceSetBuilder.A().Containing(licence).Build()],
            [licence]);

        Assert.Same(ownAggregate, Assert.Single(licence.AbstractionLimits.Aggregates!));
    }

    [Fact]
    public void WhenTheSetAggregateHasNoLinkedLicences_ThenItIsSkipped()
    {
        var setAggregate = AggregateBuilder.An().For("1/2/3").WithNullLinkedLicences().Build();
        var ownAggregate = AggregateBuilder.An().For("1/2/3").Build();
        var licence = LicenceBuilder.A().Numbered("1/2/3").Holding(ownAggregate).Build();

        AggregateHelper.UpdateLicenceAggregatesFromLicenceSets(
            [LicenceSetBuilder.A().Containing(licence).WithAggregateSets(setAggregate).Build()],
            [licence]);

        Assert.Same(ownAggregate, Assert.Single(licence.AbstractionLimits.Aggregates!));
    }

    [Fact]
    public void WhenTheNamedLicenceHasNoAggregates_ThenItIsLeftAlone()
    {
        var setAggregate = AggregateBuilder.An().For("1/2/3").LinkedTo("4/5/6").Build();

        var licence = LicenceBuilder.A()
            .Numbered("6/7/8")
            .LinkedTo(LicenceBuilder.LinkTo("4/5/6"))
            .Build();

        AggregateHelper.UpdateLicenceAggregatesFromLicenceSets(
            [LicenceSetBuilder.A().Containing(licence).WithAggregateSets(setAggregate).Build()],
            [licence]);

        Assert.Null(licence.AbstractionLimits.Aggregates);
    }
}
