using System.Diagnostics;
using System.Text.Json;
using WALE.ProcessFile.Core.Enums;
using WALE.ProcessFile.Core.Helpers;
using WALE.ProcessFile.Core.Models;
using WRADI.Core.AbstractionLicence.Enums;
using WRADI.Core.AbstractionLicence.Helpers;
using WRADI.Core.AbstractionLicence.Interfaces;
using WRADI.Core.AbstractionLicence.Models;

namespace WRADI.DocumentType.AbstractionLicence.Helpers;

public static class SharedHelper
{
    /// <summary>
    /// (everything before first underscore)
    /// </summary>
    /// <param name="filename"></param>
    /// <returns></returns>
    public static string? ExtractPermitNumberFromFilename(string filename)
    {
        if (string.IsNullOrEmpty(filename))
        {
            return null;
        }

        // Remove file extension first
        var nameWithoutExtension = Path.GetFileNameWithoutExtension(filename);

        // Find first underscore and extract everything before it
        var underscoreIndex = nameWithoutExtension.IndexOf('_');

        if (underscoreIndex > 0)
        {
            return nameWithoutExtension[..underscoreIndex].Replace(" ", string.Empty);
        }

        // If no underscore found, return the whole filename without extension
        return nameWithoutExtension.Replace(" ", string.Empty);
    }
    
    public static async Task<NaldDataCollection> GetNaldDataAsync(
        short? regionCode,
        IAbstractionLicenceCacheService cacheService)
    {
        var dtStart = DateTime.Now;
        ConsoleHelper.WriteLine($"INFO - {nameof(SharedHelper)} - Started getting NALD data");
        
        const int take = 10_000;
        var allNaldData = new NaldDataCollection
        {
            AbstractionAndImpoundmentLicences = [],
            AbstractionLicencePoints = [],
            AbstractionLicencePurposes = [],
            AbstractionLicenceQuantities = [],
            AbstractionLicences = [],
            AbstractionLicenceVersions = []
        };

        var allNaldDataPartial = new NaldDataCollection();
        var loopIdx = 0;

        while (loopIdx == 0
               || allNaldDataPartial.AbstractionAndImpoundmentLicences!.Count == take
               || allNaldDataPartial.AbstractionLicencePoints!.Count == take
               || allNaldDataPartial.AbstractionLicencePurposes!.Count == take
               || allNaldDataPartial.AbstractionLicenceQuantities!.Count == take
               || allNaldDataPartial.AbstractionLicences!.Count == take
               || allNaldDataPartial.AbstractionLicenceVersions!.Count == take)
        {
            var skip = take * loopIdx++;
                
            allNaldDataPartial = await cacheService.GetNaldDataAsync(regionCode, false, skip, take);
            allNaldData.AbstractionAndImpoundmentLicences!.AddRange(allNaldDataPartial.AbstractionAndImpoundmentLicences!);
            allNaldData.AbstractionLicencePoints!.AddRange(allNaldDataPartial.AbstractionLicencePoints!);
            allNaldData.AbstractionLicencePurposes!.AddRange(allNaldDataPartial.AbstractionLicencePurposes!);
            allNaldData.AbstractionLicenceQuantities!.AddRange(allNaldDataPartial.AbstractionLicenceQuantities!);
            allNaldData.AbstractionLicences!.AddRange(allNaldDataPartial.AbstractionLicences!);
            allNaldData.AbstractionLicenceVersions!.AddRange(allNaldDataPartial.AbstractionLicenceVersions!);
        }
        
        var saveDuration = (DateTime.Now - dtStart).TotalMilliseconds;
        ConsoleHelper.WriteLine($"INFO - {nameof(SharedHelper)} - Finished getting NALD data in {saveDuration}ms");
        
        return allNaldData;
    }

