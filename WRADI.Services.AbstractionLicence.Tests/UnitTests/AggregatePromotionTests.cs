using WRADI.Core.AbstractionLicence.Models;
using WRADI.Core.AbstractionLicence.Helpers;
using WRADI.Core.AbstractionLicence.Enums;

namespace WRADI.Services.AbstractionLicence.Tests.UnitTests;

/// A limit group becomes an aggregate when it covers more of the licence than its siblings do.
/// The cases below are taken from documents adjudicated by hand, where the rule reported
/// roughly one individual limit as an aggregate for every genuine one.
public class AggregatePromotionTests
{
    private static Point P(string id, bool implicitly_ = false) =>
        new() { Id = id, IsImplicit = implicitly_ };

    private static Purpose U(string id, bool implicitly_ = false) =>
        new() { Id = id, IsImplicit = implicitly_ };

    private static AbstractionLimitGroup Group(
        string documentIdentifier,
        Point[]? points = null,
        Purpose[]? purposes = null) =>
        new()
        {
            DocumentIdentifier = documentIdentifier,
            Points = points,
            Purposes = purposes,
            Limits = [new AbstractionLimit { Value = 100, Units = "cubic metres" }]
        };

    private static (AbstractionLimitGroup[] Individuals, Aggregate[] Aggregates) Promote(
        AbstractionLimitGroup[] individuals,
        PointOfAbstraction[] points,
        PurposeOfAbstraction[] purposes,
        Aggregate[]? existing = null) =>
        AggregateHelper.PromoteAnyIndividualLimitsThatShouldBeAggregates(
            individuals, existing ?? [], points, purposes, "1/23/45/0001", "LV1", null);

    // 28/39/07/0049 holds one point; purposes-promotion only applies where there is a single
    // point to aggregate purposes over, so that test cannot borrow ThreePoints.
    private static readonly PointOfAbstraction[] OnePoint = [new() { Id = "2.1" }];

    private static readonly PointOfAbstraction[] ThreePoints =
        [new() { Id = "2.1" }, new() { Id = "2.2" }, new() { Id = "2.3" }];

    private static readonly PurposeOfAbstraction[] OnePurpose = [new() { Id = "4.1" }];

    private static readonly PurposeOfAbstraction[] ThreePurposes =
        [new() { Id = "4.1" }, new() { Id = "4.2" }, new() { Id = "4.3" }];

    [Fact]
    public void WhenEveryGroupNamesOnePoint_ThenNothingIsPromoted()
    {
        var (individuals, aggregates) = Promote(
            [
                Group("6.1", points: [P("2.1")]),
                Group("6.2", points: [P("2.2")])
            ],
            ThreePoints,
            ThreePurposes);

        Assert.Empty(aggregates);
        Assert.Equal(2, individuals.Length);
    }

    /// 8/37/24/*S/0043: 6.1-6.4 each name one point and are individual limits; only 6.5 and 6.6
    /// are aggregates. The rule reported all five.
    [Fact]
    public void WhenAGroupNamesOnePointBesideAGroupNamingTwo_ThenTheSinglePointGroupStaysIndividual()
    {
        var (individuals, aggregates) = Promote(
            [
                Group("6.1", points: [P("2.1")]),
                Group("6.2", points: [P("2.2"), P("2.3")])
            ],
            ThreePoints,
            ThreePurposes);

        Assert.Contains(individuals, i => i.DocumentIdentifier == "6.1");
        Assert.DoesNotContain(aggregates, a => a.DocumentIdentifier == "6.1");
    }

    [Fact]
    public void WhenAGroupNamesTwoPointsBesideSinglePointGroups_ThenItIsPromoted()
    {
        var (_, aggregates) = Promote(
            [
                Group("6.1", points: [P("2.1")]),
                Group("6.2", points: [P("2.2"), P("2.3")])
            ],
            ThreePoints,
            ThreePurposes);

        Assert.Contains(aggregates, a => a.DocumentIdentifier == "6.2");
    }

    /// 03/28/75/0071: 6.1 says "for the purpose of industry" and 6.2 "industrial cooling".
    /// Both are individual limits; the rule reported 6.1 as an aggregate.
    [Fact]
    public void WhenEachGroupNamesItsOwnPurpose_ThenNeitherIsPromoted()
    {
        var (individuals, aggregates) = Promote(
            [
                Group("6.1", purposes: [U("4.1")]),
                Group("6.2", purposes: [U("4.2")])
            ],
            ThreePoints,
            ThreePurposes);

        Assert.Empty(aggregates);
        Assert.Equal(2, individuals.Length);
    }

