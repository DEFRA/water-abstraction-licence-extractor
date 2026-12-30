using WALE.ProcessFile.Core.Enums;
using WRADI.Core.AbstractionLicence.Enums;
using WRADI.Core.AbstractionLicence.Models;
using WRADI.DocumentType.AbstractionLicence.Models;

namespace WRADI.DocumentType.AbstractionLicence.Helpers;

public static class LicenceSetHelper
{
    public static void AddMissingLicencesReferencedInLicenceSetAggregates(
        LicenceSet licenceSet,
        IList<Licence> licences)
    {
        var originalLicenceSetId = licenceSet.LicenceSetId;
        
        var initialAggregateSets = licenceSet.AggregateSets!;
        var allAggregateSets = initialAggregateSets.ToList();

        foreach (var aggregateSet in initialAggregateSets)
        {
            if (aggregateSet.IssuedDocumentView != null)
            {
                allAggregateSets.Add(aggregateSet.IssuedDocumentView);
            }

            if (aggregateSet.OtherLicenceViews != null)
            {
                allAggregateSets.AddRange(aggregateSet.OtherLicenceViews!);
            }
        }

        allAggregateSets = allAggregateSets
            .GroupBy(aggregateSet => aggregateSet.Id)
            .Select(grp => grp.First())
            .ToList();
        
        var licenceSetMissingLicences = allAggregateSets
            .SelectMany(agg =>
            {
                var licenceNumbers = new List<string> { agg.SourceLicenceNumber! };
                licenceNumbers.AddRange(agg.LinkedLicences ?? []);

                return licenceNumbers;
            })
            .Where(licenceNumber => licenceSet.Licences
                .All(lsLicence => lsLicence.LicenceNumber?.Value != licenceNumber))
            .GroupBy(licenceNumber => licenceNumber)
            .Select(grp => grp.First())
            .ToList();

        if (licenceSetMissingLicences.Count == 0)
        {
            return;
        }
        
        var newLicenceSetLicences = licenceSet.Licences.ToList();

        foreach (var licenceSetMissingLicence in licenceSetMissingLicences)
        {
            var missingLicence = licences
                .FirstOrDefault(al => al.LicenceNumber?.Value == licenceSetMissingLicence);

            if (missingLicence == null)
            {
                continue;
            }
                                
            newLicenceSetLicences.Add(missingLicence);
        }
        
        licenceSet.Licences = newLicenceSetLicences.ToArray();
        var updatedLicenceSetId = licenceSet.LicenceSetId;

        if (licenceSet.AggregateSets != null)
        {
            foreach (var aggregateSet in licenceSet.AggregateSets)
            {
                if (aggregateSet.LicenceSetId == originalLicenceSetId)
                {
                    aggregateSet.LicenceSetId =  updatedLicenceSetId;
                }
            }
        }

        foreach (var licence in newLicenceSetLicences)
        {
            if (licence.AbstractionLimits.Aggregates == null)
            {
                continue;
            }
            
            foreach (var aggregate in licence.AbstractionLimits.Aggregates!)
            {
                if (aggregate.PrimaryType != PrimaryType.LicenceToLicence)
                {
                    continue;
                }
                
                if (AreLicenceSetsSimilarEnoughToGroup(
                    aggregate.LicenceSetId!,
                    originalLicenceSetId,
                    aggregate.ContainsLegalText ?? false,
                    out _,
                    out _))
                {
                    aggregate.LicenceSetId = updatedLicenceSetId;
                }
            }
        }
    }
    
