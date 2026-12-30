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

    // The filter names LicencesGroupedByLineage directly rather than the type it was asked about,
    // so a lineage reference is stripped even when another type is being considered.
    [Fact]
    public void WhenAnotherTypeIsConsidered_ThenLineageReferencesAreStillStripped()
    {
        var encompassing = SetOf(Limits, "1/2/3", "4/5/6");
        var licence = encompassing.Licences[0];
        licence.LicenceSets =
        [
            Reference(encompassing.LicenceSetId, Limits),
            Reference("HIS-some-lineage-set", Lineage),
            Reference("LIM-some-other-limits-set", Limits)
        ];

        LicenceSetHelper.PreferEncompassingLicenceSets(
            [encompassing, SetOf(Limits, "1/2/3")]);

        Assert.Equal(
            [encompassing.LicenceSetId, "HIS-some-lineage-set"],
            licence.LicenceSets.Select(ls => ls.LicenceSetId));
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