    /// MD/054/0021/035 6.2 covers purposes 4.2, 4.3 and 4.4 together beside a single-purpose
    /// limit - genuinely an aggregate, with no "aggregate" wording in the document.
    [Fact]
    public void WhenAGroupNamesSeveralPurposesBesideSinglePurposeGroups_ThenItIsPromoted()
    {
        var (_, aggregates) = Promote(
            [
                Group("6.1", purposes: [U("4.1")]),
                Group("6.2", purposes: [U("4.2"), U("4.3")])
            ],
            ThreePoints,
            ThreePurposes);

        Assert.Contains(aggregates, a => a.DocumentIdentifier == "6.2");
    }

    /// 28/39/07/0049 6.1 states an hourly and daily cap and names no purpose, while 6.2-6.4 each
    /// name one. Naming nothing covers the whole licence, so it is the aggregate - the opposite
    /// of what the raw count suggests, since its purposes are all inherited.
    [Fact]
    public void WhenAGroupNamesNoPurposeBesideSinglePurposeGroups_ThenItIsPromoted()
    {
        var (individuals, aggregates) = Promote(
            [
                Group("6.1", purposes: [U("4.1", true), U("4.2", true), U("4.3", true)]),
                Group("6.2", purposes: [U("4.1")]),
                Group("6.3", purposes: [U("4.2")])
            ],
            OnePoint,
            ThreePurposes);

        Assert.Contains(aggregates, a => a.DocumentIdentifier == "6.1");
        Assert.Contains(individuals, i => i.DocumentIdentifier == "6.2");
        Assert.Contains(individuals, i => i.DocumentIdentifier == "6.3");
    }

    [Fact]
    public void WhenAggregatesArePassedIn_ThenTheyAreReturnedUnchanged()
    {
        var existing = new Aggregate { DocumentIdentifier = "6.9" };

        var (_, aggregates) = Promote(
            [
                Group("6.1", points: [P("2.1")]),
                Group("6.2", points: [P("2.2")])
            ],
            ThreePoints,
            ThreePurposes,
            [existing]);

        Assert.Contains(aggregates, a => a.DocumentIdentifier == "6.9");
    }

    [Fact]
    public void WhenAGroupSpansTheWholeLicenceImplicitly_AndThereAreSeveralPurposes_ThenItIsNotPromoted()
    {
        var (individuals, aggregates) = Promote(
            [
                Group("6.1",
                    points: [P("2.1", true), P("2.2", true), P("2.3", true)],
                    purposes: [U("4.1", true), U("4.2", true), U("4.3", true)]),
                Group("6.2", points: [P("2.1")]),
                Group("6.3", points: [P("2.2")])
            ],
            ThreePoints,
            ThreePurposes);

        Assert.Empty(aggregates);
        Assert.Equal(3, individuals.Length);
    }

    [Fact]
    public void WhenThatSameGroupSitsOnALicenceWithOnePurpose_ThenItIsPromoted()
    {
        var (_, aggregates) = Promote(
            [
                Group("6.1",
                    points: [P("2.1", true), P("2.2", true), P("2.3", true)],
                    purposes: [U("4.1", true)]),
                Group("6.2", points: [P("2.1")]),
                Group("6.3", points: [P("2.2")])
            ],
            ThreePoints,
            OnePurpose);

        Assert.Single(aggregates);
    }

    // Known gap: the business's own label on 2/27/22/395A counts one point across two purposes
    // as an aggregate, which is the opposite of this. Naming a purpose and covering every point
    // does promote, so the two axes differ and only one of them matches that label.
    [Fact]
    public void WhenAGroupCoversEveryPurposeAtOneNamedPoint_AndTheLicenceHasSeveralPoints_ThenItStaysIndividual()
    {
        var (individuals, aggregates) = Promote(
            [
                Group("6.1",
                    points: [P("2.1")],
                    purposes: [U("4.1", true), U("4.2", true), U("4.3", true)]),
                Group("6.2", points: [P("2.2")], purposes: [U("4.1")]),
                Group("6.3", points: [P("2.3")], purposes: [U("4.2")])
            ],
            ThreePoints,
            ThreePurposes);

        Assert.Empty(aggregates);
        Assert.Equal(3, individuals.Length);
    }

