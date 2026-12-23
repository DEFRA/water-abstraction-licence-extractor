using WALE.ProcessFile.Core.Enums;
using WRADI.Core.AbstractionLicence.Enums;
using WRADI.Core.AbstractionLicence.Models;

namespace WRADI.DocumentType.AbstractionLicence.Helpers;

/// <summary>
/// Guards that throw rather than return, so a violation fails the file.
/// </summary>
public static class AggregateAssertions
{
    public static void AssertNoDuplicateAggregates(IEnumerable<Licence> licences)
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
                .GroupBy(v => v.Id)
                .Where(v => v.Count() > 1)
                .ToList();
            
            if (groupedAggregates.Any())
            {
                throw new Exception($"Grouped aggregates found for {licence.LicenceNumber?.Value}");
            }
        }
    }

    public static void AssertNoDuplicateViews(IEnumerable<Licence> licences)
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
                
                var groupedViews = aggregate.OtherLicenceViews
                    .GroupBy(v => v.Id)
                    .Where(v => v.Count() > 1)
                    .ToList();

                if (groupedViews.Any())
                {
                    throw new Exception($"Grouped views found in {aggregate.Id}");
                }
            }
        }
    }

    public static void AssertNoSharedAggregateInstances(List<Licence> licences)
    {
        foreach (var licence in licences)
        {
            if (licence.AbstractionLimits.Aggregates == null)
            {
                continue;
            }

            foreach (var aggregate in licence.AbstractionLimits.Aggregates)
            {
                var otherLicences = licences
                    .Where(linqLicence => linqLicence.LicenceNumber?.Value != licence.LicenceNumber?.Value)
                    .ToList();
                
                var match = FindAggregateInstanceId(otherLicences, aggregate.InstanceId);

                if (match.LicenceNumber != null)
                {
                    throw new Exception($"Shared aggregate instance found in licence {match.LicenceNumber}. " +
                        $"Clone() command is missing somewhere");
                }
            }
        }
    }
    
    public static void AssertNoMultipleLevelViews(List<Licence> licences)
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

                foreach (var view in aggregate.OtherLicenceViews)
                {
                    if (view.OtherLicenceViews == null)
                    {
                        continue;
                    }

                    if (view.OtherLicenceViews.Length >= 1)
                    {
                        throw new Exception($"OtherLicenceView contains child OtherLicenceViews. " +
                            $"Detected in view {view.Id} of aggregate {aggregate.Id} in licence {licence.Id}");
                    }
                }
            }
        }
    }

    private static (string? LicenceNumber, string? AggregateId) FindAggregateInstanceId(
        IEnumerable<Licence> licences,
        Guid instanceId)
    {
        foreach (var licence in licences)
        {
            if (licence.AbstractionLimits.Aggregates == null)
            {
                continue;
            }

            foreach (var aggregate in licence.AbstractionLimits.Aggregates)
            {
                if (aggregate.InstanceId == instanceId)
                {
                    return (licence.LicenceNumber?.Value, aggregate.Id);
                }

                if (aggregate.IssuedDocumentView?.InstanceId == instanceId)
                {
                    return (licence.LicenceNumber?.Value, aggregate.Id);
                }

                if (aggregate.OtherLicenceViews != null)
                {
                    foreach (var view in aggregate.OtherLicenceViews!)
                    {
                        if (view.InstanceId == instanceId)
                        {
                            return (licence.LicenceNumber?.Value, aggregate.Id);
                        }
                    }
                }
            }
        }

        return (null, null);
    }

    public static void AssertNoMultipleLevelViews(IEnumerable<LicenceSet> licenceSets)
    {
        foreach (var licenceSet in licenceSets)
        {
            AssertNoMultipleLevelViews(licenceSet.Licences.ToList());
            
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

                foreach (var view in aggregate.OtherLicenceViews)
                {
                    if (view.OtherLicenceViews == null)
                    {
                        continue;
                    }

                    if (view.OtherLicenceViews.Length >= 1)
                    {
                        throw new Exception("Multi level view detected");
                    }
                }
            }
        }
    }
}