    /// <summary>
    /// Saves the licences in the groups, then the licence sets those licences reference.
    /// </summary>
    /// <param name="licenceSetGroups"></param>
    /// <param name="allLicenceSets"></param>
    /// <param name="outputService"></param>
    /// <param name="processRunId"></param>
    /// <param name="runHasNoSavedLicences">
    /// Only true where this process alone saves to the run and has not saved any licences yet, as it skips checking
    /// for licences that are already there
    /// </param>
    public static async Task UpdateAndSaveLicenceSetsAsync(
        List<IReadOnlyList<LicenceSet>> licenceSetGroups,
        List<LicenceSet> allLicenceSets,
        IAbstractionLicenceOutputService outputService,
        int processRunId,
        bool runHasNoSavedLicences = false)
    {
        const string loggingPrefix = $"{nameof(SharedHelper)} - {nameof(UpdateAndSaveLicenceSetsAsync)}";

        ConsoleHelper.WriteLine($"INFO - {loggingPrefix} " +
            $"started for {licenceSetGroups.Count} licence set groups at {DateTime.Now:yyyy-MM-dd HH:mm:ss}");

        if (licenceSetGroups.Any(licenceSetGroup => licenceSetGroup.Count == 0))
        {
            // This should be impossible
            ConsoleHelper.WriteLine($"WARNING - {loggingPrefix} - Empty licence set group found");
        }

        // A licence is in every set it belongs to, but only needs saving once
        var licences = licenceSetGroups
            .SelectMany(licenceSetGroup => licenceSetGroup)
            .SelectMany(licenceSet => licenceSet.Licences)
            .Distinct()
            .ToList();

        var stopwatch = Stopwatch.StartNew();
        
        // Before the sets, so that the sets can be saved with the ids of their licences
        await SaveLicencesAsync(licences, outputService, processRunId, runHasNoSavedLicences);

        ConsoleHelper.WriteLine($"INFO - {loggingPrefix} - Saved {licences.Count} licences " +
            $"in {stopwatch.ElapsedMilliseconds}ms");

        stopwatch.Restart();

        var referencedLicenceSetIds = licences
            .SelectMany(licence => licence.LicenceSets)
            .Select(reference => reference.LicenceSetId)
            .ToHashSet();

        var licenceSetsToSave = allLicenceSets
            .DistinctBy(licenceSet => licenceSet.LicenceSetId)
            .Where(licenceSet => referencedLicenceSetIds.Contains(licenceSet.LicenceSetId))
            .ToList();

        await outputService.SaveLicenceSetsAsync(licenceSetsToSave, processRunId);

        ConsoleHelper.WriteLine($"INFO - {loggingPrefix} - Saved {licenceSetsToSave.Count} licence sets " +
            $"in {stopwatch.ElapsedMilliseconds}ms");

        var allLicences = allLicenceSets
            .SelectMany(l => l.Licences)
            .ToList();
        
        AggregateHelper.SetDiscrepancyInfo(allLicenceSets, allLicences);
    }

