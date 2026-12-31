using WRADI.Core.AbstractionLicence.Enums;
using WRADI.Core.AbstractionLicence.Helpers;
using WRADI.Core.AbstractionLicence.Models;
using WRADI.Services.AbstractionLicence.Tests.Helper;

namespace WRADI.Services.AbstractionLicence.Tests.UnitTests;

/// <summary>
/// Newer / older and effective date differences are the most important, so should be listed before any others.
/// </summary>
public class AggregateDifferenceOrderTests
{
    private static AggregateDifferenceName[] Order(params AggregateDifferenceName[] names) =>
        AggregateDifference
            .InOrderOfImportance(names.Select(name => new AggregateDifference { Name = name }))
            .Select(difference => difference.Name)
            .ToArray();

    [Theory]
    [InlineData(AggregateDifferenceName.IsNewer)]
    [InlineData(AggregateDifferenceName.IsNewerButOtherwiseIdentical)]
    [InlineData(AggregateDifferenceName.IsOlder)]
    [InlineData(AggregateDifferenceName.IsOlderButOtherwiseIdentical)]
    [InlineData(AggregateDifferenceName.EffectiveDatesAreDifferent)]
    public void WhenADifferenceIsDateRelated_ThenItGoesFirst(AggregateDifferenceName dateRelated)
    {
        Assert.Equal(
            [dateRelated, AggregateDifferenceName.AsIssued, AggregateDifferenceName.MissingLinkedLicences],
            Order(AggregateDifferenceName.AsIssued, AggregateDifferenceName.MissingLinkedLicences, dateRelated));
    }

    // These involve dates, but don't say which aggregate is the more recent
    [Theory]
    [InlineData(AggregateDifferenceName.MissingIssuedDate)]
    [InlineData(AggregateDifferenceName.TimeCutoffIsDifferent)]
    [InlineData(AggregateDifferenceName.TimePeriodIsDifferent)]
    public void WhenADifferenceDoesNotCompareIssueOrEffectiveDates_ThenItIsNotMoved(AggregateDifferenceName name)
    {
        Assert.Equal(
            [AggregateDifferenceName.IsNewer, AggregateDifferenceName.MissingLinkedLicences, name],
            Order(AggregateDifferenceName.MissingLinkedLicences, name, AggregateDifferenceName.IsNewer));
    }

    [Fact]
    public void WhenThereAreSeveralOfEachKind_ThenEachKindKeepsItsOriginalOrder()
    {
        Assert.Equal(
            [
                AggregateDifferenceName.IsOlder,
                AggregateDifferenceName.EffectiveDatesAreDifferent,
                AggregateDifferenceName.MissingLinkedLicences,
                AggregateDifferenceName.AdditionalLimits,
                AggregateDifferenceName.CombinedTotalDifferent
            ],
            Order(
                AggregateDifferenceName.MissingLinkedLicences,
                AggregateDifferenceName.IsOlder,
                AggregateDifferenceName.AdditionalLimits,
                AggregateDifferenceName.EffectiveDatesAreDifferent,
                AggregateDifferenceName.CombinedTotalDifferent));
    }

    [Fact]
    public void WhenNoDifferencesAreDateRelated_ThenTheOrderIsUnchanged()
    {
        AggregateDifferenceName[] names =
        [
            AggregateDifferenceName.PurposesAreDifferent,
            AggregateDifferenceName.MissingLimits,
            AggregateDifferenceName.AdditionalLinkedLicences
        ];

        Assert.Equal(names, Order(names));
    }

    [Fact]
    public void WhenThereAreNoDifferences_ThenNoneAreReturned()
    {
        Assert.Empty(Order());
    }

    [Fact]
    public void WhenComparingTwoAggregates_ThenTheDateReasonIsFirst()
    {
        var aggregate = AggregateBuilder.An().For("1/2/3").LinkedTo("4/5/6").Limited(60).Build();
        aggregate.IssueDate = new DateTime(2020, 1, 1);

        var other = AggregateBuilder.An().For("4/5/6").LinkedTo("1/2/3").Limited(30).Build();
        other.IssueDate = new DateTime(2015, 1, 1);

        AggregateHelper.AreAggregatesSimilarEnoughToGroup(
            aggregate, other, false, ReasonPerspective.Aggregate, out _, out var reasons);

        Assert.True(reasons.Length > 1);
        Assert.Equal(AggregateDifferenceName.IsNewer, reasons[0].Name);
    }

    // Only the second view has a date difference, so the merged reasons need ordering, not just each view's own
    [Fact]
    public void WhenOnlyALaterViewHasADateDifference_ThenItIsStillFirstInTheDiscrepancies()
    {
        var sameDateView = AggregateBuilder.An().For("4/5/6").LinkedTo("1/2/3").Limited(30).BuildView();
        sameDateView.IssueDate = new DateTime(2020, 1, 1);

        var olderView = AggregateBuilder.An().For("4/5/6").LinkedTo("1/2/3").Limited(60).BuildView();
        olderView.IssueDate = new DateTime(2015, 1, 1);

        var aggregate = AggregateBuilder.An()
            .For("1/2/3").LinkedTo("4/5/6").Limited(60).Varying(sameDateView, olderView).Build();
        aggregate.IssueDate = new DateTime(2020, 1, 1);

        var licence = LicenceBuilder.A().Numbered("1/2/3").Holding(aggregate).Build();

        var licenceSet = LicenceSetBuilder.A().Containing(licence).Build();

        AggregateHelper.SetDiscrepancyInfo([licenceSet], [licence]);

        var reasons = aggregate.Discrepancies!.Reasons;

        Assert.True(reasons.Length > 1);
        Assert.Equal(AggregateDifferenceName.IsNewerButOtherwiseIdentical, reasons[0].Name);
    }
}
