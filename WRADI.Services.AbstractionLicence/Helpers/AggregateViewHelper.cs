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

            if (!(view.OtherLicenceViews?.Length > 0))
            {
                continue;
            }

            var uniqueViews = view.OtherLicenceViews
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
        Aggregate toAggregate)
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
                
                newAggregates.Add(toAggregate);
            }

            licence.AbstractionLimits.Aggregates = newAggregates.ToArray();
        }
    }

    public static void AddViewsToLicenceAggregates(List<Licence> allLicences)
    {
        foreach (var sourceLicence in allLicences)
        {
            var sourceAggregates = sourceLicence.AbstractionLimits.Aggregates;
            if (sourceAggregates == null || sourceAggregates.Length == 0)
            {
                continue;
            }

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
                    
                    var matchingSourceAggregate = sourceAggregates
                        .FirstOrDefault(sourceAggregate => AggregateHelper.AreAggregatesSimilarEnoughToGroup(
                            sourceAggregate,
                            otherAggregate,
                            ReasonPerspective.Aggregate,
                            out percentageLikeness,
                            out _));

                    if (matchingSourceAggregate == null)
                    {
                        continue;
                    }
                    
                    if (matchingSourceAggregate.OtherLicenceViews?.Any(
                        v => v.Id == otherAggregate.Id) == true)
                    {
                        continue;
                    }

                    var views = new List<AggregateView>();

                    if (matchingSourceAggregate.OtherLicenceViews != null)
                    {
                        views.AddRange(matchingSourceAggregate.OtherLicenceViews);
                    }
                    
                    views.Add(AggregateView.FromAggregate(
                        otherAggregate,
                        [new AggregateDifferenceReason()],
                        percentageLikeness));

                    views = SquashTwoLevelViews(views)
                        .Where(v => v.Id != matchingSourceAggregate.Id)
                        .ToList();
                    
                    // Decouple instances of the views
                    matchingSourceAggregate.OtherLicenceViews = views.Count >= 1 ? views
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
                            ReasonPerspective.View,
                            out percentageLikeness,
                            out var differenceReasons);
                        
                        view.DifferenceReasons = differenceReasons;
                        view.PercentageSimilarity = percentageLikeness;

                        if (view.SourceLicenceNumber != sourceLicence.LicenceNumber?.Value)
                        {
                            view.IsAsIssued = null;
                        }
                    }
                }
            }
        }
    }
}
