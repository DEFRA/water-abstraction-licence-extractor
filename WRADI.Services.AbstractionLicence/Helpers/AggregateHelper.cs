using WALE.ProcessFile.Core.Models;
using System.Text.RegularExpressions;
using WALE.ProcessFile.Core.Enums;
using WRADI.Core.AbstractionLicence.Enums;
using WRADI.Core.AbstractionLicence.Models;

namespace WRADI.DocumentType.AbstractionLicence.Helpers;

public static class AggregateHelper
{
    public static Aggregate[]? GetAggregates(
        IReadOnlyList<Licence> licences,
        bool excludeAnyLinksNotInSet)
    {
        var aggregates = new List<Aggregate>();

        foreach (var licence in licences)
        {
            if (licence.AbstractionLimits.Aggregates == null)
            {
                continue;
            }

            var relevantAggregates = licence.AbstractionLimits.Aggregates;
            
            if (excludeAnyLinksNotInSet)
            {
                relevantAggregates = relevantAggregates
                    .Where(agg => agg.LinkedLicences == null
                        || agg.LinkedLicences.Length == 0
                        || agg.LinkedLicences.All(
                            lln => licences.Any(l => l.LicenceNumber?.Value == lln)))
                    .ToArray();
            }

            aggregates.AddRange(relevantAggregates);
        }

        aggregates = aggregates
            .Select(agg => agg.Clone())
            .ToList();
        
        foreach (var aggregate in aggregates)
        {
            aggregate.LicenceSetId = null;
        }

        return aggregates.Count == 0 ? null : aggregates.ToArray();
    }

    public static bool AreAggregatesFundamentallyEqual(
        Aggregate sourceAggregate,
        Aggregate otherAggregate) 
    {
        if (sourceAggregate.PrimaryType == PrimaryType.InLicence
            || otherAggregate.PrimaryType == PrimaryType.InLicence)
        {
            return false;
        }
        
        if (sourceAggregate.LinkedLicences?.Length != otherAggregate.LinkedLicences?.Length)
        {
            return false;
        }
        
        if (sourceAggregate.Limits.Count != otherAggregate.Limits.Count)
        {
            return false;
        }

        if (sourceAggregate.LinkedLicences != null && otherAggregate.LinkedLicences != null)
        {
            // Source contains a linked licence not in other
            foreach (var sourceLinkedLicence in sourceAggregate.LinkedLicences!)
            {
                if (sourceLinkedLicence != otherAggregate.SourceLicenceNumber
                    && !otherAggregate.LinkedLicences.Contains(sourceLinkedLicence))
                {
                    return false;
                }
            }

            // Other contains a linked licence not in source
            foreach (var otherLinkedLicence in otherAggregate.LinkedLicences!)
            {
                if (otherLinkedLicence != sourceAggregate.SourceLicenceNumber
                    && !sourceAggregate.LinkedLicences.Contains(otherLinkedLicence))
                {
                    return false;
                }
            }
        }

        foreach (var sourceLimit in sourceAggregate.Limits)
        {
            if (otherAggregate.Limits.All(otherLimit => !otherLimit.Value.FloatingEqualTo(sourceLimit.Value)))
            {
                return false;
            }
        }
        
        foreach (var otherLimit in otherAggregate.Limits)
        {
            if (sourceAggregate.Limits.All(sourceLimit => !sourceLimit.Value.FloatingEqualTo(otherLimit.Value)))
            {
                return false;
            }
        }
        
        return true;
    }

