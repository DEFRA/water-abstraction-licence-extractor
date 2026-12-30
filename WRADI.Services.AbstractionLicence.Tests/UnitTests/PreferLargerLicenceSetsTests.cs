using WRADI.Core.AbstractionLicence.Enums;
using WRADI.Core.AbstractionLicence.Models;
using WRADI.DocumentType.AbstractionLicence.Helpers;
using WRADI.Services.AbstractionLicence.Tests.Helper;

namespace WRADI.Services.AbstractionLicence.Tests.UnitTests;

public class PreferLargerLicenceSetsTests
{
    private const LicenceSetType Lineage = LicenceSetType.LicencesGroupedByLineage;
    private const LicenceSetType Limits = LicenceSetType.LicencesGroupedByAbstractionLimits;

    [Fact]
    public void WhenASetIsOfAnotherType_ThenItPassesThrough()
    {
        var other = SetOf(Limits, "1/2/3");

        var result = LicenceSetHelper.PreferEncompassingLicenceSets([other]);

        Assert.Same(other, Assert.Single(result));
    }

    [Fact]
    public void WhenTypesAreMixed_ThenOtherTypesComeFirst()
    {
        var considered = SetOf(Lineage, "1/2/3");
        var untouched = SetOf(Limits, "4/5/6");

        var result = LicenceSetHelper.PreferEncompassingLicenceSets(
            [considered, untouched]);

        Assert.Equal([considered, untouched], result);
    }

    [Fact]
    public void WhenALargerSetContainsAllOfASmallerOne_ThenOnlyTheLargerSurvives()
    {
        var smaller = SetOf(Lineage, "1/2/3");
        var larger = SetOf(Lineage, "1/2/3", "4/5/6");

        var result = LicenceSetHelper.PreferEncompassingLicenceSets(
            [smaller, larger]);

        Assert.Same(larger, Assert.Single(result));
    }

    [Fact]
    public void WhenTwoSetsAreTheSameSize_ThenBothSurvive()
    {
        var result = LicenceSetHelper.PreferEncompassingLicenceSets(
            [SetOf(Lineage, "1/2/3"), SetOf(Lineage, "4/5/6")]);

        Assert.Equal(2, result.Count);
    }

    [Fact]
    public void WhenASetIsDropped_ThenItsLicencesNoLongerReferenceIt()
    {
        var smaller = SetOf(Lineage, "1/2/3");
        var droppedId = smaller.LicenceSetId;
        smaller.Licences[0].LicenceSets = [Reference(droppedId, Lineage)];

        LicenceSetHelper.PreferEncompassingLicenceSets(
            [smaller, SetOf(Lineage, "1/2/3", "4/5/6")]);

        Assert.Empty(smaller.Licences[0].LicenceSets);
    }

    [Fact]
    public void WhenALicenceReferencesSetsOfSeveralTypes_ThenOnlyTheSetsThatAreOutputAreKept()
    {
        var encompassing = SetOf(Limits, "1/2/3", "4/5/6");
        var lineage = SetOf(Lineage, "1/2/3");
        var licence = encompassing.Licences[0];
        licence.LicenceSets =
        [
            Reference(encompassing.LicenceSetId, Limits),
            Reference(lineage.LicenceSetId, Lineage),
            Reference("LIM-some-other-limits-set", Limits)
        ];

        LicenceSetHelper.PreferEncompassingLicenceSets(
            [encompassing, SetOf(Limits, "1/2/3"), lineage]);

        Assert.Equal(
            [encompassing.LicenceSetId, lineage.LicenceSetId],
            licence.LicenceSets.Select(ls => ls.LicenceSetId));
    }

    // References are shared between every copy of a licence, so a copy that is only in a set of another type
    // can still reference the dropped set
    [Theory]
    [InlineData(Limits, Lineage)]
    [InlineData(Lineage, Limits)]
    [InlineData(Limits, LicenceSetType.LicencesGroupedByOtherThenLimitsAndLineage)]
    [InlineData(Limits, LicenceSetType.SingleLicenceOnly)]
    public void WhenASetIsDropped_ThenCopiesInSetsOfOtherTypesNoLongerReferenceIt(
        LicenceSetType droppedType,
        LicenceSetType otherType)
    {
        var smaller = SetOf(droppedType, "1/2/3");
        var larger = SetOf(droppedType, "1/2/3", "4/5/6");
        var other = SetOf(otherType, "1/2/3");

        foreach (var licenceSet in new[] { smaller, larger, other })
        {
            licenceSet.Licences[0].LicenceSets =
            [
                Reference(smaller.LicenceSetId, droppedType),
                Reference(larger.LicenceSetId, droppedType),
                Reference(other.LicenceSetId, otherType)
            ];
        }

        LicenceSetHelper.PreferEncompassingLicenceSets([smaller, larger, other]);

        foreach (var licenceSet in new[] { smaller, larger, other })
        {
            Assert.Equal(
                [larger.LicenceSetId, other.LicenceSetId],
                licenceSet.Licences[0].LicenceSets.Select(ls => ls.LicenceSetId));
        }
    }