    public static List<LicenceSet> WithRedundantSingleSetsRemoved(
        List<LicenceSet> licenceSets,
        string? keepSingleSetForLicenceNumber)
    {
        var allNoneSingleSets = licenceSets
            .Where(licenceSet => licenceSet.LicenceSetType != LicenceSetType.SingleLicenceOnly)
            .ToList();

        if (allNoneSingleSets.Count == 0)
        {
            return licenceSets;
        }

        if (keepSingleSetForLicenceNumber == null)
        {
            return allNoneSingleSets;
        }

        var licenceNumbersInGroupedSets = allNoneSingleSets
            .SelectMany(licenceSet => licenceSet.Licences)
            .Select(licence => licence.LicenceNumber?.Value)
            .ToHashSet();

        // A document describing other licences' shared limits produces a grouped set it is not
        // itself a member of; without this its own licence ends up in no set and is never saved.
        return licenceSets
            .Where(licenceSet => licenceSet.LicenceSetType != LicenceSetType.SingleLicenceOnly
                                 || (licenceSet.Licences.Any(licence =>
                                         licence.LicenceNumber?.Value == keepSingleSetForLicenceNumber)
                                     && !licenceNumbersInGroupedSets.Contains(keepSingleSetForLicenceNumber)))
            .ToList();
    }

    public static List<LicenceSet> AsDistinctLicenceSets(List<IReadOnlyList<LicenceSet>> licenceSetGroups)
    {
        var returnList = new List<LicenceSet>();

        foreach (var licenceSetGroup in licenceSetGroups)
        {
            foreach (var licenceSet in licenceSetGroup)
            {
                if (returnList.Any(dls => dls.LicenceSetId == licenceSet.LicenceSetId))
                {
                    continue;
                }

                returnList.Add(licenceSet);
            }
        }

        return returnList;
    }

    public static List<LicenceSet> PreferEncompassingLicenceSets(List<LicenceSet> licenceSets)
    {
        var returnLicenceSets = new List<LicenceSet>();

        var licenceSetsGroupedByType = licenceSets
            .GroupBy(ls => ls.LicenceSetType);

        foreach (var licenceSetsByType in licenceSetsGroupedByType)
        {
            var licenceSetType = licenceSetsByType.Key;

            if (licenceSetType != LicenceSetType.LicencesGroupedByAbstractionLimits
                && licenceSetType != LicenceSetType.LicencesGroupedByLineage)
            {
                returnLicenceSets.AddRange(licenceSetsByType);
                continue;
            }
            
            var licenceSetsByTypeList = licenceSetsByType.ToList();
         
            foreach (var licenceSet in licenceSetsByType)
            {
                var (hasLargerEncompassingSet, _) = EncompassingLicenceSetExists(
                    licenceSetsByTypeList,
                    licenceSet.Licences.Select(l => l.LicenceNumber?.Value).ToArray()!);

                var encompassesOtherSet = EncompassesAnotherLicenceSet(
                    licenceSetsByTypeList,
                    licenceSet);

                if (encompassesOtherSet)
                {
                    foreach (var licence in licenceSet.Licences)
                    {
                        licence.LicenceSets = licence.LicenceSets
                            .Where(ls => ls.LicenceSetId == licenceSet.LicenceSetId
                                || ls.LicenceSetType != licenceSetType)
                            .ToArray();
                    }
                }
            
                if (hasLargerEncompassingSet)
                {
                    foreach (var licence in licenceSet.Licences)
                    {
                        licence.LicenceSets = licence.LicenceSets
                            .Where(ls => ls.LicenceSetId != licenceSet.LicenceSetId)
                            .ToArray();
                    }
                    
                    continue;
                }
            
                returnLicenceSets.Add(licenceSet);
            }
        }
        
        return returnLicenceSets;
    }

    private static (bool Exists, string? SetId) EncompassingLicenceSetExists(
        List<LicenceSet> lineageLicenceSets,
        string[] mustContainLicenceNumbers)
    {
        string? matchId = null;
        
        var exists = lineageLicenceSets.Any(ls =>
        {
            var biggerGroup = ls.Licences.Length > mustContainLicenceNumbers.Length;

            if (!biggerGroup)
            {
                return false;
            }

            foreach (var mustContainLicenceNumber in mustContainLicenceNumbers)
            {
                if (ls.Licences.All(l => l.LicenceNumber?.Value != mustContainLicenceNumber))
                {
                    return false;
                }
            }

            matchId = ls.LicenceSetId;
            return true;
        });

        return (exists, matchId);
    }