    public static void DeDuplicateAggregates(IEnumerable<Licence> licences)
    {
        var okayLicences = licences
            .Where(l => l.Status == ScrapeStatus.Ok)
            .ToList();

        foreach (var licence in okayLicences)
        {
            if (licence.AbstractionLimits.Aggregates == null)
            {
                continue;
            }
            
            var groupedAggregates = licence.AbstractionLimits.Aggregates
                .GroupBy(a => a.Id)
                .ToArray();

            if (!groupedAggregates.Any(agg => agg.Count() > 1))
            {
                continue;
            }

            var newAggregates = new List<Aggregate>();

            foreach (var aggregateGroup in groupedAggregates)
            {
                if (aggregateGroup.Count() == 1)
                {
                    newAggregates.Add(aggregateGroup.First());
                    continue;
                }

                var containedInList = new List<ContainedInInformation>();

                foreach (var aggregate in aggregateGroup)
                {
                    if (aggregate.ContainedIn == null)
                    {
                        continue;
                    }
                    
                    containedInList.AddRange(aggregate.ContainedIn);
                }

                var returnAggregate = aggregateGroup.First();
                returnAggregate.ContainedIn = containedInList
                    .GroupBy(ci => new { ci.Source, ci.SectionName, ci.LineNumber, ci.DocumentIdentifier })
                    .Select(grp => grp.First())
                    .ToArray();
                
                newAggregates.Add(returnAggregate);
            }
            
            licence.AbstractionLimits.Aggregates = newAggregates.ToArray();
        }
    }

    public static List<Aggregate> GetSupersets(
        Aggregate aggregate,
        List<Aggregate> otherAggregates)
    {
        var returnList = new List<Aggregate>();
        
        var aggregateLinkedLicenceIds = (aggregate.LinkedLicences ?? []).ToList();
        aggregateLinkedLicenceIds.AddRange(aggregate.SourceLicenceNumber!);

        aggregateLinkedLicenceIds = aggregateLinkedLicenceIds
            .Distinct()
            .ToList();
        
        // Does not vary per candidate, and GetCombinedLimitValue walks every limit. Recomputing it
        // inside the loop made one licence carrying ~20 aggregates take 360s of a 366s run.
        var combinedValueOfOthers = otherAggregates.Sum(a => a.GetCombinedLimitValue());

        foreach (var otherAggregate in otherAggregates)
        {
            // Its own source licence, not every candidate's. Pooling them let a sibling in the same
            // call supply the licence this candidate was missing, and rebuilding the pooled list per
            // candidate was the other half of the 360s.
            var otherAggregateSetLicenceIds = (otherAggregate.LinkedLicences ?? [])
                .Append(otherAggregate.SourceLicenceNumber!)
                .Distinct()
                .ToList();

            if (otherAggregateSetLicenceIds.Count == 0)
            {
                continue;
            }
            
            var notFound = false;

            foreach (var licenceId in aggregateLinkedLicenceIds)
            {
                if (otherAggregateSetLicenceIds.Contains(licenceId))
                {
                    continue;
                }
                
                notFound = true;
                break;
            }
            
            var hasMoreLicences = otherAggregateSetLicenceIds.Count > aggregateLinkedLicenceIds.Count;
            
            var sameCombinedValue = FloatingEqualTo(combinedValueOfOthers, aggregate.GetCombinedLimitValue());
            
            if (!notFound
                && hasMoreLicences
                && sameCombinedValue)
            {
                returnList.Add(otherAggregate);
            }
        }

        return returnList;
    }

    public static List<LicenceSet> GetSupersets(LicenceSet licenceSet, List<LicenceSet> otherLicenceSets)
    {
        var returnList = new List<LicenceSet>();
        
        foreach (var otherLicenceSet in otherLicenceSets)
        {
            var otherLicenceSetLicenceIds = otherLicenceSet.Licences
                .Select(l => l.LicenceNumber?.Value)
                .ToList();
            
            var notFound = false;
            
            foreach (var licence in licenceSet.Licences)
            {
                if (otherLicenceSetLicenceIds.Contains(licence.LicenceNumber?.Value))
                {
                    continue;
                }
                
                notFound = true;
                break;
            }

            var hasMoreLicences = otherLicenceSet.Licences.Length > licenceSet.Licences.Length;
            var sameAggregateCount = otherLicenceSet.AggregateSets?.Length
                == licenceSet.AggregateSets?.Length;
            
            var otherLicenceSetCombinedValue =
                otherLicenceSet.AggregateSets?.Sum(agg => agg.GetCombinedLimitValue());
            
            var licenceSetCombinedValue =
                licenceSet.AggregateSets?.Sum(agg => agg.GetCombinedLimitValue());

            var sameCombinedValue = FloatingEqualTo(otherLicenceSetCombinedValue, licenceSetCombinedValue);
            var sameType = licenceSet.LicenceSetType == otherLicenceSet.LicenceSetType;
            
            if (!notFound
                && hasMoreLicences
                && sameAggregateCount
                && sameCombinedValue
                && sameType)
            {
                returnList.Add(otherLicenceSet);
            }
        }

        return returnList;
    }