    // Each set holds its own copy of a shared licence, so every surviving copy needs the dropped set removing
    [Fact]
    public void WhenTwoLargerSetsContainADroppedSet_ThenBothOnlyReferenceTheSurvivingSets()
    {
        var smaller = SetOf(Limits, "1/2/3");
        var firstLarger = SetOf(Limits, "1/2/3", "4/5/6");
        var secondLarger = SetOf(Limits, "1/2/3", "7/8/9");
        var droppedId = smaller.LicenceSetId;

        foreach (var licenceSet in new[] { smaller, firstLarger, secondLarger })
        {
            licenceSet.Licences[0].LicenceSets =
            [
                Reference(droppedId, Limits),
                Reference(firstLarger.LicenceSetId, Limits),
                Reference(secondLarger.LicenceSetId, Limits)
            ];
        }

        var result = LicenceSetHelper.PreferEncompassingLicenceSets(
            [smaller, firstLarger, secondLarger]);

        Assert.Equal([firstLarger, secondLarger], result);
        Assert.Equal(
            [firstLarger.LicenceSetId, secondLarger.LicenceSetId],
            firstLarger.Licences[0].LicenceSets.Select(ls => ls.LicenceSetId));
        Assert.Equal(
            [firstLarger.LicenceSetId, secondLarger.LicenceSetId],
            secondLarger.Licences[0].LicenceSets.Select(ls => ls.LicenceSetId));
    }

    [Fact]
    public void WhenAnAggregateReferencesADroppedSet_ThenItReferencesTheLargerSetItsLicenceIsIn()
    {
        var smaller = SetOf(Limits, "1/2/3");
        var firstLarger = SetOf(Limits, "1/2/3", "4/5/6");
        var secondLarger = SetOf(Limits, "1/2/3", "7/8/9");
        var droppedId = smaller.LicenceSetId;

        foreach (var licenceSet in new[] { smaller, firstLarger, secondLarger })
        {
            licenceSet.Licences[0].AbstractionLimits.Aggregates =
                [AggregateBuilder.An().InLicenceSet(droppedId).Build()];
        }

        LicenceSetHelper.PreferEncompassingLicenceSets(
            [smaller, firstLarger, secondLarger]);

        Assert.Equal(
            firstLarger.LicenceSetId,
            firstLarger.Licences[0].AbstractionLimits.Aggregates![0].LicenceSetId);
        Assert.Equal(
            secondLarger.LicenceSetId,
            secondLarger.Licences[0].AbstractionLimits.Aggregates![0].LicenceSetId);
    }

    // The licence's own set isn't a replacement when it lacks some of the dropped set's licences
    [Fact]
    public void WhenAnAggregatesOwnSetDoesNotContainTheDroppedSet_ThenItReferencesTheSetThatDoes()
    {
        var dropped = SetOf(Limits, "1/2/3", "4/5/6");
        var overlapping = SetOf(Limits, "1/2/3", "7/8/9");
        var encompassing = SetOf(Limits, "1/2/3", "4/5/6", "10/11/12");

        overlapping.Licences[0].AbstractionLimits.Aggregates =
        [
            AggregateBuilder.An().InLicenceSet(dropped.LicenceSetId).Build(),
            AggregateBuilder.An().InLicenceSet(overlapping.LicenceSetId).Build()
        ];

        LicenceSetHelper.PreferEncompassingLicenceSets(
            [dropped, overlapping, encompassing]);

        Assert.Equal(
            [encompassing.LicenceSetId, overlapping.LicenceSetId],
            overlapping.Licences[0].AbstractionLimits.Aggregates!.Select(agg => agg.LicenceSetId));
    }

