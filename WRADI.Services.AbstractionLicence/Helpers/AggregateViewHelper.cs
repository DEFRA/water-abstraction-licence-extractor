using WALE.ProcessFile.Core.Enums;
using WRADI.Core.AbstractionLicence.Enums;
using WRADI.Core.AbstractionLicence.Helpers;
using WRADI.Core.AbstractionLicence.Models;

namespace WRADI.DocumentType.AbstractionLicence.Helpers;

/// <summary>
/// An aggregate's view: the same limit reached by a different route.
/// </summary>
public static class AggregateViewHelper
{
    public static AggregateView[]? DeDupeViews(AggregateView[]? views)
    {
        return views?
            .GroupBy(v => v.Id)
            .Select(v => v.First())
            .ToArray();
    }

    public static void RemoveDuplicateViews(IEnumerable<Licence> licences)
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
            
            foreach (var aggregate in licence.AbstractionLimits.Aggregates)
            {
                if (aggregate.OtherLicenceViews == null)
                {
                    continue;
                }

                aggregate.OtherLicenceViews = aggregate.OtherLicenceViews
                    .GroupBy(v => v.Id)
                    .Select(g => g.First())
                    .ToArray();;
            }
        }
    }
    
    public static void SetViewProperties(Aggregate aggregate, List<(AggregateView? View, string? Type)> allViews)
    {
        if (allViews.Count == 0)
        {
            return;
        }
        
        var issuedDocumentView = allViews
            .FirstOrDefault(t => t.Type == AggregateHelper.IssuedViewKey)
            .View;
        
        if (issuedDocumentView != null)
        {
            aggregate.IssuedDocumentView = issuedDocumentView.Clone();
            aggregate.IsAsIssued = false;
            aggregate.IssuedDocumentView.OtherLicenceViews = null;
            aggregate.IssuedDocumentView.IssuedDocumentView = null;
        }

        var others = allViews
            .Where(t => t.Type == AggregateHelper.OtherViewKey)
            .Select(t => t.View!)
            .ToArray();

        foreach (var other in others)
        {
            other.IssuedDocumentView = null;
            other.IsAsIssued = null;
        }

        aggregate.OtherLicenceViews = others;
        aggregate.HistoricalViews = allViews
            .Where(t => t.Type == AggregateHelper.HistoricalViewKey)
            .Select(t => t.View!)
            .ToArray();
    }

    public static void SquashTwoLevelViews(List<LicenceSet> licenceSets)
    {
        foreach (var licenceSet in licenceSets)
        {
            SquashTwoLevelViews(licenceSet.Licences);
                
            if (licenceSet.AggregateSets == null)
            {
                continue;
            }
            
            foreach (var aggregate in licenceSet.AggregateSets)
            {
                if (aggregate.OtherLicenceViews == null)
                {
                    continue;
                }
                
                aggregate.OtherLicenceViews = SquashTwoLevelViews(aggregate.OtherLicenceViews).ToArray();
            }
        }
    }

    public static void SquashTwoLevelViews(IEnumerable<Licence> licences)
    {
        foreach (var licence in licences)
        {
            if (licence.AbstractionLimits.Aggregates == null)
            {
                continue;
            }
            
            foreach (var aggregate in licence.AbstractionLimits.Aggregates)
            {
                if (aggregate.OtherLicenceViews == null)
                {
                    continue;
                }
                
                aggregate.OtherLicenceViews = SquashTwoLevelViews(aggregate.OtherLicenceViews).ToArray();
            }
        }
    }

    public static List<AggregateView> SquashTwoLevelViews(IEnumerable<AggregateView> views)
    {
        var newViews = new List<AggregateView>();
        var viewsList = views.ToList();
                    
        foreach (var view in viewsList)
        {
            newViews.Add(view);

            var anyOtherLicenceViews = view.OtherLicenceViews?.Length > 0;
            var hasIssuedLicenceView = view.IssuedDocumentView != null;
            
            if (!anyOtherLicenceViews && !hasIssuedLicenceView)
            {
                continue;
            }

            var viewsCopy = view.OtherLicenceViews?.ToList() ?? [];

            if (view.IssuedDocumentView != null)
            {
                viewsCopy.Add(view.IssuedDocumentView!);
            }

            var uniqueViews = viewsCopy
                .Where(vv =>
                {
                    var contained = viewsList.Any(v => v.Id == vv.Id);
                    return !contained;
                })
                .ToList();
                        
            newViews.AddRange(uniqueViews);
            view.OtherLicenceViews = null;
        }

        return newViews;
    }

    public static void SwapOutInstancesOfAggregates(
        List<Licence> allLicences,
        Aggregate fromAggregate,
        Aggregate toAggregate,
        List<AggregateView> views)
    {
        foreach (var licence in allLicences)
        {
            var aggregates = licence.AbstractionLimits.Aggregates;
            if (aggregates == null || aggregates.Length == 0)
            {
                continue;
            }
            
            var newAggregates = new List<Aggregate>();

            foreach (var aggregate in aggregates)
            {
                if (aggregate.Id != fromAggregate.Id)
                {
                    newAggregates.Add(aggregate);
                    continue;
                }

                var allViews = new List<(AggregateView? View, string? Type)>();
                
                foreach (var view in views)
                {
                    var viewKey = GetViewKey(view, licence);
                    allViews.Add((view, viewKey));
                }

                var clonedAggregate = toAggregate.Clone();
                SetViewProperties(clonedAggregate, allViews);
                
                newAggregates.Add(clonedAggregate);
            }
            
            licence.AbstractionLimits.Aggregates = newAggregates.ToArray();
        }
    }

    public static string GetViewKey(Aggregate aggregate, Licence? licence)
    {
        return aggregate.SourceLicenceNumber == licence?.LicenceNumber?.Value
            ? AggregateHelper.IssuedViewKey
            : AggregateHelper.OtherViewKey;
    }

    public static Aggregate MergeIntoNewAggregate(
        Aggregate oldAggregate,
        Aggregate newAggregate,
        Licence licence,
        LicenceSet? matchingLicenceSet,
        List<(AggregateView? View, string? Key)> allViews,
        List<Licence> allLicences,
        bool updateLicences)
    {
        newAggregate = newAggregate.Clone();
        newAggregate.IsAsIssued = null;

        AggregateHelper.AreAggregatesSimilarEnoughToGroup(
            oldAggregate,
            newAggregate,
            oldAggregate.ContainsLegalText ?? false,
            ReasonPerspective.Aggregate,
            out var percentageLikeness,
            out var differenceReasons);

        var view = AggregateView.FromAggregate(
            oldAggregate,
            differenceReasons,
            percentageLikeness);

        if (allViews.All(v => v.View?.Id != oldAggregate.Id))
        {
            var viewKey = GetViewKey(oldAggregate, null);
            allViews.Add((view, viewKey));            
        }

        SetViewProperties(newAggregate, allViews);
        
        if (matchingLicenceSet != null)
        {
            // Update licence aggregate set
            var newAggregateSet = matchingLicenceSet.AggregateSets!.ToList();
            newAggregateSet.Remove(oldAggregate);
            newAggregateSet.Add(newAggregate);

            matchingLicenceSet.AggregateSets = newAggregateSet.ToArray();
        }

        if (!updateLicences)
        {
            return newAggregate;
        }

        // Update licence aggregates
        var newLicenceAggregates = licence.AbstractionLimits.Aggregates!.ToList();
        newLicenceAggregates.Remove(oldAggregate);

        var alreadyHasNewAggregate = newLicenceAggregates.Any(agg => agg.Id == newAggregate.Id);

        if (!alreadyHasNewAggregate)
        {
            newLicenceAggregates.Add(newAggregate.Clone());
        }

        licence.AbstractionLimits.Aggregates = newLicenceAggregates.ToArray();

        var viewsOnly = allViews
            .Select(t => t.View)
            .Where(t => t != null)
            .Select(v => v!)
            .ToList();

        if (oldAggregate.OtherLicenceViews != null)
        {
            foreach (var otherLicenceView in oldAggregate.OtherLicenceViews!)
            {
                var similarEnough = AggregateHelper.AreAggregatesSimilarEnoughToGroup(
                    newAggregate,
                    otherLicenceView,
                    newAggregate.ContainsLegalText ?? false,
                    ReasonPerspective.Aggregate,
                    out percentageLikeness,
                    out differenceReasons);

                var isIdentical = percentageLikeness == 100;// TODO this can come later && differenceReasons.Length == 0;

                if (similarEnough && !isIdentical)
                {
                    var sourceIsNewer = differenceReasons
                        .Any(r => r.Name is AggregateDifferenceName.IsNewer
                            or AggregateDifferenceName.IsNewerButOtherwiseIdentical);

                    var hasAdditionalLinkedLicences = differenceReasons
                        .Any(r => r.Name == AggregateDifferenceName.AdditionalLinkedLicences);

                    var aggregateNeedsUpdating = sourceIsNewer || hasAdditionalLinkedLicences;

                    if (aggregateNeedsUpdating)
                    {
                        SwapOutInstancesOfAggregates(
                            allLicences,
                            otherLicenceView,
                            newAggregate,
                            viewsOnly);
                    }
                }
            }
        }

        SwapOutInstancesOfAggregates(
            allLicences,
            oldAggregate,
            newAggregate,
            viewsOnly);

        return newAggregate;
    }
    
    public static void UpdateLicenceAggregatesToBestAndAddViews(List<Licence> allLicences)
    {
        foreach (var sourceLicence in allLicences)
        {
            var sourceAggregates = sourceLicence.AbstractionLimits.Aggregates;
            if (sourceAggregates == null || sourceAggregates.Length == 0)
            {
                continue;
            }

            var replacementAggregates = new List<(Aggregate Previous, Aggregate New)>();
            var otherLicences = allLicences.Except([sourceLicence]).ToList();

            foreach (var otherLicence in otherLicences)
            {
                var otherAggregates = otherLicence.AbstractionLimits.Aggregates;
                if (otherAggregates == null || otherAggregates.Length == 0)
                {
                    continue;
                }

                foreach (var otherAggregate in otherAggregates)
                {
                    int? percentageLikeness = null;
                    AggregateDifference[] differenceReasons = [];
                    
                    var matchingSourceAggregate = sourceAggregates
                        .FirstOrDefault(sourceAggregate => AggregateHelper.AreAggregatesSimilarEnoughToGroup(
                            sourceAggregate,
                            otherAggregate,
                            true, // Skip this check here
                            ReasonPerspective.Aggregate,
                            out percentageLikeness,
                            out differenceReasons));

                    if (matchingSourceAggregate == null)
                    {
                        continue;
                    }
                    
                    var aggregateNeedsUpdating = false;
                    var isIdentical = percentageLikeness == 100;
                        
                    if (!isIdentical)
                    {
                        var canUse = AggregateHelper.AreAggregatesSimilarEnoughToGroup(
                            matchingSourceAggregate,
                            otherAggregate,
                            matchingSourceAggregate.ContainsLegalText ?? false,
                            ReasonPerspective.Aggregate,
                            out percentageLikeness,
                            out differenceReasons);

                        if (canUse)
                        {
                            var otherIsNewer = differenceReasons
                                .Any(r => r.Name == AggregateDifferenceName.IsOlder);

                            var isSameAge = matchingSourceAggregate.IssueDate == otherAggregate.IssueDate;
                            
                            var otherHasAdditionalLinkedLicences = differenceReasons
                                .Any(r => r.Name == AggregateDifferenceName.MissingLinkedLicences);

                            aggregateNeedsUpdating = otherIsNewer || (isSameAge && otherHasAdditionalLinkedLicences);
                        }
                    }

                    if (aggregateNeedsUpdating)
                    {
                        var allViews = new List<(AggregateView? View, string? Key)>();
                        
                        var aggregateToUse = otherAggregate.Clone();

                        if (otherAggregate.IssuedDocumentView != null)
                        {
                            var notForSourceLicence = otherLicence.LicenceNumber?.Value != otherAggregate.IssuedDocumentView.SourceLicenceNumber;

                            if (notForSourceLicence)
                            {
                                var newOther = otherAggregate.OtherLicenceViews?.ToList() ?? [];
                                newOther.Add(otherAggregate.IssuedDocumentView.Clone());
                                otherAggregate.OtherLicenceViews = newOther.ToArray();

                                otherAggregate.IssuedDocumentView = null;
                            }
                            else
                            {
                                allViews.AddRange((otherAggregate.IssuedDocumentView, AggregateHelper.IssuedViewKey));
                            }
                        }

                        if (otherAggregate.OtherLicenceViews != null)
                        {
                            var x = otherAggregate.OtherLicenceViews
                                .Select(v => ((AggregateView?)v.Clone(), (string?)AggregateHelper.OtherViewKey))
                                .ToList();
                            
                            allViews.AddRange(x);
                        }
                        
                        aggregateToUse = MergeIntoNewAggregate(
                            matchingSourceAggregate,
                            aggregateToUse,
                            sourceLicence,
                            null,
                            allViews,
                            allLicences,
                            true);
                        
                        SetViewProperties(aggregateToUse, allViews);

                        var alreadyInReplacementList = replacementAggregates
                            .Any(rAgg => rAgg.New.Id == aggregateToUse.Id);

                        if (!alreadyInReplacementList)
                        {
                            replacementAggregates.Add((matchingSourceAggregate, aggregateToUse));                            
                        }
                        
                        continue;
                    }
                    
                    var alreadyLinked =
                        matchingSourceAggregate.OtherLicenceViews?.Any(v => v.Id == otherAggregate.Id) == true
                        || matchingSourceAggregate.HistoricalViews?.Any(v => v.Id == otherAggregate.Id) == true
                        || matchingSourceAggregate.IssuedDocumentView?.Id == otherAggregate.Id;
                    
                    if (alreadyLinked)
                    {
                        continue;
                    }

                    var otherLicenceViews = new List<AggregateView>();

                    if (matchingSourceAggregate.OtherLicenceViews != null)
                    {
                        otherLicenceViews.AddRange(matchingSourceAggregate.OtherLicenceViews);
                    }
                    
                    otherLicenceViews.Add(AggregateView.FromAggregate(
                        otherAggregate,
                        [new AggregateDifference()],
                        percentageLikeness));

                    otherLicenceViews = SquashTwoLevelViews(otherLicenceViews)
                        .Where(v => v.Id != matchingSourceAggregate.Id)
                        .Where(v => v.Id != matchingSourceAggregate.IssuedDocumentView?.Id)
                        .ToList();
                    
                    // Decouple instances of the views
                    matchingSourceAggregate.OtherLicenceViews = otherLicenceViews.Count >= 1 ? otherLicenceViews
                        .Select(v => v.Clone())
                        .ToArray() : null;

                    if (matchingSourceAggregate.OtherLicenceViews == null)
                    {
                        continue;
                    }
                    
                    foreach (var view in matchingSourceAggregate.OtherLicenceViews)
                    {
                        _ = AggregateHelper.AreAggregatesSimilarEnoughToGroup(
                            matchingSourceAggregate,
                            view,
                            matchingSourceAggregate.ContainsLegalText ?? false,
                            ReasonPerspective.View,
                            out percentageLikeness,
                            out differenceReasons);
                        
                        view.Differences = differenceReasons;
                        view.PercentageSimilarity = percentageLikeness;

                        if (view.SourceLicenceNumber != sourceLicence.LicenceNumber?.Value)
                        {
                            view.IsAsIssued = null;
                        }
                    }
                }
            }

            var newAggregates = sourceLicence.AbstractionLimits.Aggregates?
                .Where(agg => replacementAggregates.All(rep => 
                    rep.Previous.Id != agg.Id && rep.New.Id != agg.Id))
                .ToList();
            
            newAggregates?.AddRange(replacementAggregates.Select(rep => rep.New));
            sourceLicence.AbstractionLimits.Aggregates = newAggregates?.ToArray();
        }
    }
}
