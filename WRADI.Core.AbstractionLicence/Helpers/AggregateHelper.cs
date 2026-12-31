using System.Text.RegularExpressions;
using WALE.ProcessFile.Core.Enums;
using WALE.ProcessFile.Core.Models;
using WRADI.Core.AbstractionLicence.Enums;
using WRADI.Core.AbstractionLicence.Models;

namespace WRADI.Core.AbstractionLicence.Helpers;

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
        var (percentageLikeness, _) = CalculateAggregatesSimilarity(
            sourceAggregate,
            otherAggregate,
            true,
            ReasonPerspective.Aggregate);
        
        const int equalityCutoff = 100;
        
        return percentageLikeness == equalityCutoff;
    }
    
    public static bool AreAggregatesSimilarEnoughToGroup(
        Aggregate sourceAggregate,
        Aggregate otherAggregate,
        bool containsLegalText,
        ReasonPerspective reasonPerspective,
        out int? percentageLikeness,
        out AggregateDifference[] reasons)
    {
        (percentageLikeness, reasons) = CalculateAggregatesSimilarity(
            sourceAggregate,
            otherAggregate,
            containsLegalText,
            reasonPerspective);

        // From a view's perspective, additional means that the view has more, rather than the source aggregate
        var hasMoreLinkedLicences = reasonPerspective == ReasonPerspective.Aggregate
            && reasons.Any(reason => reason.Name == AggregateDifferenceName.AdditionalLinkedLicences);

        if (!containsLegalText && hasMoreLinkedLicences)
        {
            // Without the legal text we can't have more linked licences
            return false;
        }
        
        const int similarCutoff = 90;
        return percentageLikeness >= similarCutoff;
    }
    
    private static (int PercentageLikeness, AggregateDifference[] Reasons) CalculateAggregatesSimilarity(
        Aggregate sourceAggregate,
        Aggregate otherAggregate,
        bool containsLegalText,
        ReasonPerspective reasonPerspective)
    {
        var reasons = new List<AggregateDifference>();
        
        // Todo maybe should have sourceAggregate.PrimaryType != otherAggregate.PrimaryType also but it breaks some tests
        if (sourceAggregate.PrimaryType != PrimaryType.LicenceToLicence
            || otherAggregate.PrimaryType != PrimaryType.LicenceToLicence)
        {
            var sourceIsNotLicenceToLicence = sourceAggregate.PrimaryType != PrimaryType.LicenceToLicence;
            var otherIsNotLicenceToLicence = otherAggregate.PrimaryType != PrimaryType.LicenceToLicence;

            var detail = sourceIsNotLicenceToLicence switch
            {
                true when otherIsNotLicenceToLicence =>
                    AggregateDifferenceDetailLine.Create("Both aggregate {0} and view {1} are not LicenceToLicence type", sourceAggregate, otherAggregate),
                true => AggregateDifferenceDetailLine.Create("Aggregate {0} is not LicenceToLicence type", sourceAggregate),
                _ => AggregateDifferenceDetailLine.Create("Aggregate {0} is not LicenceToLicence type", otherAggregate)
            };

            reasons.Add(new AggregateDifference
            {
                Name = AggregateDifferenceName.DifferentAggregateType,
                Details = [detail]
            });
        }
        
        var isFromAggregatePerspective = reasonPerspective == ReasonPerspective.Aggregate;

        var onlyInOtherName = isFromAggregatePerspective
            ? AggregateDifferenceName.MissingLinkedLicences
            : AggregateDifferenceName.AdditionalLinkedLicences;

        var allSourceLicenceNumbers = AllLicenceNumbers(sourceAggregate);
        var allOtherLicenceNumbers = AllLicenceNumbers(otherAggregate);
        
        if (allSourceLicenceNumbers.Count != allOtherLicenceNumbers.Count)
        {
            var sourceHasMore = allSourceLicenceNumbers.Count > allOtherLicenceNumbers.Count;
            int diff;

            if (sourceHasMore)
            {
                var additional = allSourceLicenceNumbers
                    .Where(ll => allOtherLicenceNumbers.Any(oll => oll == ll) == false)
                    .ToList() ?? [];

                diff = additional.Count;
                
                var additionalStr = string.Join(", ", additional);
                var isMultiple = diff != 1;

                reasons.Add(AggregateDifference.Create(
                    isFromAggregatePerspective
                        ? AggregateDifferenceName.AdditionalLinkedLicences
                        : AggregateDifferenceName.MissingLinkedLicences,
                    isMultiple
                        ? $"There are {diff} more licences ({additionalStr}) in aggregate {{0}} than in view {{1}}"
                        : $"There is {diff} more licence ({additionalStr}) in aggregate {{0}} than in view {{1}}",
                    sourceAggregate,
                    otherAggregate));
            }
            else
            {
                var missing = allOtherLicenceNumbers
                    .Where(ll => allSourceLicenceNumbers.Any(sll => sll == ll) == false)
                    .ToList() ?? [];
                
                diff = missing.Count;
                
                var missingStr = string.Join(", ", missing);
                var isMultiple = Math.Abs(diff) != 1;

                reasons.Add(AggregateDifference.Create(
                    onlyInOtherName,
                    isMultiple
                        ? $"{{0}} is missing {Math.Abs(diff)} licences ({missingStr}) that are in {{1}}"
                        : $"{{0}} is missing {Math.Abs(diff)} licence ({missingStr}) that is in {{1}}",
                    sourceAggregate,
                    otherAggregate
                ));
            }
        }

        if (sourceAggregate.LinkedLicences != null && otherAggregate.LinkedLicences != null)
        {
            // Source contains a linked licence not in other
            foreach (var sourceLinkedLicence in sourceAggregate.LinkedLicences!)
            {
                if (sourceLinkedLicence == otherAggregate.SourceLicenceNumber
                    || otherAggregate.LinkedLicences.Contains(sourceLinkedLicence))
                {
                    continue;
                }
                
                var singleLinkedLicence = sourceAggregate.LinkedLicences.Length == 1;

                if (singleLinkedLicence)
                {
                    reasons.Add(AggregateDifference.Create(
                        AggregateDifferenceName.SingleLinkedLicenceIsDifferent,
                        $"The single linked licence ({sourceAggregate.LinkedLicences[0]}) in " +
                            $"{{0}} is different to {otherAggregate.LinkedLicences.FirstOrDefault() ?? "N/A"} in {{1}}", sourceAggregate, otherAggregate));
                }
                else
                {
                    reasons.Add(AggregateDifference.Create(isFromAggregatePerspective
                            ? AggregateDifferenceName.AdditionalLinkedLicences
                            : AggregateDifferenceName.MissingLinkedLicences,
                        $"The linked licence {sourceLinkedLicence} in aggregate {{0}} was not contained in view {{1}}", sourceAggregate, otherAggregate));
                }
            }

            // Other contains a linked licence not in source
            foreach (var otherLinkedLicence in otherAggregate.LinkedLicences!)
            {
                if (otherLinkedLicence == sourceAggregate.SourceLicenceNumber
                    || sourceAggregate.LinkedLicences.Contains(otherLinkedLicence))
                {
                    continue;
                }
                
                var singleLinkedLicence = otherAggregate.LinkedLicences.Length == 1;

                if (singleLinkedLicence)
                {
                    reasons.Add(AggregateDifference.Create(
                        AggregateDifferenceName.SingleLinkedLicenceIsDifferent,
                        $"The single linked licence ({otherAggregate.LinkedLicences[0]}) in " +
                        $"{{0}} is different to " +
                        $"{sourceAggregate.LinkedLicences.FirstOrDefault() ?? "N/A"} in {{1}}", otherAggregate, sourceAggregate));
                }
                else
                {
                    reasons.Add(AggregateDifference.Create(
                        onlyInOtherName,
                        $"View {otherAggregate.Id} contains {otherLinkedLicence} not present in the aggregate"));
                }
            }
        }

        if (sourceAggregate.Limits.Count != otherAggregate.Limits.Count)
        {
            var moreLimits = sourceAggregate.Limits.Count > otherAggregate.Limits.Count;
            var diff = sourceAggregate.Limits.Count - otherAggregate.Limits.Count;
            
            if (moreLimits)
            {
                var additional = sourceAggregate.Limits
                    .Where(l => otherAggregate.Limits.Any(ol => ol.Units == l.Units) == false)
                    .Select(l => $"{l.Value}{l.Units} {l.PeriodType}")
                    .ToList();
                
                var additionalStr = string.Join(", ", additional);
                var isMultiple = diff != 1;
                
                reasons.Add(AggregateDifference.Create(
                    AggregateDifferenceName.AdditionalLimits,
                    isMultiple
                        ? $"There are {diff} more limits in {{0}} ({additionalStr}) than in {{1}}"
                        : $"There is {diff} more limit in {{0}} ({additionalStr}) than in {{1}}", sourceAggregate, otherAggregate));
            }
            else
            {
                var missing = otherAggregate.Limits
                    .Where(l => sourceAggregate.Limits.Any(sl => sl.Units == l.Units) == false)
                    .Select(l => $"{l.Value}{l.Units} {l.PeriodType}")
                    .ToList();
                
                var missingStr = string.Join(", ", missing);
                var isMultiple = Math.Abs(diff) != 1;
                
                reasons.Add(AggregateDifference.Create(
                    AggregateDifferenceName.MissingLimits,
                    isMultiple
                        ? $"There are {Math.Abs(diff)} less limits ({missingStr}) in {{0}} " +
                            $"than in {{1}}"
                        : $"There is {Math.Abs(diff)} less limit ({missingStr}) in {{0}} " +
                         $"than in {{1}}", sourceAggregate, otherAggregate));
            }
        }
        
        foreach (var sourceLimit in sourceAggregate.Limits)
        {
            if (otherAggregate.Limits.Any(otherLimit => otherLimit.Value.FloatingEqualTo(sourceLimit.Value)))
            {
                continue;
            }

            var matchingLimits = otherAggregate.Limits
                .Where(otherLimit =>
                    otherLimit.PeriodType == sourceLimit.PeriodType
                    && otherLimit.Units == sourceLimit.Units)
                .ToList();

            var hasLimitForTypeAndUnits = matchingLimits.Count >= 1;

            if (hasLimitForTypeAndUnits)
            {
                reasons.Add(AggregateDifference.Create(
                    AggregateDifferenceName.LimitHasDifferentValue,
                    $"The limit for {sourceLimit.PeriodType} ({sourceLimit.Units}) is {sourceLimit.Value} " +
                    $"in aggregate {{0}} but {matchingLimits[0].Value} in view {{1}}", sourceAggregate, otherAggregate));
            }
            else
            {
                reasons.Add(AggregateDifference.Create(
                    AggregateDifferenceName.AdditionalLimits,
                    $"Limit {sourceLimit.Value} {sourceLimit.Units} {sourceLimit.PeriodType} is not " +
                    $"present in aggregate {{0}}", otherAggregate));
            }
        }
        
        foreach (var otherLimit in otherAggregate.Limits)
        {
            if (sourceAggregate.Limits.Any(sourceLimit => sourceLimit.Value.FloatingEqualTo(otherLimit.Value)))
            {
                continue;
            }
                
            var matchingLimits = sourceAggregate.Limits
                .Where(sourceLimit =>
                    otherLimit.PeriodType == sourceLimit.PeriodType
                    && otherLimit.Units == sourceLimit.Units)
                .ToList();

            var hasLimitForTypeAndUnits = matchingLimits.Count >= 1;
            
            if (hasLimitForTypeAndUnits)
            {
                reasons.Add(AggregateDifference.Create(
                    AggregateDifferenceName.LimitHasDifferentValue,
                    $"The limit for {otherLimit.PeriodType} ({otherLimit.Units}) is {matchingLimits[0].Value} " +
                        $"in aggregate {{0}} but {otherLimit.Value} in view {{1}}", sourceAggregate, otherAggregate));
            }
            else
            {
                reasons.Add(AggregateDifference.Create(
                    AggregateDifferenceName.MissingLimits,
                    $"Limit {otherLimit.Value} {otherLimit.Units} {otherLimit.PeriodType} is not " +
                    $"present in aggregate {{0}}", sourceAggregate));
            }
        }

        if (!FloatingEqualTo(sourceAggregate.GetCombinedLimitValue(), otherAggregate.GetCombinedLimitValue()))
        {
            reasons.Add(AggregateDifference.Create(
                AggregateDifferenceName.CombinedTotalDifferent,
                $"The combined total for aggregate {{0}} is {sourceAggregate.GetCombinedLimitValue()}, " +
                $"where as the combined total for view {{1}} is {otherAggregate.GetCombinedLimitValue()}", sourceAggregate, otherAggregate));
        }

        var explicitSourceAggregatePurposes = sourceAggregate.Purposes?
            .Where(p => p.IsImplicit == false)
            .ToList() ?? [];
        
        var explicitOtherAggregatePurposes = otherAggregate.Purposes?
            .Where(p => p.IsImplicit == false)
            .ToList() ?? [];
        
        if (explicitSourceAggregatePurposes.Count != explicitOtherAggregatePurposes.Count)
        {
            var diff = explicitSourceAggregatePurposes.Count - explicitOtherAggregatePurposes.Count;
            var hasMore = explicitSourceAggregatePurposes.Count > explicitOtherAggregatePurposes.Count;

            if (hasMore)
            {
                var additional = explicitSourceAggregatePurposes
                    .Where(p => explicitOtherAggregatePurposes.Any(op => op.Id == p.Id) == false)
                    .Select(p => p.Id)
                    .ToList() ?? [];

                var additionalStr = string.Join(", ", additional);
                var isMultiple = diff != 1;
                
                reasons.Add(AggregateDifference.Create(
                    AggregateDifferenceName.PurposesAreDifferent,
                    isMultiple
                        ? $"There are {diff} more purposes ({additionalStr}) in {sourceAggregate.Id} compared with {otherAggregate.Id}"
                        : $"There is {diff} more purpose ({additionalStr}) in {sourceAggregate.Id} compared with {otherAggregate.Id}",
                    sourceAggregate, otherAggregate));
            }
            else
            {
                var missing = explicitOtherAggregatePurposes
                    .Where(p => explicitSourceAggregatePurposes.Any(op => op.Id == p.Id) == false)
                    .Select(p => p.Id)
                    .ToList() ?? [];

                var missingStr = string.Join(", ", missing);
                var isMultiple = Math.Abs(diff) != 1;

                reasons.Add(AggregateDifference.Create(
                    AggregateDifferenceName.PurposesAreDifferent,
                    isMultiple
                        ? $"There are {Math.Abs(diff)} more purposes ({missingStr}) in {{0}} compared with {{1}}"
                        : $"There is {Math.Abs(diff)} more purpose ({missingStr}) in {{0}} compared with {{1}}", sourceAggregate, otherAggregate));
            }
        }
        
        if (sourceAggregate.TimeCutoff?.Date != otherAggregate.TimeCutoff?.Date)
        {
            reasons.Add(
                AggregateDifference.Create(
                    AggregateDifferenceName.TimeCutoffIsDifferent,
                    $"The time cutoff is different. {sourceAggregate.Id} is for " +
                    $"{sourceAggregate.TimeCutoff?.Date} where as {otherAggregate.Id} is for " +
                    $"{otherAggregate.TimeCutoff?.Date}"));
        }

        if (sourceAggregate.TimePeriod?.StartDate != otherAggregate.TimePeriod?.StartDate
            || sourceAggregate.TimePeriod?.EndDate != otherAggregate.TimePeriod?.EndDate)
        {
            reasons.Add(AggregateDifference.Create(
                AggregateDifferenceName.TimePeriodIsDifferent,
                $"The time period is different. {sourceAggregate.Id} starts on " +
                $"{sourceAggregate.TimePeriod?.StartDate} and finises on {sourceAggregate.TimePeriod?.EndDate}, " +
                $"where as {otherAggregate.Id} starts on {otherAggregate.TimePeriod?.StartDate} and finises " +
                $"on {otherAggregate.TimePeriod?.EndDate}"));
        }

        if (sourceAggregate.EffectiveDate != otherAggregate.EffectiveDate)
        {
            var bothNotNull = sourceAggregate.EffectiveDate != null
                && otherAggregate.EffectiveDate != null;

            if (bothNotNull)
            {
                reasons.Add(AggregateDifference.Create(
                    AggregateDifferenceName.EffectiveDatesAreDifferent,
                    $"The aggregate {{0}} effective date is {sourceAggregate.EffectiveDate}, while view {{1}} is {otherAggregate.EffectiveDate}", sourceAggregate, otherAggregate));
            }
        }

        if (sourceAggregate.IssueDate != otherAggregate.IssueDate)
        {
            if (sourceAggregate.IssueDate == null)
            {
                reasons.Add(AggregateDifference.Create(
                    AggregateDifferenceName.MissingIssuedDate,
                    $"The aggregate {{0}} is missing its issue date - the view {{1}} is {otherAggregate.IssueDate}", sourceAggregate, otherAggregate));
            }
            else if (sourceAggregate.IssueDate == null)
            {
                reasons.Add(AggregateDifference.Create(
                    AggregateDifferenceName.MissingIssuedDate,
                    $"This view {{0}} is missing its issue date - the aggregate {{1}} is ({sourceAggregate.IssueDate})", otherAggregate, sourceAggregate));
            }
            
            var sourceIsNewer = sourceAggregate.IssueDate > otherAggregate.IssueDate;
            if (!isFromAggregatePerspective) sourceIsNewer = !sourceIsNewer;
            
            var name = sourceIsNewer ? AggregateDifferenceName.IsNewer : AggregateDifferenceName.IsOlder;
            var word = sourceIsNewer ? "newer" : "older";
            var detail = isFromAggregatePerspective ?
                AggregateDifferenceDetailLine.Create($"The aggregate {{0}} is {word} ({sourceAggregate.IssueDate?.ToString("dd/MM/yyyy")}) " +
                    $"then view {{1}} ({otherAggregate.IssueDate?.ToString("dd/MM/yyyy")})", sourceAggregate, otherAggregate)
                : AggregateDifferenceDetailLine.Create($"The view {{0}} is {word} ({otherAggregate.IssueDate?.ToString("dd/MM/yyyy")}) " +
                    $"then aggregate {{1}} ({sourceAggregate.IssueDate?.ToString("dd/MM/yyyy")})", otherAggregate, sourceAggregate);
            
            reasons.Add(new AggregateDifference
            {
                Name = name,
                Details = [detail]
            });
        }

        var uniqueReasons = reasons
            .GroupBy(reason => reason.Name)
            .Select(group => group.First())
            .ToArray();

        if (uniqueReasons.Length == 0 && sourceAggregate.Id != otherAggregate.Id)
        {
            uniqueReasons = [AggregateDifference.Create(
                    AggregateDifferenceName.DifferentOrderOnly,
                "Aggregates are the same (only different by the perspective of which licence they " +
                    "were found in)")];
        }

        var percentageLikeness = 100;

        foreach (var reason in uniqueReasons)
        {
            percentageLikeness -= reason.Name switch
            {
                AggregateDifferenceName.DifferentAggregateType => 90,
                AggregateDifferenceName.SingleLinkedLicenceIsDifferent => 50,
                AggregateDifferenceName.PointsAreDifferent
                    or AggregateDifferenceName.PurposesAreDifferent
                    or AggregateDifferenceName.TimeCutoffIsDifferent
                    or AggregateDifferenceName.TimePeriodIsDifferent => 10,
                AggregateDifferenceName.LimitHasDifferentValue
                    or AggregateDifferenceName.MissingLimits
                    or AggregateDifferenceName.AdditionalLimits
                    or AggregateDifferenceName.MissingLinkedLicences
                    or AggregateDifferenceName.AdditionalLinkedLicences
                    or AggregateDifferenceName.CombinedTotalDifferent => 5,
                AggregateDifferenceName.DifferentOrderOnly
                    or AggregateDifferenceName.IsNewer
                    or AggregateDifferenceName.IsOlder
                    or AggregateDifferenceName.EffectiveDatesAreDifferent                    
                    or AggregateDifferenceName.MissingIssuedDate => 0,
                _ => throw new Exception($"Unknown aggregate type: {reason}")
            };
        }

        if (percentageLikeness == 100 && uniqueReasons.Length == 1)
        {
            uniqueReasons[0].Name = uniqueReasons[0].Name switch
            {
                AggregateDifferenceName.IsOlder => AggregateDifferenceName.IsOlderButOtherwiseIdentical,
                AggregateDifferenceName.IsNewer => AggregateDifferenceName.IsNewerButOtherwiseIdentical,
                _ => uniqueReasons[0].Name
            };
        }
        
        return (percentageLikeness, AggregateDifference.InOrderOfImportance(uniqueReasons));
    }
    
    public const string OtherViewKey = "Other";
    public const string IssuedViewKey = "Issued";
    public const string HistoricalViewKey = "Historical";

    public static List<(AggregateView?, string?)> ExtractExistingViews(Aggregate aggregate)
    {
        var allViews = new List<(AggregateView?, string?)>();

        if (aggregate.IssuedDocumentView != null)
        {
            allViews.AddRange((aggregate.IssuedDocumentView, IssuedViewKey));
        }

        allViews.AddRange(aggregate.OtherLicenceViews?
            .Select(v => ((AggregateView?)v, (string?)OtherViewKey))
            .ToArray() ?? []);
        allViews.AddRange(aggregate.HistoricalViews?
            .Select(v => ((AggregateView?)v, (string?)HistoricalViewKey))
            .ToArray() ?? []);

        return allViews;
    }

    private static AggregateDiscrepancies? GetDiscrepanciesBetweenAggregateAndViews(
        Aggregate aggregate,
        Licence licence,
        List<Licence> allLicences)
    {
        AggregateDiscrepancies? returnDiscrepancy = null;
        
        var noOutgoing = aggregate.ContainedIn?
            .All(ci => ci.Direction != InformationDirection.Outgoing) == true;

        if (noOutgoing)
        {
            returnDiscrepancy = new AggregateDiscrepancies
            {
                HasDiscrepancies = true,
                Reasons = [AggregateDifference.Create(
                        AggregateDifferenceName.NoOutgoingVersionOfAggregate,
                    $"This aggregate is incoming only. Licence {licence.LicenceNumber?.Value} does not make mention of it")]
            };
            
            return returnDiscrepancy;
        }

        var allViews = ExtractExistingViews(aggregate);
        
        if (allViews.Count == 0)
        {
            var aggregateIsOutgoing = aggregate.SourceLicenceNumber == licence.LicenceNumber?.Value;

            AggregateDifferenceName name;
            AggregateDifferenceDetailLine detail;
            
            if (aggregateIsOutgoing)
            {
                var allLicencesAvailable = aggregate.LinkedLicences?
                    .All(ll => allLicences.Any(l => l.LicenceNumber?.Value == ll && l.Status == ScrapeStatus.Ok)) == true;
                
                if (allLicencesAvailable)
                {
                    name = AggregateDifferenceName.NoIncomingVersionOfAggregate;
                    
                    var missingStr = MissingStr(licence, aggregate, InformationDirection.Incoming);
                    if (string.IsNullOrWhiteSpace(missingStr))
                    {
                        missingStr = aggregate.LinkedLicences?.FirstOrDefault() ?? "--";
                    }
                    
                    detail = AggregateDifferenceDetailLine.Create($"No accompanying incoming link from {missingStr}");
                }
                else
                {
                    name = AggregateDifferenceName.NoIncomingVersionOfAggregateNotAllLicencesAvailable;
                    detail = AggregateDifferenceDetailLine.Create("We did not have access to the referenced licences, so could not calculate if an accompanying incoming version of this aggregate was there");
                }
            }
            else
            {
                name = AggregateDifferenceName.NoOutgoingVersionOfAggregate;

                var missingStr = MissingStr(licence, aggregate, InformationDirection.Outgoing);
                detail = AggregateDifferenceDetailLine.Create($"{licence.LicenceNumber?.Value} does not link out to {missingStr}");
            }
            
            return new AggregateDiscrepancies
            {
                HasDiscrepancies = true,
                Reasons = [new AggregateDifference
                {
                    Name =  name,
                    Details = [detail]
                }]
            };
            
            // TODO this is menat to be about finding things without a backlink but isn't working right
            returnDiscrepancy = new AggregateDiscrepancies
            {
                // TODO Name?
                HasDiscrepancies = true
            };
            
            return returnDiscrepancy;
        }
        
        foreach (var view in allViews.Where(t => t.Item1 != null).Select(t => t.Item1!))
        {
            var (_, discrepancyReasons) = CalculateAggregatesSimilarity(
                aggregate,
                view,
                aggregate.ContainsLegalText ?? false,
                ReasonPerspective.Aggregate);

            discrepancyReasons = discrepancyReasons
                .Where(reason => reason.Name != AggregateDifferenceName.DifferentOrderOnly)
                .ToArray();

            if (discrepancyReasons.Length == 0)
            {
                continue;
            }

            returnDiscrepancy ??= new AggregateDiscrepancies
            {
                HasDiscrepancies = true
            };
            
            var newReasons = new List<AggregateDifference>();
            newReasons.AddRange(returnDiscrepancy.Reasons);
            newReasons.AddRange(discrepancyReasons);

            var groupedNewReasons = newReasons
                .GroupBy(reason => reason.Name)
                .Select(grp => new AggregateDifference
                {
                    Name = grp.Key,
                    Details = grp.SelectMany(r => r.Details).ToArray()
                })
                .ToList();

            var additionalLinkedLicencesGroups = groupedNewReasons
                .Where(r => r.Name == AggregateDifferenceName.AdditionalLinkedLicences)
                .ToList();

            var supersetReasonExists = groupedNewReasons
                .Any(r => r.Name == AggregateDifferenceName.IsSuperset);
            
            if (additionalLinkedLicencesGroups.Count >= 1 && !supersetReasonExists)
            {
                /*groupedNewReasons.Insert(0, AggregateDifference.Create(
                    AggregateDifferenceName.IsSuperset,
                    $"{aggregate.Id} is a superset of its views"));*/
            }
            
            returnDiscrepancy.Reasons = AggregateDifference.InOrderOfImportance(groupedNewReasons);
        }

        return returnDiscrepancy;
    }

    private static string MissingStr(
        Licence licence,
        Aggregate aggregate,
        InformationDirection direction)
    {
        var licencesInLicence = new List<string>
        {
            licence.LicenceNumber!.Value!
        };
                
        licencesInLicence.AddRange(
            licence.LinkedLicences
                .Where(ll => ll.ContainedIn!
                    .Any(ci => ci.Direction == direction))
                .Select(ll => ll.LicenceNumber!));
                
        var licencesInAggregate = new List<string>
        {
            aggregate.SourceLicenceNumber!
        };
                
        licencesInAggregate.AddRange(aggregate.LinkedLicences!);

        var missing = licencesInAggregate.Except(licencesInLicence);
        return string.Join(", ", missing);
    }
    
    public static void SetDiscrepancyInfo(List<LicenceSet> licenceSets, List<Licence> allLicences)
    {
        foreach (var licenceSet in licenceSets)
        {
            SetDiscrepancyInfoForLicences(licenceSet.Licences, allLicences);
            
            if (licenceSet.AggregateSets == null)
            {
                continue;
            }

            foreach (var aggregate in licenceSet.AggregateSets!)
            {
                aggregate.Discrepancies = GetDiscrepanciesBetweenAggregateAndViews(
                    aggregate,
                    licenceSet.Licences[0],
                    allLicences);
            }
        }
    }
    
    private static void SetDiscrepancyInfoForLicences(IEnumerable<Licence> licences, List<Licence> allLicences)
    {
        var okayLicences = licences
            .Where(l => l.Status == ScrapeStatus.Ok)
            .ToList();

        foreach (var licence in okayLicences
            .Where(licence => !string.IsNullOrWhiteSpace(licence.LicenceNumber?.Value)))
        {
            if (licence.AbstractionLimits.Aggregates == null)
            {
                continue;
            }
            
            foreach (var aggregate in licence.AbstractionLimits.Aggregates)
            {
                aggregate.Discrepancies = GetDiscrepanciesBetweenAggregateAndViews(
                    aggregate,
                    licence,
                    allLicences);
            }
        }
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
            // Pooling every candidate's source licence let a sibling supply the one this aggregate
            // was missing, so a group could match on a licence it never names.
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

            // A more recently issued aggregate wins, even over one with more linked licences
            var isOlder = otherAggregate.IssueDate < aggregate.IssueDate;
            
            if (!notFound
                && hasMoreLicences
                && sameCombinedValue
                && !isOlder)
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

    public static void UpdateLicenceAggregatesFromLicenceSets(
        List<LicenceSet> licenceSets,
        List<Licence> allLicences)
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

                var aggregateLicenceNumbers = new List<string> { aggregate.SourceLicenceNumber! };
                aggregateLicenceNumbers.AddRange(aggregate.LinkedLicences!);

                foreach (var aggregateLicenceNumber in aggregateLicenceNumbers)
                {
                    var licenceSetLicence = licenceSet.Licences
                        .FirstOrDefault(l => l.LicenceNumber?.Value == aggregateLicenceNumber);

                    if (licenceSetLicence is not { Status: ScrapeStatus.Ok })
                    {
                        continue;
                    }
                    
                    if (licenceSetLicence.AbstractionLimits.Aggregates == null)
                    {
                        var newAggregate = aggregate.Clone();

                        if (newAggregate.SourceLicenceNumber != licenceSetLicence.LicenceNumber?.Value)
                        {
                            newAggregate.IsAsIssued = false;
                        }
                        
                        licenceSetLicence.AbstractionLimits.Aggregates = [newAggregate];
                        continue;
                    }

                    var newAggregates = new List<Aggregate>();

                    var licenceAlreadyHasVersionOfAggregate = licenceSetLicence.AbstractionLimits.Aggregates!
                        .Any(agg => AreAggregatesSimilarEnoughToGroup(
                            aggregate,
                            agg,
                            true, // We don't care about legal text for this
                            ReasonPerspective.Aggregate,
                            out _,
                            out _));

                    foreach (var licenceAggregate in licenceSetLicence.AbstractionLimits.Aggregates!)
                    {
                        var matchingViews = aggregate.OtherLicenceViews?
                            .Where(v => v.Id == licenceAggregate.Id)
                            .ToList() ?? [];

                        if (matchingViews.Count == 0)
                        {
                            newAggregates.Add(licenceAggregate.Clone());
                        }

                        var missingLinkedLicences = aggregate.LinkedLicences
                            .Where(ll => licenceSetLicence.LinkedLicences.All(ll2 => ll2.LicenceNumber != ll)
                                         && ll != licenceSetLicence.LicenceNumber?.Value)
                            .ToList();

                        if (missingLinkedLicences.Count == 0)
                        {
                            if (newAggregates.All(newAgg => newAgg.Id != licenceAggregate.Id))
                            {
                                newAggregates.Add(licenceAggregate.Clone());
                            }

                            if (!licenceAlreadyHasVersionOfAggregate && newAggregates.All(newAgg => newAgg.Id != aggregate.Id))
                            {
                                newAggregates.Add(aggregate.Clone());
                            }

                            continue;
                        }

                        if (newAggregates.All(newAgg => newAgg.Id != aggregate.Id))
                        {
                            newAggregates.Add(aggregate.Clone());
                        }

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
                            .Where(agg => agg.Id != newAggregate.Id)
                            .ToList();

                        var supersets = GetSupersets(newAggregate, otherAggregates);
                        var isForLicence = newAggregate.SourceLicenceNumber == aggregateLicenceNumber;

                        if (!isForLicence)
                        {
                            newAggregate.IsAsIssued = false;
                            
                            int? percentageLikeness = null;
                            AggregateDifference[] reasons = [];

                            var allOtherAggregates = otherAggregates.ToList();
                            allOtherAggregates.AddRange(licenceSetLicence.AbstractionLimits.Aggregates ?? []);
                            allOtherAggregates.AddRange((licenceSetLicence.AbstractionLimits.Aggregates?
                                .Select(agg => agg.IssuedDocumentView)
                                .Where(idv => idv != null) ?? [])!);

                            allOtherAggregates = allOtherAggregates
                                .GroupBy(agg => agg.Id)
                                .Select(group => group.First())
                                .ToList();
                            
                            var sourceAggregateForLicence = allOtherAggregates.FirstOrDefault(
                                agg => 
                                    agg.IsAsIssued != newAggregate.IsAsIssued
                                    && agg.SourceLicenceNumber == licenceSetLicence.LicenceNumber?.Value
                                    && AreAggregatesSimilarEnoughToGroup(
                                        newAggregate,
                                        agg,
                                        newAggregate.ContainsLegalText ?? false,
                                        ReasonPerspective.View,
                                        out percentageLikeness,
                                        out reasons));

                            if (sourceAggregateForLicence != null)
                            {
                                newAggregate.IssuedDocumentView = AggregateView.FromAggregate(
                                    sourceAggregateForLicence,
                                    reasons,
                                    percentageLikeness);
                                newAggregate.IssuedDocumentView.IsAsIssued = null;
                                newAggregate.IssuedDocumentView.IssuedDocumentView = null;
                                newAggregate.IssuedDocumentView.OtherLicenceViews = null;

                                var othersWithIssuedRemoved = newAggregate.OtherLicenceViews?
                                    .Where(v => v.Id != sourceAggregateForLicence.Id)
                                    .ToArray();

                                newAggregate.OtherLicenceViews = othersWithIssuedRemoved?.Length > 0
                                    ? othersWithIssuedRemoved
                                    : null;
                            }
                            
                            newNewAggregates.Add(newAggregate);
                            continue;
                        }
                        
                        if (supersets.Count == 0)
                        {
                            newNewAggregates.Add(newAggregate);
                        }
                        else
                        {
                            foreach (var superset in supersets)
                            {
                                var contained = superset.OtherLicenceViews?.Any(v => v.Id == newAggregate.Id) == true;

                                if (contained)
                                {
                                    continue;
                                }

                                var views = new List<AggregateView>();

                                if (superset.OtherLicenceViews != null)
                                {
                                    views.AddRange(superset.OtherLicenceViews);
                                }

                                views.Add(AggregateView.FromAggregate(
                                    newAggregate,
                                    [new AggregateDifference
                                    {
                                        Name = AggregateDifferenceName.DifferentOrderOnly
                                    }],
                                    null));

                                superset.OtherLicenceViews = views.ToArray();
                            }
                        }
                    }

                    // De-duplicating by picking best
                    if (newNewAggregates.Count >= 2)
                    {
                        var deDuped = new List<Aggregate>();
                        deDuped.AddRange(newNewAggregates.Where(aggLoop =>
                            aggLoop.IsAsIssued == true || aggLoop.PrimaryType != PrimaryType.LicenceToLicence));

                        foreach (var agg in newNewAggregates.Where(aggLoop =>
                            aggLoop.PrimaryType == PrimaryType.LicenceToLicence && deDuped.All(dd => dd.Id != aggLoop.Id)))
                        {
                            var weAlreadyHaveAsAlt = deDuped.Any(aggLoop =>
                                agg.Id == aggLoop.Id
                                || agg.Id == aggLoop.IssuedDocumentView?.Id
                                || aggLoop.OtherLicenceViews?.Any(aggLoop2 => agg.Id == aggLoop2.Id) == true);
                            
                            if (weAlreadyHaveAsAlt)
                            {
                                continue;
                            }

                            int? percentageLikeness = null;
                            AggregateDifference[] reasons = [];
                            
                            var existingMatches = deDuped
                                .Where(aggLoop =>
                                    AreAggregatesSimilarEnoughToGroup(agg,
                                        aggLoop,
                                        true,
                                        ReasonPerspective.Aggregate,
                                        out percentageLikeness,
                                        out reasons))
                                .ToList();

                            if (existingMatches.Count != 0)
                            {
                                var existingMatch = existingMatches.First();
                                
                                var newOtherLicenceViews = new List<AggregateView>();
                                newOtherLicenceViews.AddRange(existingMatch.OtherLicenceViews ?? []);

                                var newOther = AggregateView.FromAggregate(agg, reasons, percentageLikeness);
                                newOther.OtherLicenceViews = null;
                                newOther.IsAsIssued = null;
                                newOther.IssuedDocumentView = null;
                                
                                newOtherLicenceViews.Add(newOther);
                                
                                existingMatch.OtherLicenceViews = newOtherLicenceViews.ToArray();
                                existingMatch.Discrepancies = GetDiscrepanciesBetweenAggregateAndViews(
                                    existingMatch,
                                    licenceSetLicence,
                                    allLicences);
                                
                                continue;
                            }
                            
                            deDuped.Add(agg);
                        }

                        newNewAggregates = deDuped;
                    }

                    licenceSetLicence.AbstractionLimits.Aggregates = newNewAggregates.Count > 0
                        ? newNewAggregates.ToArray()
                        : null;
                }
            }
        }
    }

    private static bool FloatingEqualTo(this double? value1, double? value2)
    {
        return Math.Abs((value1 ?? 0) - (value2 ?? 0)) < 0.0000001; 
    }

    private static List<string> AllLicenceNumbers(Aggregate aggregate)
    {
        var returnList = new List<string>();
        returnList.AddRange(aggregate.LinkedLicences ?? []);

        if (!string.IsNullOrEmpty(aggregate.SourceLicenceNumber))
        {
            returnList.Add(aggregate.SourceLicenceNumber);
        }

        return returnList;
    }


    private static bool IsOneLimitPerPeriod(AbstractionLimitGroup group)
    {
        return group.Limits
            .GroupBy(limit => limit.PeriodType)
            .All(period => period.Count() == 1);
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

        // An aggregate restricts some other limit, so a lone limit is not one however the document
        // words it - 2/27/21/355/R01 calls itself an aggregate and is still the only limit in it.
        // A group repeating a period holds a limit per point that extraction merged into one.
        if (!Array.Exists(individuals, individual => individual.Limits.Count > 0)
            && Array.TrueForAll(aggregates, IsOneLimitPerPeriod)
            && Array.Exists(aggregates, aggregate => aggregate.PrimaryType == PrimaryType.InLicence))
        {
            return (
                individuals
                    .Concat(aggregates.Where(a => a.PrimaryType == PrimaryType.InLicence))
                    .ToArray(),
                aggregates.Where(a => a.PrimaryType != PrimaryType.InLicence).ToArray());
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

        // NALD limits are wanted where they complement a condition in the document, never as an
        // aggregate of their own. An unmatched one becomes a group stating no point and no
        // purpose, which both promotion paths below read as covering the whole licence.
        // A group stating no provenance at all is not a NALD one.
        bool IsNaldOnly(AbstractionLimitGroup group)
        {
            var sources = (group.ContainedIn ?? [])
                .Concat(group.Limits.SelectMany(limit => limit.ContainedIn ?? []))
                .Select(containedIn => containedIn.Source)
                .ToList();

            return sources.Count > 0 && sources.TrueForAll(source => source == InformationSource.Nald);
        }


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
        // The section can run past its end into later conditions, which can outnumber the real
        // limits, so only groups stating a quantity get a vote.
        var limitsCondition = individuals
            .Where(group => group.Limits.Count > 0)
            .Select(group => LimitQualifierHelper.LeadingClauseNumber(group.DocumentIdentifier))
            .Concat(aggregates
                .Where(group => group.Limits?.Count > 0)
                .Select(group => LimitQualifierHelper.LeadingClauseNumber(group.DocumentIdentifier)))
            .Where(condition => condition != null)
            .GroupBy(condition => condition)
            .OrderByDescending(group => group.Count())
            .Select(group => group.Key)
            .FirstOrDefault();

        AggregateTraceHelper.Promotion(
            licenceNumber,
            lowestPoints,
            lowestPurposes,
            limitsCondition,
            individuals
                .Select(g => (g.DocumentIdentifier,
                    g.Points?.Count(x => x.IsImplicit != true) ?? 0,
                    g.Purposes?.Count(x => x.IsImplicit != true) ?? 0,
                    false))
                .Concat(aggregates.Select(g => (g.DocumentIdentifier,
                    g.Points?.Count(x => x.IsImplicit != true) ?? 0,
                    g.Purposes?.Count(x => x.IsImplicit != true) ?? 0,
                    true))));

        foreach (var individual in individuals)
        {
            if (IsNaldOnly(individual))
            {
                newIndividuals.Add(individual);
                continue;
            }

            if (limitsCondition != null
                && LimitQualifierHelper.LeadingClauseNumber(individual.DocumentIdentifier) is { } condition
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

        // The same guard, applied to aggregates the converter has already made rather than only
        // to promotion candidates. 9/40/03/0511/S arrives with 9.1 an aggregate while its limits
        // sit in condition 6, and nothing was looking at it.
        foreach (var aggregate in aggregates)
        {
            var aggregateCondition =
                LimitQualifierHelper.LeadingClauseNumber(aggregate.DocumentIdentifier);

            // No clause number at all, while the rest of the document is numbered, is a schedule
            // heading the section ran into - which is why null must fail this comparison too. The
            // promotion candidates above deliberately keep the opposite rule: applying this one
            // there suppresses a real unnumbered aggregate for every spurious one it removes.
            if (limitsCondition != null && aggregateCondition != limitsCondition)
            {
                newIndividuals.Add(aggregate);
                continue;
            }

            newAggregates.Add(aggregate);
        }

        AggregateTraceHelper.Result(
            licenceNumber,
            newAggregates.Select(a => (
                a.DocumentIdentifier,
                a.PrimaryType.ToString(),
                a.Limits.Select(l => $"{l.Value} {l.Units}/{l.PeriodType}"),
                a.TimePeriod == null
                    ? null
                    : $"{a.TimePeriod.StartDate}..{a.TimePeriod.EndDate}/{a.TimePeriod.PeriodType}"
                      + $" cutoff={a.TimeCutoff?.CutoffType}:{a.TimeCutoff?.Date}")));

        return (newIndividuals.ToArray(), newAggregates.ToArray());
    }

    public static string? GetNaldType(NaldAbstractionData? naldDataLine)
    {
        var naldAggregateCondition = naldDataLine?.AggregateConditions;

        return naldAggregateCondition?.Count > 0 && !string.IsNullOrEmpty(naldAggregateCondition[0].Condition)
            ? naldAggregateCondition[0].Condition
            : null;
    }

    /// A group is split only at "and licence" and "so that no more", so without this a clause
    /// sitting before an aggregate clause inherits its text, its purposes and its points - which
    /// is what makes those clauses read as aggregates.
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

    public static void SortAggregatesAlphabetically(List<LicenceSet> licenceSets, IReadOnlyList<Licence> allLicences)
    {
        foreach (var licenceSet in licenceSets)
        {
            if (licenceSet.AggregateSets == null)
            {
                continue;
            }

            licenceSet.AggregateSets = SortAggregatesAlphabetically(licenceSet.AggregateSets);
        }

        SortAggregatesAlphabetically(allLicences);
        SortViewsAlphabetically(licenceSets, allLicences);
    }
    
    public static List<LicenceSet> SortLicenceSetsAlphabetically(List<LicenceSet> licenceSets)
    {
        return licenceSets.OrderBy(licenceSet => licenceSet.LicenceSetId).ToList();
    }
    
    public static void SortLicencesInLicenceSetsAlphabetically(List<LicenceSet> licenceSets)
    {
        foreach (var licenceSet in licenceSets)
        {
            licenceSet.Licences = licenceSet.Licences.OrderBy(licence => licence.LicenceNumber?.Value).ToArray();
        }
    }
    
    private static void SortViewsAlphabetically(List<LicenceSet> licenceSets, IEnumerable<Licence> allLicences)
    {
        foreach (var licenceSet in licenceSets)
        {
            if (licenceSet.AggregateSets == null)
            {
                continue;
            }
            
            foreach (var aggregateSet in licenceSet.AggregateSets)
            {
                SortViewsAlphabetically(aggregateSet);
            }
        }

        SortViewsAlphabetically(allLicences);
    }
    
    private static void SortViewsAlphabetically(IEnumerable<Licence> licences)
    {
        foreach (var licence in licences)
        {
            if (licence.AbstractionLimits.Aggregates == null)
            {
                continue;
            }
            
            foreach (var aggregate in licence.AbstractionLimits.Aggregates)
            {
                SortViewsAlphabetically(aggregate);
            }
        }
    }
    
    private static void SortAggregatesAlphabetically(IEnumerable<Licence> licences)
    {
        foreach (var licence in licences)
        {
            if (licence.AbstractionLimits.Aggregates == null)
            {
                continue;
            }

            licence.AbstractionLimits.Aggregates = SortAggregatesAlphabetically(licence.AbstractionLimits.Aggregates);
        }
    }
    
    private static Aggregate[] SortAggregatesAlphabetically(IReadOnlyList<Aggregate> aggregates)
    {
        foreach (var aggregate in aggregates)
        {
            if (aggregate.Discrepancies == null)
            {
                continue;
            }

            foreach (var reason in aggregate.Discrepancies.Reasons)
            {
                reason.Details = reason.Details.OrderBy(d => d.Message).ToArray();
            }
        }
        
        return aggregates
            .OrderBy(a => a.DocumentIdentifier)
            .ThenBy(a => a.Id)
            .ToArray();
    }

    private static void SortViewsAlphabetically(Aggregate aggregate)
    {
        if (aggregate.OtherLicenceViews == null)
        {
            return;
        }
        
        aggregate.OtherLicenceViews = aggregate.OtherLicenceViews
            .OrderBy(v => v.Id)
            .ToArray();
    }
}