    public static void UpdateLicenceAggregatesFromLicenceSets(List<LicenceSet> licenceSets)
    {
        foreach (var licenceSet in licenceSets)
        {
            if (licenceSet.AggregateSets == null)
            {
                continue;
            }

            foreach (var aggregate in licenceSet.AggregateSets!)
            {
                if (aggregate.LinkedLicences == null)
                {
                    continue;
                }

                var aggregateLicences = aggregate.LinkedLicences!.ToList();
                aggregateLicences.Add(aggregate.SourceLicenceNumber!);

                foreach (var linkedLicence in aggregateLicences)
                {
                    var licenceSetLicence = licenceSet.Licences
                        .FirstOrDefault(l => l.LicenceNumber?.Value == linkedLicence);

                    if (licenceSetLicence?.AbstractionLimits.Aggregates == null)
                    {
                        continue;
                    }

                    var newAggregates = new List<Aggregate>();

                    var licenceAlreadyHasAggregate = licenceSetLicence.AbstractionLimits.Aggregates!
                        .Any(agg => AreAggregatesFundamentallyEqual(agg, aggregate));

                    foreach (var licenceAggregate in licenceSetLicence.AbstractionLimits.Aggregates!)
                    {
                        var matchingVariations = aggregate.Variations?
                            .Where(v => v.Id == licenceAggregate.Id)
                            .ToList() ?? [];

                        if (matchingVariations.Count == 0)
                        {
                            newAggregates.Add(licenceAggregate);
                        }

                        var missingLinkedLicences = aggregate.LinkedLicences
                            .Where(ll => licenceSetLicence.LinkedLicences.All(ll2 => ll2.LicenceNumber != ll)
                                         && ll != licenceSetLicence.LicenceNumber?.Value)
                            .ToList();

                        if (missingLinkedLicences.Count == 0)
                        {
                            if (!newAggregates.Contains(licenceAggregate))
                            {
                                newAggregates.Add(licenceAggregate);
                            }

                            if (!licenceAlreadyHasAggregate)
                            {
                                newAggregates.Add(aggregate);
                            }

                            continue;
                        }

                        newAggregates.Add(aggregate);

                        var newLinkedLicences = new List<LinkedLicence>();
                        newLinkedLicences.AddRange(licenceSetLicence.LinkedLicences);
                        newLinkedLicences.AddRange(missingLinkedLicences
                            .Select(missingLinkedLicenceNumber =>
                            {
                                var missingLinkedLicenceStep1 = licenceSet.Licences
                                    .FirstOrDefault(l => l.LinkedLicences.Any(ll =>
                                        ll.LicenceNumber == missingLinkedLicenceNumber));

                                var missingLinkedLicence = missingLinkedLicenceStep1?
                                    .LinkedLicences
                                    .FirstOrDefault(ll => ll.LicenceNumber == missingLinkedLicenceNumber);

                                if (missingLinkedLicence == null)
                                {
                                    // TODO look in to how this can happen / log
                                    return null;
                                }

                                // 1/25/03/031/R02 is a rare (only?) case of this

                                var containedIn = missingLinkedLicence.ContainedIn!
                                    .Select(ci =>
                                    {
                                        var cloned = ci.Clone();
                                        cloned.Direction = InformationDirection.ReferencedAlongside;
                                        cloned.SourceLicence = missingLinkedLicenceStep1!.LicenceNumber?.Value;

                                        return cloned;
                                    })
                                    .ToArray();

                                return new LinkedLicence
                                {
                                    LicenceNumber = missingLinkedLicenceNumber,
                                    RegionId = licenceSetLicence.RegionId,
                                    IsBecauseOfAggregate = true,
                                    ContainedIn = containedIn
                                };
                            })
                            .Where(x => x != null)
                            .Select(x => x!));

                        licenceSetLicence.LinkedLicences = newLinkedLicences.ToArray();
                    }

                    var newNewAggregates = new List<Aggregate>();

                    foreach (var newAggregate in newAggregates)
                    {
                        var otherAggregates = newAggregates
                            .Where(agg => agg != newAggregate)
                            .ToList();

                        var supersets = GetSupersets(newAggregate, otherAggregates);

                        if (supersets.Count == 0)
                        {
                            newNewAggregates.Add(newAggregate);
                        }
                        else
                        {
                            foreach (var superset in supersets)
                            {
                                var contained = superset.Variations?.Any(v => v.Id == newAggregate.Id) == true;

                                if (contained)
                                {
                                    continue;
                                }

                                var variations = new List<AggregateVariation>();

                                if (superset.Variations != null)
                                {
                                    variations.AddRange(superset.Variations);
                                }

                                variations.Add(AggregateVariation.FromAggregate(
                                    newAggregate,
                                    AggregateVariation.DifferentOrder));

                                superset.Variations = variations.ToArray();
                            }
                        }
                    }

                    newAggregates = newNewAggregates;

                    licenceSetLicence.AbstractionLimits.Aggregates = newAggregates.Count > 0
                        ? newAggregates.ToArray()
                        : null;
                }
            }
        }
    }