    private static async Task SaveLicencesAsync(
        List<Licence> licences,
        IAbstractionLicenceOutputService outputService,
        int processRunId,
        bool runHasNoSavedLicences)
    {
        // Grouped, as the same licence can be there as a shell (from being in a set) as well as scraped,
        // and two saves of one licence number at the same time would each add a row
        var licencesByNumber = licences
            .Where(licence => !string.IsNullOrEmpty(licence.LicenceNumber?.Value))
            .GroupBy(licence => licence.LicenceNumber!.Value!)
            .Select(group => group.ToList())
            .ToList();

        const int maxConcurrentLicenceSaves = 8;
        
        if (runHasNoSavedLicences)
        {
            // All at once, as the output service splits them into batches and limits how many it sends together
            var licenceIds = await outputService.SaveLicencesAsync(
                licencesByNumber.Select(PreferScraped).ToList(),
                processRunId);

            foreach (var (sameLicences, licenceId) in licencesByNumber.Zip(licenceIds))
            {
                SetLicenceId(sameLicences, licenceId);
            }
        }
        else
        {
            await Parallel.ForEachAsync(
                licencesByNumber,
                new ParallelOptions { MaxDegreeOfParallelism = maxConcurrentLicenceSaves },
                async (sameLicences, _) =>
                {
                    var existingLicence = await outputService.GetLicenceAsync(
                        sameLicences[0].LicenceNumber!.Value!,
                        processRunId);

                    await SaveOrUpdateLicenceAsync(sameLicences, existingLicence, outputService, processRunId);
                });
        }

        // After those with a number, as they can be for the same file. Rare, so not worth doing in parallel.
        foreach (var licence in licences.Where(licence => string.IsNullOrEmpty(licence.LicenceNumber?.Value)))
        {
            Licence? existingLicence = null;

            if (licence.DmsFileId.HasValue)
            {
                ConsoleHelper.WriteLine($"INFO - {nameof(SharedHelper)} - {nameof(SaveLicencesAsync)} - " +
                    $"No licence number, looking up by fileid ({licence.DmsFileId})");

                existingLicence = await outputService.GetLicenceAsync(licence.DmsFileId.Value, processRunId);
            }

            await SaveOrUpdateLicenceAsync([licence], existingLicence, outputService, processRunId);
        }
    }

    private static async Task SaveOrUpdateLicenceAsync(
        List<Licence> sameLicences,
        Licence? existingLicence,
        IAbstractionLicenceOutputService outputService,
        int processRunId)
    {
        var licence = PreferScraped(sameLicences);

        if (existingLicence?.NoneSchemaData.TryGetValue("licenceId", out var existingId) != true || existingId == null)
        {
            if (existingLicence != null)
            {
                ConsoleHelper.WriteLine($"WARNING - {nameof(SharedHelper)} - {nameof(SaveOrUpdateLicenceAsync)} - " +
                    "Licence exists but doesnt have the none schema data set");
            }

            SetLicenceId(sameLicences, await outputService.SaveLicenceAsync(licence, processRunId));
            return;
        }

        var existingLicenceId = GetInt32(existingId);
        
        var existingIsCompletedScrape = existingLicence.ProcessRunId != null
            && existingLicence.Status == ScrapeStatus.Ok;

        if (licence.Status == ScrapeStatus.Ok && !existingIsCompletedScrape)
        {
            await outputService.UpdateLicenceAsync(licence, existingLicenceId, processRunId);
        }

        SetLicenceId(sameLicences, existingLicenceId);
    }

    /// <summary>
    /// Saves the licence of a file that was skipped. Another licence may already have saved a row for it by linking
    /// to it, which is given the file's details but keeps its links and sets. A scraped row is left alone.
    /// </summary>
    public static async Task SaveSkippedLicenceAsync(
        Licence licence,
        IAbstractionLicenceOutputService outputService,
        int processRunId)
    {
        var licenceNumber = licence.LicenceNumber?.Value;

        if (string.IsNullOrEmpty(licenceNumber))
        {
            ConsoleHelper.WriteLine($"WARNING - {nameof(SharedHelper)} - {nameof(SaveSkippedLicenceAsync)} - " +
                $"No licence number for skipped file {licence.DmsFileId}, not saving a licence");
            return;
        }

        var existingLicence = await outputService.GetLicenceAsync(licenceNumber, processRunId);

        if (existingLicence == null)
        {
            await outputService.SaveLicenceAsync(licence, processRunId);
            return;
        }

        if (existingLicence.Status == ScrapeStatus.Ok)
        {
            return;
        }

        licence.LicenceSets = existingLicence.LicenceSets;
        licence.LinkedLicences = existingLicence.LinkedLicences;

        await outputService.UpdateLicenceAsync(licence, existingLicence.LicenceId, processRunId);
    }