    [Fact]
    public void WhenAGroupCoversEveryPointForOnePurpose_AndTheLicenceHasSeveralPurposes_ThenItIsPromoted()
    {
        var (_, aggregates) = Promote(
            [
                Group("6.1",
                    points: [P("2.1", true), P("2.2", true), P("2.3", true)],
                    purposes: [U("4.1")]),
                Group("6.2", points: [P("2.1")], purposes: [U("4.2")]),
                Group("6.3", points: [P("2.2")], purposes: [U("4.3")])
            ],
            ThreePoints,
            ThreePurposes);

        Assert.Single(aggregates);
    }

    [Fact]
    public void WhenAGroupSitsOutsideTheConditionHoldingTheLimits_ThenItIsNotPromoted()
    {
        var (individuals, aggregates) = Promote(
            [
                Group("6.1",
                    points: [P("2.1", true), P("2.2", true), P("2.3", true)],
                    purposes: [U("4.1", true)]),
                Group("6.2", points: [P("2.1")]),
                Group("9.3",
                    points: [P("2.1", true), P("2.2", true), P("2.3", true)],
                    purposes: [U("4.1", true)])
            ],
            ThreePoints,
            OnePurpose);

        Assert.Equal(["6.1"], aggregates.Select(a => a.DocumentIdentifier).ToArray());
        Assert.Contains(individuals, i => i.DocumentIdentifier == "9.3");
    }

    [Fact]
    public void WhenTheLimitsSitInConditionSeven_ThenTheGuardStillPromotesWithinIt()
    {
        var (_, aggregates) = Promote(
            [
                Group("7.1",
                    points: [P("2.1", true), P("2.2", true), P("2.3", true)],
                    purposes: [U("4.1", true)]),
                Group("7.2", points: [P("2.1")])
            ],
            ThreePoints,
            OnePurpose);

        Assert.Equal(["7.1"], aggregates.Select(a => a.DocumentIdentifier).ToArray());
    }


    private static AbstractionLimitGroup GroupWithoutLimits(string? documentIdentifier) =>
        new() { DocumentIdentifier = documentIdentifier, Limits = [] };

    private static readonly PurposeOfAbstraction[] TwoPurposes =
        [new() { Id = "4.1" }, new() { Id = "4.2" }];

    [Fact]
    public void TheLimitsConditionIsDecidedByGroupsThatStateAQuantity()
    {
        AbstractionLimitGroup[] individuals =
        [
            Group("6.1", purposes: [U("4.1")]),
            Group("6.2", purposes: []),
            GroupWithoutLimits("9.5"),
            GroupWithoutLimits("9.6"),
            GroupWithoutLimits("9.7"),
            GroupWithoutLimits("9.8")
        ];

        var (_, aggregates) = Promote(individuals, OnePoint, TwoPurposes);

        Assert.Equal(["6.2"], aggregates.Select(a => a.DocumentIdentifier));
    }

    [Fact]
    public void AnAggregateWithNoClauseNumberIsNotALimitOfANumberedDocument()
    {
        AbstractionLimitGroup[] individuals =
            [Group("6.1", purposes: [U("4.1")]), Group("6.2", purposes: [])];
        Aggregate[] existing = [new() { DocumentIdentifier = null }];

        var (_, aggregates) = Promote(individuals, OnePoint, TwoPurposes, existing);

        Assert.Equal(["6.2"], aggregates.Select(a => a.DocumentIdentifier));
    }

    [Fact]
    public void AnUnnumberedPromotionCandidateIsStillConsidered()
    {
        AbstractionLimitGroup[] individuals =
            [Group("6.1", purposes: [U("4.1")]), Group(null!, purposes: [])];

        var (_, aggregates) = Promote(individuals, OnePoint, TwoPurposes);

        Assert.Null(Assert.Single(aggregates).DocumentIdentifier);
    }

    private static ContainedInInformation SeenIn(InformationSource source) =>
        new() { Source = source };

    // A candidate has to state an empty purpose list, not a null one: promotion builds its
    // comparison counts from the groups that state a count, so a null list is left out of them
    // and the candidate is never eligible.
    private static AbstractionLimitGroup GroupSeenIn(
        string? documentIdentifier,
        ContainedInInformation[]? groupSources,
        ContainedInInformation[]? limitSources,
        Point[]? points = null,
        Purpose[]? purposes = null) =>
        new()
        {
            DocumentIdentifier = documentIdentifier,
            Points = points,
            Purposes = purposes,
            ContainedIn = groupSources,
            Limits = [new AbstractionLimit
            {
                Value = 100, Units = "cubic metres", ContainedIn = limitSources
            }]
        };