    private static bool EncompassesAnotherLicenceSet(
        List<LicenceSet> lineageLicenceSets,
        LicenceSet licenceSet)
    {
        var encompassesAny = lineageLicenceSets.Any(ls =>
        {
            var (exists, setId) = EncompassingLicenceSetExists(
                lineageLicenceSets,
                ls.Licences.Select(l => l.LicenceNumber?.Value).ToArray()!);

            return exists && setId == licenceSet.LicenceSetId;
        });

        return encompassesAny;
    }
    
    private static bool AreLicenceSetsSimilarEnoughToGroup(
        string sourceLicenceSetId,
        string otherLicenceSetId,
        bool containsLegalText,
        out int? percentageLikeness,
        out LicenceSetDifference[] reasons)
    {
        (percentageLikeness, reasons) = CalculateLicenceSetSimilarity(
            sourceLicenceSetId,
            otherLicenceSetId,
            containsLegalText);

        const int similarCutoff = 90;
        return percentageLikeness >= similarCutoff;
    }
    
    public static bool AreLicenceSetsSimilarEnoughToGroup(
        LicenceSet sourceLicenceSet,
        LicenceSet otherLicenceSet,
        bool containsLegalText,
        out int? percentageLikeness,
        out LicenceSetDifference[] reasons)
    {
        (percentageLikeness, reasons) = CalculateLicenceSetSimilarity(
            sourceLicenceSet,
            otherLicenceSet,
            containsLegalText);
        
        const int similarCutoff = 90;
        
        return percentageLikeness >= similarCutoff;
    }

    private static bool AreLicenceNumbersEssentiallyEqual(string licence1, string licence2, bool containsLegalText)
    {
        if (!containsLegalText)
        {
            return licence1 == licence2;
        }
        
        return LicenceNumberWithoutRPart(licence1) == LicenceNumberWithoutRPart(licence2); 
    }
    
    private static bool AreLicenceNumbersEssentiallyEqual(Licence licence1, Licence licence2, bool containsLegalText)
    {
        if (licence1.LicenceVersion.History == null || licence2.LicenceVersion.History == null)
        {
            if (!containsLegalText)
            {
                return licence1.LicenceNumber?.Value == licence2.LicenceNumber?.Value;
            }
            
            return LicenceNumberWithoutRPart(licence1.LicenceNumber?.Value)
                == LicenceNumberWithoutRPart(licence2.LicenceNumber?.Value);
        }
        
        // TODO should check history part here

        if (!containsLegalText)
        {
            return licence1.LicenceNumber?.Value == licence2.LicenceNumber?.Value;
        }

        return LicenceNumberWithoutRPart(licence1.LicenceNumber?.Value)
            == LicenceNumberWithoutRPart(licence2.LicenceNumber?.Value);
    }

    private static string? LicenceNumberWithoutRPart(string? licenceNumber)
    {
        if (string.IsNullOrEmpty(licenceNumber))
        {
            return licenceNumber;
        }
        
        var parts = licenceNumber.Split("/R");
        return parts[0];
    }