    private static Licence PreferScraped(List<Licence> sameLicences) =>
        sameLicences.FirstOrDefault(licence => licence.Status == ScrapeStatus.Ok) ?? sameLicences[0];

    /// <summary>
    /// Only once the licence is saved, as the id isn't part of the stored licence
    /// </summary>
    private static void SetLicenceId(List<Licence> sameLicences, int licenceId)
    {
        foreach (var licence in sameLicences)
        {
            licence.NoneSchemaData["licenceId"] = licenceId;
        }
    }

    /// <summary>
    /// A run that saves as it goes has already stored the sets that were later merged, and stored their licences
    /// referencing them. Swaps those sets for the merged ones, and saves the licences as the merge left them.
    /// </summary>
    /// <param name="savedLicenceSets">The sets as loaded, before they were merged</param>
    /// <param name="allLicenceSets">The sets after merging</param>
    /// <param name="outputService"></param>
    /// <param name="processRunId"></param>
    public static async Task ReplaceOverridenLicenceSetsAsync(
        IReadOnlyCollection<LicenceSet> savedLicenceSets,
        IReadOnlyCollection<LicenceSet> allLicenceSets,
        IAbstractionLicenceOutputService outputService,
        int processRunId)
    {
        // By instance, as a merged set can have the same id as one of the sets that went into it
        var mergedLicenceSets = allLicenceSets
            .Where(ls => IsLimitsSet(ls) && !savedLicenceSets.Contains(ls))
            .ToList();

        var replacedLicenceSets = savedLicenceSets
            .Where(ls => IsLimitsSet(ls) && !allLicenceSets.Contains(ls))
            .ToList();

        foreach (var mergedLicenceSet in mergedLicenceSets)
        {
            var licenceNumbers = mergedLicenceSet.Licences
                .Select(l => l.LicenceNumber?.Value)
                .ToHashSet();

            var replacedIds = replacedLicenceSets
                .Where(ls => ls.Licences.All(l => licenceNumbers.Contains(l.LicenceNumber?.Value)))
                .Select(ls => ls.LicenceSetId)
                .Distinct()
                .ToList();

            foreach (var licence in mergedLicenceSet.Licences)
            {
                if (!licence.NoneSchemaData.TryGetValue("licenceId", out var licenceId) || licenceId == null)
                {
                    continue;
                }

                // The id is added when a licence is read, so isn't part of the stored licence
                var licenceToSave = licence.CloneWithAbstractionLimits(licence.AbstractionLimits);
                
                licenceToSave.NoneSchemaData = licence.NoneSchemaData
                    .Where(kvp => kvp.Key != "licenceId")
                    .ToDictionary(kvp => kvp.Key, kvp => kvp.Value);

                await outputService.UpdateLicenceAsync(
                    licenceToSave,
                    GetInt32(licenceId),
                    processRunId);
            }

            // Last, as it removes the sets the licences referenced until now
            await outputService.ReplaceLicenceSetsAsync(
                mergedLicenceSet,
                replacedIds,
                processRunId);

            ConsoleHelper.WriteLine($"INFO - {nameof(SharedHelper)} - {nameof(ReplaceOverridenLicenceSetsAsync)} - " +
                $"Replaced {replacedIds.Count} licence sets with {mergedLicenceSet.LicenceSetId}");
        }
    }

    private static bool IsLimitsSet(LicenceSet licenceSet) =>
        licenceSet.LicenceSetType == LicenceSetType.LicencesGroupedByAbstractionLimits;
    
    private static int GetInt32(object jsonObject)
    {
        if (jsonObject is JsonElement jsonElement)
        {
            return jsonElement.GetInt32();
        }
        
        return (int)jsonObject;
    }

    public static Task<List<NaldLicence>> GetNaldImpoundmentAndAbstractionLicencesAsync(
        IAbstractionLicenceCacheService cacheService)
    {
        return cacheService.GetNaldImpoundmentAndAbstractionLicencesAsync();
    }
}