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

    public static void AssertNoMultipleLevelViews(IEnumerable<Licence> licences)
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
                        throw new Exception("Multi level view detected");
                    }
                }
            }
        }
    }

    public static void AssertNoMultipleLevelViews(IEnumerable<LicenceSet> licenceSets)
    {
        foreach (var licenceSet in licenceSets)
        {
            AssertNoMultipleLevelViews(licenceSet.Licences);
            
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