    private static bool FloatingEqualTo(this double? value1, double? value2)
    {
        return Math.Abs((value1 ?? 0) - (value2 ?? 0)) < 0.0000001; 
    }

    public static (AbstractionLimitGroup[] individuals, Aggregate[] aggregates)
        PromoteAnyIndividualLimitsThatShouldBeAggregates(
            AbstractionLimitGroup[] individuals,
            Aggregate[] aggregates,
            PointOfAbstraction[] points,
            PurposeOfAbstraction[] purposes,
            string? licenceNumber,
            string? licenceVersionId,
            NaldAbstractionData? naldDataLine)
    {
        // TODO should eventually do this for periods

        var multiplePointsInDocument = points.Length > 1;
        var multiplePurposesInDocument = purposes.Length > 1;

        if (!multiplePointsInDocument && !multiplePurposesInDocument)
        {
            return (individuals, aggregates);
        }

        var countsOfPoints = aggregates
            .Select(a => a.Points?.Length)
            .Where(c => c != null)
            .ToList();

        countsOfPoints.AddRange(individuals
            .Select(a => a.Points?.Length)
            .Where(c => c != null)
            .ToList());

        countsOfPoints = countsOfPoints.Distinct().ToList();

        var countsOfPurposes = aggregates
            .Select(a => a.Purposes?.Length)
            .Where(c => c != null)
            .ToList();

        countsOfPurposes.AddRange(individuals
            .Select(a => a.Purposes?.Length)
            .Where(c => c != null)
            .ToList());

        countsOfPurposes = countsOfPurposes.Distinct().ToList();

        var mixedPointsCounts = countsOfPoints.Count > 1;
        var mixedPurposesCounts = countsOfPurposes.Count > 1;

        if (!mixedPointsCounts && !mixedPurposesCounts)
        {
            return (individuals, aggregates);
        }

        // A group covers what it names; naming nothing means it covers the whole licence, which
        // is the broadest case rather than the narrowest. Counting raw array length made a clause
        // naming one point look as wide as the licence, and counting only explicit entries made
        // the unqualified licence-wide cap look like the narrowest group of all - both promoted
        // the wrong clauses.
        var lowestPoints = aggregates
            .Select(a => EffectiveCount(a.Points?.Count(x => x.IsImplicit != true), points.Length))
            .Concat(individuals.Select(a =>
                EffectiveCount(a.Points?.Count(x => x.IsImplicit != true), points.Length)))
            .DefaultIfEmpty(int.MaxValue)
            .Min();

        var lowestPurposes = aggregates
            .Select(a => EffectiveCount(a.Purposes?.Count(x => x.IsImplicit != true), purposes.Length))
            .Concat(individuals.Select(a =>
                EffectiveCount(a.Purposes?.Count(x => x.IsImplicit != true), purposes.Length)))
            .DefaultIfEmpty(int.MaxValue)
            .Min();

        var newIndividuals = new List<AbstractionLimitGroup>();
        var newAggregates = new List<Aggregate>();

        // An aggregate sits in the condition that holds the limits, 6 or 7 depending on the
        // template. A limit from another condition restricts something else, not the licence.
        var limitsCondition = individuals
            .Select(group => LeadingClauseNumber(group.DocumentIdentifier))
            .Concat(aggregates.Select(group => LeadingClauseNumber(group.DocumentIdentifier)))
            .Where(condition => condition != null)
            .GroupBy(condition => condition)
            .OrderByDescending(group => group.Count())
            .Select(group => group.Key)
            .FirstOrDefault();

        foreach (var individual in individuals)
        {
            if (limitsCondition != null
                && LeadingClauseNumber(individual.DocumentIdentifier) is { } condition
                && condition != limitsCondition)
            {
                newIndividuals.Add(individual);
                continue;
            }

            if (mixedPointsCounts)
            {
                var individualExplicitPointsCount = individual.Points?.Count(p => p.IsImplicit != true);

                var multipleExplicitIndividualPointsSet = individualExplicitPointsCount >= 2;
                var morePointsSetThenAnotherAggregate =
                    EffectiveCount(individualExplicitPointsCount, points.Length) > lowestPoints;

                // Aggregating points means something when there is one purpose to aggregate them
                // over, or when the group names its own purpose (2/27/22/395A's per-purpose caps).
                var onePurposeOnLicence = purposes.Length == 1;
                var groupStatesItsOwnPurpose =
                    individual.Purposes?.Any(x => x.IsImplicit != true) == true;

                if (multipleExplicitIndividualPointsSet
                    || (morePointsSetThenAnotherAggregate
                        && (onePurposeOnLicence || groupStatesItsOwnPurpose)))
                {

                    var pointsLoop = individual.Points;
                    var isAllPoints = individual.Points?.Length == points.Length;

                    if (isAllPoints)
                    {
                        var areExplicit = individualExplicitPointsCount == points.Length;

                        pointsLoop = points
                            .Select(p => new Point
                            {
                                Id = p.Id,
                                Description = p.Description,
                                IsImplicit = !areExplicit
                            })
                            .ToArray();
                    }

                    newAggregates.Add(new Aggregate
                    {
                        Points = pointsLoop,
                        Purposes = individual.Purposes,
                        TimePeriod = individual.TimePeriod,
                        TimeCutoff = individual.TimeCutoff,
                        DocumentIdentifier = individual.DocumentIdentifier,
                        Limits = individual.Limits,
                        SourceLicenceNumber = licenceNumber,
                        SourceLicenceVersionId = licenceVersionId,
                        PrimaryType = PrimaryType.InLicence,
                        NaldType = GetNaldType(naldDataLine),
                        ContainsLegalText = individual.ContainsLegalText
                    });

                    continue;
                }
            }

            if (mixedPurposesCounts)
            {
                var individualExplicitPurposesCount = individual.Purposes?.Count(p => p.IsImplicit != true);

                var multipleExplicitIndividualPurposesSet = individualExplicitPurposesCount >= 2;
                var morePurposesSetThenAnotherAggregate =
                    EffectiveCount(individualExplicitPurposesCount, purposes.Length) > lowestPurposes;

                // Aggregating purposes only means something when there is one point to aggregate
                // them over. With several points, a group covering every purpose at one point is a
                // point-individual - which is all eight of 6.4 to 6.11 on NE/027/0024/021/R02.
                var onePointOnLicence = points.Length == 1;

                if (multipleExplicitIndividualPurposesSet
                    || (morePurposesSetThenAnotherAggregate && onePointOnLicence))
                {

                    var purposesLoop = individual.Purposes;
                    var isAllPurposes = individual.Purposes?.Length == purposes.Length;

                    if (isAllPurposes)
                    {
                        var areExplicit = individualExplicitPurposesCount == purposes.Length;

                        purposesLoop = purposes
                            .Select(p => new Purpose
                            {
                                Id = p.Id,
                                Description = p.Description,
                                IsImplicit = !areExplicit
                            })
                            .ToArray();
                    }

                    newAggregates.Add(new Aggregate
                    {
                        Points = individual.Points,
                        Purposes = purposesLoop,
                        TimePeriod = individual.TimePeriod,
                        TimeCutoff = individual.TimeCutoff,
                        DocumentIdentifier = individual.DocumentIdentifier,
                        Limits = individual.Limits,
                        SourceLicenceNumber = licenceNumber,
                        SourceLicenceVersionId = licenceVersionId,
                        PrimaryType = PrimaryType.InLicence,
                        NaldType = GetNaldType(naldDataLine),
                        ContainsLegalText = individual.ContainsLegalText
                    });

                    continue;
                }
            }

            newIndividuals.Add(individual);
        }

        newAggregates.AddRange(aggregates);
        return (newIndividuals.ToArray(), newAggregates.ToArray());
    }