    [Fact]
    public void WhenAnAggregatesViewsReferenceADroppedSet_ThenTheyReferenceTheLargerSet()
    {
        var smaller = SetOf(Limits, "1/2/3");
        var larger = SetOf(Limits, "1/2/3", "4/5/6");
        var droppedId = smaller.LicenceSetId;

        var aggregate = AggregateBuilder.An()
            .InLicenceSet(larger.LicenceSetId)
            .Varying(AggregateBuilder.An().InLicenceSet(droppedId).BuildView())
            .Build();

        aggregate.IssuedDocumentView = AggregateBuilder.An().InLicenceSet(droppedId).BuildView();
        aggregate.HistoricalViews = [AggregateBuilder.An().InLicenceSet(droppedId).BuildView()];
        larger.Licences[0].AbstractionLimits.Aggregates = [aggregate];

        LicenceSetHelper.PreferEncompassingLicenceSets([smaller, larger]);

        Assert.Equal(larger.LicenceSetId, aggregate.OtherLicenceViews![0].LicenceSetId);
        Assert.Equal(larger.LicenceSetId, aggregate.IssuedDocumentView.LicenceSetId);
        Assert.Equal(larger.LicenceSetId, aggregate.HistoricalViews[0].LicenceSetId);
    }

    // Aggregates are shared between every copy of a licence too, whatever type of set the copy is in
    [Theory]
    [InlineData(Limits, Lineage)]
    [InlineData(Lineage, Limits)]
    [InlineData(Limits, LicenceSetType.LicencesGroupedByOtherThenLimitsAndLineage)]
    [InlineData(Lineage, LicenceSetType.LicencesGroupedByOtherThenLimitsAndLineage)]
    [InlineData(Limits, LicenceSetType.SingleLicenceOnly)]
    [InlineData(Lineage, LicenceSetType.SingleLicenceOnly)]
    public void WhenASetIsDropped_ThenAggregatesOnCopiesInSetsOfOtherTypesReferenceTheLargerSet(
        LicenceSetType droppedType,
        LicenceSetType otherType)
    {
        var smaller = SetOf(droppedType, "1/2/3");
        var larger = SetOf(droppedType, "1/2/3", "4/5/6");
        var other = SetOf(otherType, "1/2/3");

        var aggregate = AggregateBuilder.An()
            .InLicenceSet(smaller.LicenceSetId)
            .Varying(AggregateBuilder.An().InLicenceSet(smaller.LicenceSetId).BuildView())
            .Build();

        var ownSetAggregate = AggregateBuilder.An().InLicenceSet(other.LicenceSetId).Build();
        other.Licences[0].AbstractionLimits.Aggregates = [aggregate, ownSetAggregate];

        LicenceSetHelper.PreferEncompassingLicenceSets([other, smaller, larger]);

        Assert.Equal(larger.LicenceSetId, aggregate.LicenceSetId);
        Assert.Equal(larger.LicenceSetId, aggregate.OtherLicenceViews![0].LicenceSetId);
        Assert.Equal(other.LicenceSetId, ownSetAggregate.LicenceSetId);
    }

    // The same aggregate instance can be on several copies, so the copy in a set that can replace the dropped one
    // decides which set it references
    [Fact]
    public void WhenAnAggregateIsSharedWithASetOfAnotherType_ThenItReferencesTheLargerSetItIsIn()
    {
        var other = SetOf(Lineage, "1/2/3");
        var smaller = SetOf(Limits, "1/2/3");
        var firstLarger = SetOf(Limits, "1/2/3", "4/5/6");
        var secondLarger = SetOf(Limits, "1/2/3", "7/8/9");
        var aggregate = AggregateBuilder.An().InLicenceSet(smaller.LicenceSetId).Build();

        other.Licences[0].AbstractionLimits.Aggregates = [aggregate];
        secondLarger.Licences[0].AbstractionLimits.Aggregates = [aggregate];

        LicenceSetHelper.PreferEncompassingLicenceSets([other, smaller, firstLarger, secondLarger]);

        Assert.Equal(secondLarger.LicenceSetId, aggregate.LicenceSetId);
    }

    private static LicenceSetReference Reference(string? licenceSetId, LicenceSetType licenceSetType)
    {
        return new LicenceSetReference
        {
            LicenceSetId = licenceSetId,
            LicenceSetType = licenceSetType
        };
    }

    private static LicenceSet SetOf(LicenceSetType licenceSetType, params string[] licenceNumbers)
    {
        return new LicenceSet
        {
            LicenceSetType = licenceSetType,
            Licences = licenceNumbers
                .Select(licenceNumber => LicenceBuilder.A().Numbered(licenceNumber).Build())
                .ToArray()
        };
    }
}