    private static (int PercentageLikeness, LicenceSetDifference[] Reasons) CalculateLicenceSetSimilarity(
        string sourceLicenceSetId,
        string otherLicenceSetId,
        bool containsLegalText)
    {
        var sourceLicenceNumbers = sourceLicenceSetId[3..].Split("-");
        var otherLicenceNumbers = otherLicenceSetId[3..].Split("-");
        
        var additional = sourceLicenceNumbers
            .Where(ln => otherLicenceNumbers.Any(oln => AreLicenceNumbersEssentiallyEqual(ln, oln, containsLegalText)) == false)
            .ToList();

        var missing = otherLicenceNumbers
            .Where(ln => sourceLicenceNumbers.Any(sln => AreLicenceNumbersEssentiallyEqual(ln, sln, containsLegalText)) == false)
            .ToList();

        if (sourceLicenceNumbers.Length == 1 && additional.Count == 1 && missing.Count == 1)
        {
            return (0, [
                LicenceSetDifference.Create(
                    LicenceSetDifferenceReasonName.TotallyDifferent,
                     "{0} is totally different to {1}",
                    sourceLicenceSetId,
                    otherLicenceSetId)]
                );
        }
        
        var reasons = new List<(LicenceSetDifference Reason, int Instances)>();
        
        if (additional.Count > 0)
        {
            var additionalStr = string.Join(", ", additional);
            var isMultiple = additional.Count != 1;

            reasons.Add((LicenceSetDifference.Create(
                LicenceSetDifferenceReasonName.AdditionalLicences,
                isMultiple
                    ? $"There are {additional.Count} additional licences ({additionalStr}) in {{0}} than in {{1}}"
                    : $"There is {additional.Count} additional licence ({additionalStr}) in {{0}} than in {{1}}",
                sourceLicenceSetId,
                otherLicenceSetId),
                additional.Count));
        }

        if (missing.Count > 0)
        {
            var missingStr = string.Join(", ", missing);
            var isMultiple = missing.Count != 1;

            reasons.Add((LicenceSetDifference.Create(
                LicenceSetDifferenceReasonName.MissingLicences,
                isMultiple
                    ? $"{{0}} is missing {missing.Count} licences ({missingStr}) that are in {{1}}"
                    : $"{{0}} is missing {missing.Count} licence ({missingStr}) that is in {1}",
                sourceLicenceSetId,
                otherLicenceSetId),
                missing.Count));
        }
        
        var percentageLikeness = 100;
        
        foreach (var reason in reasons)
        {
            percentageLikeness -= reason.Reason.Name switch
            {
                LicenceSetDifferenceReasonName.MissingLicences
                    or LicenceSetDifferenceReasonName.AdditionalLicences => 5 * reason.Instances,
                _ => throw new Exception($"Unknown aggregate type: {reason}")
            };
        }
        
        var uniqueReasons = reasons
            .GroupBy(reason => reason.Reason.Name)
            .Select(group => group.First().Reason)
            .ToArray();
        
        return (percentageLikeness, uniqueReasons);
    }

    private static (int PercentageLikeness, LicenceSetDifference[] Reasons) CalculateLicenceSetSimilarity(
        LicenceSet sourceLicenceSet,
        LicenceSet otherLicenceSet,
        bool containsLegalText)
    {
        // TODO stuff with contains legal text
        
        if (sourceLicenceSet.LicenceSetType != otherLicenceSet.LicenceSetType)
        {
            return (0, [
                LicenceSetDifference.Create(
                    LicenceSetDifferenceReasonName.DifferentTypes,
                    $"{{0}} is {sourceLicenceSet.LicenceSetType}, where as "
                       + $"{{1}} is {otherLicenceSet.LicenceSetType}", sourceLicenceSet, otherLicenceSet)]);
        }
        
        if (sourceLicenceSet.LicenceSetId == otherLicenceSet.LicenceSetId)
        {
            return (100, []);
        }
        
        var additional = sourceLicenceSet.Licences
            .Where(ll => otherLicenceSet.Licences.Any(oll =>
                AreLicenceNumbersEssentiallyEqual(oll, ll, containsLegalText)) == false)
            .Select(ll => ll.LicenceNumber?.Value)
            .ToList();

        var missing = otherLicenceSet.Licences
            .Where(ll => sourceLicenceSet.Licences.Any(sll =>
                AreLicenceNumbersEssentiallyEqual(sll, ll, containsLegalText)) == false)
            .Select(ll => ll.LicenceNumber?.Value)
            .ToList();

        if (sourceLicenceSet.Licences.Length == 1 && additional.Count == 1 && missing.Count == 1)
        {
            return (0, [
                LicenceSetDifference.Create(
                     LicenceSetDifferenceReasonName.TotallyDifferent,
                     "{0} is totally different to {1}",
                     sourceLicenceSet,
                     otherLicenceSet)]
                );
        }
        
        var reasons = new List<(LicenceSetDifference Reason, int Instances)>();
        
        if (additional.Count > 0)
        {
            var additionalStr = string.Join(", ", additional);
            var isMultiple = additional.Count != 1;

            reasons.Add((LicenceSetDifference.Create(
                LicenceSetDifferenceReasonName.AdditionalLicences,
                isMultiple
                    ? $"There are {additional.Count} additional licences ({additionalStr}) in {{0}} than in {{1}}"
                    : $"There is {additional.Count} additional licence ({additionalStr}) in {{0}} than in {{1}}",
                sourceLicenceSet,
                otherLicenceSet),
                additional.Count));
        }

        if (missing.Count > 0)
        {
            var missingStr = string.Join(", ", missing);
            var isMultiple = missing.Count != 1;

            reasons.Add((LicenceSetDifference.Create(
                LicenceSetDifferenceReasonName.MissingLicences,
                isMultiple
                    ? $"{{0}} is missing {missing.Count} licences ({missingStr}) that are in {{1}}"
                    : $"{{0}} is missing {missing.Count} licence ({missingStr}) that is in {1}",
                sourceLicenceSet,
                otherLicenceSet),
                missing.Count));
        }
        
        var percentageLikeness = 100;
        
        foreach (var reason in reasons)
        {
            percentageLikeness -= reason.Reason.Name switch
            {
                LicenceSetDifferenceReasonName.MissingLicences
                    or LicenceSetDifferenceReasonName.AdditionalLicences => 5 * reason.Instances,
                _ => throw new Exception($"Unknown aggregate type: {reason}")
            };
        }
        
        var uniqueReasons = reasons
            .GroupBy(reason => reason.Reason.Name)
            .Select(group => group.First().Reason)
            .ToArray();
        
        return (percentageLikeness, uniqueReasons);
    }
    