    // AddNaldLimits puts provenance on the limit rather than the group, so the production shape
    // of an unmatched NALD limit is this one.
    [Fact]
    public void WhenALimitStatesOnlyNaldProvenance_ThenItIsNotPromoted()
    {
        var (individuals, aggregates) = Promote(
            [
                Group("6.1", purposes: [U("4.1")]),
                GroupSeenIn(null, null, [SeenIn(InformationSource.Nald)], purposes: [])
            ],
            OnePoint,
            TwoPurposes);

        Assert.Empty(aggregates);
        Assert.Equal(2, individuals.Length);
    }

    [Fact]
    public void WhenAGroupStatesOnlyNaldProvenance_ThenItIsNotPromoted()
    {
        var (_, aggregates) = Promote(
            [
                Group("6.1", purposes: [U("4.1")]),
                GroupSeenIn(null, [SeenIn(InformationSource.Nald)], null, purposes: [])
            ],
            OnePoint,
            TwoPurposes);

        Assert.Empty(aggregates);
    }

    [Fact]
    public void WhenAGroupStatesBothDocumentAndNald_ThenItIsStillPromoted()
    {
        var (_, aggregates) = Promote(
            [
                Group("6.1", purposes: [U("4.1")]),
                GroupSeenIn("6.2", [SeenIn(InformationSource.Document), SeenIn(InformationSource.Nald)], null, purposes: [])
            ],
            OnePoint,
            TwoPurposes);

        Assert.Equal(["6.2"], aggregates.Select(a => a.DocumentIdentifier));
    }

    [Fact]
    public void WhenAGroupStatesNoProvenanceAtAll_ThenItIsStillPromoted()
    {
        var (_, aggregates) = Promote(
            [Group("6.1", purposes: [U("4.1")]), Group("6.2", purposes: [])],
            OnePoint,
            TwoPurposes);

        Assert.Equal(["6.2"], aggregates.Select(a => a.DocumentIdentifier));
    }

    // The lone-group route promotes without comparing against a sibling, so it needs the same
    // guard as the loop.
    [Fact]
    public void WhenTheOnlyGroupStatesOnlyNaldProvenance_ThenItIsNotPromoted()
    {
        var (individuals, aggregates) = Promote(
            [GroupSeenIn(null, null, [SeenIn(InformationSource.Nald)])],
            ThreePoints,
            TwoPurposes);

        Assert.Empty(aggregates);
        Assert.Single(individuals);
    }

    private static Aggregate AggregateOf(
        PrimaryType primaryType,
        params LimitPeriodType[] periods) =>
        new()
        {
            DocumentIdentifier = "6.1",
            PrimaryType = primaryType,
            Limits = periods
                .Select(period => new AbstractionLimit
                {
                    Value = 100,
                    Units = "cubic metres",
                    PeriodType = period
                })
                .ToList()
        };

    /// 2/27/21/355/R01 and 2/27/21/260, whose only limit the document itself calls an aggregate.
    [Fact]
    public void WhenAnInLicenceAggregateIsTheOnlyLimit_ThenItBecomesIndividual()
    {
        var (individuals, aggregates) = Promote(
            [],
            ThreePoints,
            ThreePurposes,
            [AggregateOf(PrimaryType.InLicence, LimitPeriodType.PerDay, LimitPeriodType.PerYear)]);

        Assert.Empty(aggregates);
        Assert.Single(individuals);
    }

    /// Two PerDay limits stand for a merged group: 13/43/021/G/162 carries five.
    [Fact]
    public void WhenTheOnlyAggregateRepeatsAPeriod_ThenItStaysAnAggregate()
    {
        var (individuals, aggregates) = Promote(
            [],
            ThreePoints,
            ThreePurposes,
            [AggregateOf(PrimaryType.InLicence, LimitPeriodType.PerDay, LimitPeriodType.PerDay)]);

        Assert.Single(aggregates);
        Assert.Empty(individuals);
    }

    [Fact]
    public void WhenTheOnlyAggregateIsLicenceToLicence_ThenItStaysAnAggregate()
    {
        var (individuals, aggregates) = Promote(
            [],
            ThreePoints,
            ThreePurposes,
            [AggregateOf(PrimaryType.LicenceToLicence, LimitPeriodType.PerDay)]);

        Assert.Single(aggregates);
        Assert.Empty(individuals);
    }
}