    public static string? GetNaldType(NaldAbstractionData? naldDataLine)
    {
        var naldAggregateCondition = naldDataLine?.AggregateConditions;

        return naldAggregateCondition?.Count > 0 && !string.IsNullOrEmpty(naldAggregateCondition[0].Condition)
            ? naldAggregateCondition[0].Condition
            : null;
    }

    /// Where a limit group spans more than its own clause, the position at which the next sibling
    /// clause begins. The group is split only at "and licence" and "so that no more", so a clause
    /// sitting before an aggregate clause otherwise inherits its text, its purposes and its points
    /// - which is what makes those clauses read as aggregates. Measured: 6.1.1 ran to 586
    /// characters and took in both 6.1.2's purpose and 6.1.3's aggregate sentence.
    public static (int Page, int Line)? NextClauseStart(
        IReadOnlyList<DocumentLine>? lines,
        string? documentIdentifier)
    {
        if (lines == null || string.IsNullOrEmpty(documentIdentifier))
        {
            return null;
        }

        var seenOwnClause = false;

        foreach (var line in lines)
        {
            var match = Regex.Match(line.Text.TrimStart(), @"^[0-9]+\.[0-9]+(\.[0-9]+)*");

            if (!match.Success)
            {
                continue;
            }

            if (!seenOwnClause)
            {
                seenOwnClause = match.Value == documentIdentifier;
                continue;
            }

            // Only a sibling clause ends this one. A bare cross-reference to another section,
            // "2.1" on its own line, otherwise truncates the clause before its own limits.
            if (match.Value != documentIdentifier
                && match.Value.Split('.')[0] == documentIdentifier.Split('.')[0])
            {
                return (line.PageNumber, line.LineNumber);
            }
        }

        return null;
    }

    public static bool IsBefore(int page, int line, (int Page, int Line) limit) =>
        page < limit.Page || (page == limit.Page && line < limit.Line);

    private static int EffectiveCount(int? explicitCount, int allCount) =>
        explicitCount is > 0 ? explicitCount.Value : allCount;

    private static string? LeadingClauseNumber(string? documentIdentifier)
    {
        var match = Regex.Match(documentIdentifier ?? string.Empty, @"^(\d+)\.");

        return match.Success ? match.Groups[1].Value : null;
    }
}