    public static LicenceSet? CreateLicenceSet(
        Aggregate[] aggregates,
        Licence licence,
        LicenceSetType licenceSetType,
        bool includeLinkedLicences,
        List<Licence> allLicences)
    {
        List<Licence> licencesReferencedInLimits;

        if (includeLinkedLicences)
        {
            if (aggregates.Length > 1)
            {
                throw new Exception("When including linked licences, there shouldn't be more then one linked licence");
            }
            
            licencesReferencedInLimits = aggregates
                .SelectMany(agg => agg.LinkedLicences!)
                .Select(ln => allLicences.FirstOrDefault(l => l.LicenceNumber?.Value == ln))
                .Where(ln => ln != null)
                .Select(ln => ln!)
                .ToList();

            if (licencesReferencedInLimits.Count == 0)
            {
                return null;
            }

            licencesReferencedInLimits.Insert(0, licence);

            // De-dupe, preferring full scrapes
            licencesReferencedInLimits = licencesReferencedInLimits
                .GroupBy(l => l.LicenceNumber?.Value)
                .Select(grp => grp.OrderBy(l => l.Status == ScrapeStatus.Ok ? 0 : 1).First())
                .ToList();

            LinkedLicenceAssertions.AssertNoDuplicateLicences(licencesReferencedInLimits);
        }
        else
        {
            licencesReferencedInLimits = [licence];
        }

        aggregates = aggregates.Select(x => x.Clone()).ToArray(); // Deep copy
        
        foreach (var aggregate in aggregates)
        {
            // Can't be as issued in a licence set
            aggregate.IsAsIssued = null;
        }
        
        return new LicenceSet
        {
            LicenceSetType = licenceSetType,
            Licences = licencesReferencedInLimits.ToArray(),
            AggregateSets = aggregates
        };
    }

    public static List<LicenceSet> RemoveSingleLicenceSetsWhenOtherLicenceSetsArePresent(
        IEnumerable<LicenceSet> licenceSets,
        bool applyToLicences,
        bool applyToLicenceSets,
        string? keepSingleSetForLicenceNumber = null)
    {
        var licenceSetsList = licenceSets.ToList();

        if (applyToLicences)
        {
            foreach (var licenceSet in licenceSetsList)
            {
                foreach (var licence in licenceSet.Licences)
                {
                    var licenceNoneSingleSets = licence.LicenceSets
                        .Where(ls => ls.LicenceSetType != LicenceSetType.SingleLicenceOnly)
                        .ToArray();

                    if (licenceNoneSingleSets.Length >= 1)
                    {
                        licence.LicenceSets = licenceNoneSingleSets;
                    }
                }
            }
        }

        if (!applyToLicenceSets)
        {
            return licenceSetsList;
        }

        return WithRedundantSingleSetsRemoved(
            licenceSetsList,
            keepSingleSetForLicenceNumber);
    }
}