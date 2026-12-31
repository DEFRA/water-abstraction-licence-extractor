using System.Text.Json;
using WALE.ProcessFile.Core.Constants;
using WALE.ProcessFile.Core.Enums;
using WALE.ProcessFile.Core.Helpers;
using WALE.ProcessFile.Core.Interfaces;
using WALE.ProcessFile.Core.Models;
using WRADI.Core.AbstractionLicence.Enums;
using WRADI.Core.AbstractionLicence.Interfaces;
using WRADI.Core.AbstractionLicence.Models;
using WRADI.Core.AbstractionLicence.Models.ProcessRunLicenceDisplay;
using WRADI.Core.AbstractionLicence.Models.ProcessRunLicenceDisplay.DTOs;
using WRADI.Core.AbstractionLicence.Models.Table;
using WRADI.Core.AbstractionLicence.Strategies;

namespace WRADI.Services.Output.AbstractionLicence;

public class DatabaseAbstractionLicenceOutputService(
    IDatabaseReadService ogDatabaseReadService,
    IAbstractionLicenceDatabaseReadService databaseReadService,
    IAbstractionLicenceDatabaseWriteService databaseWriteService,
    IDatabaseWriteService ogDatabaseWriteService) : IAbstractionLicenceOutputService, ILicenceListRepository
{
    public string? OutputFolder { get; set; } = null;
    
    public Task SaveLicenceSetsAsync(Dictionary<string, LicenceSet> licenceSets, Guid? fileId, int processRunId) =>
        SaveLicenceSetsAsync(licenceSets.Values.ToList(), processRunId);

    public Task SaveLicenceSetAsync(LicenceSet licenceSet, int processRunId) =>
        SaveLicenceSetsAsync([licenceSet], processRunId);

    public async Task SaveLicenceSetsAsync(IReadOnlyList<LicenceSet> licenceSets, int processRunId)
    {
        if (licenceSets.Count == 0)
        {
            return;
        }

        // Read once for the whole batch, as it returns every set in the run
        var savedIds = (await databaseReadService.GetLicenceSetsSimpleAsync(processRunId))
            .Select(x => (x.SchemaLicenceSetId, x.ShortLicenceSetId))
            .ToHashSet();

        foreach (var licenceSet in licenceSets)
        {
            if (savedIds.Add((licenceSet.LicenceSetId, licenceSet.ShortLicenceSetId)))
            {
                await InsertLicenceSetAsync(licenceSet, processRunId);
            }
        }
    }

    public async Task ReplaceLicenceSetsAsync(
        LicenceSet licenceSet,
        IReadOnlyCollection<string> replacedLicenceSetIds,
        int processRunId)
    {
        var existingList = await databaseReadService.GetLicenceSetsSimpleAsync(processRunId);

        var replacedIds = existingList
            .Where(x => x.SchemaLicenceSetId == licenceSet.LicenceSetId
                || replacedLicenceSetIds.Contains(x.SchemaLicenceSetId))
            .Select(x => x.LicenceSetId)
            .Distinct()
            .ToList();

        // Insert first, so a failure part way leaves an extra set rather than none
        await InsertLicenceSetAsync(licenceSet, processRunId);
        await databaseWriteService.DeleteLicenceSetsAsync(replacedIds, processRunId);
    }

    private async Task InsertLicenceSetAsync(LicenceSet licenceSet, int processRunId)
    {
        var licenceSetId = await databaseWriteService.SaveLicenceSetAsync(
            licenceSet.LicenceSetId,
            licenceSet.ShortLicenceSetId,
            processRunId);

        // TODO update this to just be the references
        foreach (var licence in licenceSet.Licences)
        {
            var licenceId = licence.NoneSchemaData.TryGetValue("licenceId", out var licenceIdOut)
                ? (int?)licenceIdOut
                : null;

            if (string.IsNullOrEmpty(licence.LicenceNumber?.Value) && licenceId == null)
            {
                // TODO log
                continue;
            }

            await databaseWriteService.InsertLicenceSetLicenceAsync(
                licenceSetId,
                licenceId,
                licence.LicenceNumber?.Value,
                licence.LicenceVersion.LicenceVersionId,
                processRunId);
        }

        // TODO - probably redundant
        await databaseWriteService.SaveLicenceSetTypeAsync(
            licenceSetId,
            (int)licenceSet.LicenceSetType,
            processRunId);

        if (licenceSet.AggregateSets == null)
        {
            return;
        }
        
        foreach (var aggregateSet in licenceSet.AggregateSets)
        {
            await databaseWriteService.SaveAggregateSetAsync(
                licenceSetId,
                aggregateSet.Id,
                JsonSerializer.Serialize(aggregateSet, JsonHelper.GetSerializerOptions()),
                processRunId);
        }
    }

    public Task UpdateLicenceAsync(Licence licence, int licenceId, int processRunId)
    {
        if (licence.LicenceId == 0)
        {
            licence.LicenceId = licenceId;
        }

        var licenceStr = JsonSerializer.Serialize(licence, JsonHelper.GetSerializerOptions());
        
        return databaseWriteService.UpdateLicenceAsync(
            licenceId,
            licenceStr,
            licence.DmsFileId,
            processRunId,
            licence.Status.ToString(),
            licence.Filename,
            licence.DmsPermitNumber,
            licence.LicenceNumber?.Value,
            licence.MatchesResultId);
    }

    public Task<int> SaveLicenceAsync(Licence licence, int processRunId)
    {
        var licenceStr = JsonSerializer.Serialize(licence, JsonHelper.GetSerializerOptions());

        return databaseWriteService.SaveLicenceAsync(
            licence.LicenceNumber?.Value,
            licence.MatchesResultId,
            licence.Filename,
            licence.Status.ToString(),
            licenceStr,
            licence.DmsFileId,
            licence.DmsPermitNumber,
            processRunId);
    }

    public async Task<IReadOnlyList<int>> SaveLicencesAsync(IReadOnlyList<Licence> licences, int processRunId)
    {
        var licenceIds = new List<int>(licences.Count);

        foreach (var licence in licences)
        {
            licenceIds.Add(await SaveLicenceAsync(licence, processRunId));
        }

        return licenceIds;
    }
    
    public Task SaveListDataAsync(List<OutputListDataItem> listData, int processRunId)
    {
        // Don't need to, as it can just get it on the fly
        return Task.CompletedTask;
    }

    public async Task FinishProcessRunAsync(ProcessRun processRun)
    {
        // Fix up missing LicenceIds in LicenceSetList
        var licenceSetLicences = await databaseReadService.GetLicenceSetLicencesAsync(
            processRun.ProcessRunId);

        var missingLicenceIds = licenceSetLicences
            .Where(lsl => lsl.LicenceId == null)
            .ToList();

        const int chunkSize = 10;
        var missingLicenceIdsChunks = missingLicenceIds.Chunk(chunkSize);

        foreach (var missingLicenceIdsChunk in missingLicenceIdsChunks)
        {
            var taskList = missingLicenceIdsChunk
                .Select(missingLicenceId => UpdateLicenceSetLicenceInternalAsync(
                    missingLicenceId,
                    processRun.ProcessRunId))
                .ToList();

            await Task.WhenAll(taskList);
        }

        await ogDatabaseWriteService.UpdateProcessRunAsync(processRun);
    }

    private async Task UpdateLicenceSetLicenceInternalAsync(LicenceSetLicence missingLicenceId, int processRunId)
    {
        if (missingLicenceId.LicenceNumber == null)
        {
            return;
        }

        var licenceTransformed = FormattingHelper.FormatLicenceNumber(
            missingLicenceId.LicenceNumber,
            GeneralConstants.UnsetRegionCode)!; // Used as not known real region code

        var licence = await databaseReadService.GetLicenceAsync(
            licenceTransformed,
            processRunId);

        if (licence == null)
        {
            // TODO log - shouldn't happen
            return;
        }

        missingLicenceId.LicenceId = (int)licence.NoneSchemaData["licenceId"]!;
        await databaseWriteService.UpdateLicenceSetLicenceAsync(missingLicenceId);
    }

    public Task UpdateProcessRunByLicenceNumbersAsync(int processRunId, string[] licenceNumbers)
    {
        throw new NotImplementedException();
    }

    public Task UpdateLicenceListProcessRunAsync(int processRunId)
    {
        throw new NotImplementedException();
    }

    public Task<List<DocumentNaldPurposeMap>> GetDocumentNaldPurposeMapAsync()
    {
        return databaseReadService.GetDocumentNaldPurposeMapAsync();
    }

    public Task AddDocumentNaldPurposeMapAsync(string documentDescription, NaldPurposeData naldPurpose, string matchType)
    {
        return databaseWriteService.AddDocumentNaldPurposeMapAsync(documentDescription, naldPurpose, matchType);
    }

    public Task AddDocumentNaldPurposeMatchAsync(
        string licNo,
        string documentDescription,
        NaldPurposeData naldPurpose,
        string matchType)
    {
        return databaseWriteService.AddDocumentNaldPurposeMatchAsync(licNo, documentDescription, naldPurpose, matchType);
    }

    public Task<Dictionary<Guid, string>> GetThumbnailPathsAsync(int processRunId)
    {
        throw new NotImplementedException();
    }

    public async Task<Licence?> GetLicenceAsync(int licenceId, bool applyVerifications = false)
    {
        var licence = await databaseReadService.GetLicenceAsync(licenceId);

        return licence == null || !applyVerifications
            ? licence
            : await ApplyVerificationsAsync(licence, licence.DmsFileId!.Value, licence.ProcessRunId!.Value);
    }

    public async Task<Licence?> GetLicenceAsync(Guid fileId, int processRunId, bool applyVerifications = false)
    {
        var licence = await databaseReadService.GetLicenceAsync(fileId, processRunId);

        return licence == null || !applyVerifications
            ? licence
            : await ApplyVerificationsAsync(licence, licence.DmsFileId ?? fileId, processRunId);
    }

    public async Task<Licence?> GetLicenceAsync(string licenceNumber, int processRunId, bool applyVerifications = false)
    {
        var licence = await databaseReadService.GetLicenceAsync(licenceNumber, processRunId);

        return licence == null || !applyVerifications || licence.DmsFileId is null
            ? licence
            : await ApplyVerificationsAsync(licence, licence.DmsFileId.Value, processRunId);
    }

    private async Task<Licence> ApplyVerificationsAsync(Licence licence, Guid fileId, int processRunId)
    {
        var verificationLicenceMergeStrategies =
            new List<IVerificationLicenceMergeStrategy>
            {
                new LinkedLicencesVerificationLicenceMergeStrategy(),
                new AggregatesVerificationLicenceMergeStrategy(),
                new DefinitionOfYearVerificationLicenceMergeStrategy()
            }.ToDictionary(s => s.SectionName);

        var verificationsBySection = await GetVerificationLookupsBySectionNameAsync(processRunId);

        foreach (var (sectionName, strategy) in verificationLicenceMergeStrategies)
        {
            if (verificationsBySection.TryGetValue(sectionName, out var sectionVerificationLookups))
            {
                licence = strategy.ApplyVerifications(licence, sectionVerificationLookups, fileId);
            }
        }

        return licence;
    }

    public async Task<LinkedLicence[]?> GetLinkedLicencesAsync(string permitNumber)
    {
        var licence = await databaseReadService.GetNewestLicenceAsync(permitNumber);
        return licence?.LinkedLicences;
    }

    public Task<IEnumerable<LicenceSectionVerification>> GetLicenceSectionVerificationsAsync(Guid licenceFileId, string sourceLicenceNumber)
    {
        return databaseReadService.GetLicenceSectionVerificationsAsync(licenceFileId, sourceLicenceNumber);
    }

    public Task<IEnumerable<LicenceSectionVerification>> GetAllVerificationsAsync(int maxProcessRunId)
    {
        return databaseReadService.GetAllVerificationsAsync(maxProcessRunId);
    }

    public Task<IEnumerable<LicenceSectionVerification>> GetExportVerificationsAsync(int skip, int take)
    {
        return databaseReadService.GetExportVerificationsAsync(skip, take);
    }

    public async Task<VerificationBackupVersion> GetCurrentVerificationsBackupVersionAsync()
    {
        return await databaseReadService.GetCurrentVerificationsBackupVersionAsync();
    }

    public async Task<int> GetCurrentVerificationsCountAsync()
    {
        return await databaseReadService.GetCurrentVerificationsCount();
    }

    public async Task<int> GetCurrentBackupVerificationsCountAsync()
    {
       return await databaseReadService.GetCurrentBackupVerificationsCount();
    }

    public Task<IEnumerable<LicenceSectionVerification>> GetVerificationsBackupVersionAsync(int versionNumber)
    {
        return databaseReadService.GetVerificationsBackupVersionAsync(versionNumber);
    }

    public async Task<int> CreateVerificationsBackupVersionAsync(IEnumerable<LicenceSectionVerification>  verifications)
    {
        return await databaseWriteService.CreateVerificationsBackupVersionAsync(verifications);
    }

    public Task<bool> ImportVerificationsAsync(IEnumerable<LicenceSectionVerification> verifications)
    {
        return databaseWriteService.ImportVerificationsAsync(verifications);
    }

    public async Task<Dictionary<string, LicenceVerificationLookups>> GetVerificationLookupsBySectionNameAsync(int maxProcessRunId)
    {
        var all = (await GetAllVerificationsAsync(maxProcessRunId)).ToList();

        return all
                .Where(v => !string.IsNullOrEmpty(v.LicenceSectionName))
                .GroupBy(v => v.LicenceSectionName)
                .ToDictionary(g => g.Key!, g =>
                    new LicenceVerificationLookups
                    {
                        BySourceLicence = g.GroupBy(v => (v.LicenceFileId, v.SourceLicenceNumber))
                            .ToDictionary(gf => gf.Key, gf => gf.ToList()),
                        ByItemId = g.GroupBy(v => v.LicenceSectionItemId)
                            .Where(gi => gi.Key != null)
                            .ToDictionary(gi => gi.Key!, gi => gi.ToList())
                    });
    }

    public Task<int> SaveLicenceSectionVerificationAsync(LicenceSectionVerification verification)
    {
        return databaseWriteService.SaveLicenceSectionVerificationAsync(verification);
    }

    public Task<int> DeleteLicenceSectionVerificationAsync(int licenceSectionVerificationId)
    {
        return databaseWriteService.DeleteLicenceSectionVerificationAsync(licenceSectionVerificationId);
    }

    public Task<int> DeleteLicenceSectionVerificationsAsync(IEnumerable<int> licenceSectionVerificationIds)
    {
        return databaseWriteService.DeleteLicenceSectionVerificationsAsync(licenceSectionVerificationIds);
    }

    public async Task<int> GetTotalLicenceCountAsync(int processRunId, ProcessRunQuery processRunQuery)
    {
        return await databaseReadService.GetTotalLicenceCountAsync(processRunId, processRunQuery);
    }

    public async Task<List<string>> GetDistinctIssuersAsync(int processRunId)
    {
        return await databaseReadService.GetDistinctIssuersAsync(processRunId);
    }

    public async Task<List<int>> GetDistinctRegionIdsAsync(int processRunId)
    {
        return await databaseReadService.GetDistinctRegionIdsAsync(processRunId);
    }

    public async Task<List<string>> GetDistinctIssueDatesAsync(int processRunId)
    {
        return await databaseReadService.GetDistinctIssueDatesAsync(processRunId);
    }

    public async Task<List<Licence>> GetLicencesAsync(int processRunId, int skip, int take)
    {
        var licences = await databaseReadService.GetLicencesAsync(processRunId, skip, take);

        foreach (var licence in licences)
        {
            licence.NoneSchemaData = JsonHelper.MakeJsonElementDictionaryNative(
                licence.NoneSchemaData);
        }

        return licences;
    }

    public Task<Dictionary<string, LicenceSet>> GetProcessRunLicenceSetsAsync(int processRunId)
    {
        throw new NotImplementedException();
    }

    public async Task<List<Licence>> GetLicencesSearchAsync(
        int processRunId,
        ProcessRunQuery processRunQuery,
        bool includeNotScraped = false)
    {
        return await databaseReadService.GetLicencesSearchAsync(
            processRunId,
            processRunQuery,
            includeNotScraped);
    }

    public async Task<Dictionary<string, LicenceSet>> GetLicenceSetsAsync(int processRunId, List<Licence> allLicences)
    {
        var licenceSetsTask = databaseReadService.GetLicenceSetsSimpleAsync(processRunId);
        var allLicenceSetLicencesTask = databaseReadService.GetLicenceSetLicencesAsync(processRunId);
        var allAggregateSetsTask = databaseReadService.GetAggregateSetsForProcessRun(processRunId);

        var licenceSets = await licenceSetsTask;
        var allLicenceSetLicences = await allLicenceSetLicencesTask;
        var allAggregateSets = await allAggregateSetsTask;

        var returnList = new Dictionary<string, LicenceSet>();

        foreach (var licenceSetSimple in licenceSets)
        {
            var licenceSet = new LicenceSet
            {
                LicenceSetType = (LicenceSetType)licenceSetSimple.LicenceSetType
            };

            var licenceSetLicenceIds = allLicenceSetLicences
                .Where(lsl => lsl.LicenceSetId == licenceSetSimple.LicenceSetId);

            var licences = new List<Licence>();

            foreach (var licenceSetLicence in licenceSetLicenceIds)
            {
                var licence = allLicences.FirstOrDefault(l =>
                {
                    if (!l.NoneSchemaData.TryGetValue("licenceId", out var licenceIdObj))
                    {
                        return false;
                    }

                    int licenceId;
                    if (licenceIdObj is JsonElement jsonElement)
                    {
                        licenceId = jsonElement.GetInt32();
                    }
                    else
                    {
                        licenceId = (int)licenceIdObj!;
                    }
                    
                    return licenceId == licenceSetLicence.LicenceId
                        || l.LicenceNumber?.Value == licenceSetLicence.LicenceNumber;
                });

                if (licence == null)
                {
                    licence = new Licence
                    {
                        LicenceNumber = new ValueWithConfidence<string>
                        {
                            Value = licenceSetLicence.LicenceNumber
                        },
                        Status = ScrapeStatus.Error
                    };
                }

                licence.LicenceVersion.SetExplicitLicenceVersionId(licenceSetLicence.LicenceVersionId!);
                licences.Add(licence);
            }

            licenceSet.Licences = licences
                .ToArray();

            licenceSet.AggregateSets = allAggregateSets
                .Where(lst => lst.LicenceSetId == licenceSetSimple.LicenceSetId)
                .SelectMany(lst => lst.AggregateSet)
                .ToArray();

            returnList.TryAdd(licenceSet.LicenceSetId, licenceSet);
        }

        return returnList;
    }

    public async Task<List<LicenceSet>> GetLicenceSetsAsync(int licenceId)
    {
        var processRun = await ogDatabaseReadService.GetMostRecentProcessRunAsync(licenceId);

        var licenceSets = await databaseReadService.GetLicenceSetsSimpleByLicenceIdAsync(
            licenceId);

        return await GetLicenceSetsSharedAsync(licenceSets, processRun!);
    }

    private async Task<List<LicenceSet>> GetLicenceSetsSharedAsync(
        List<LicenceSetTable> licenceSets,
        ProcessRun processRun)
    {
        var returnList = new List<LicenceSet>();

        foreach (var licenceSetSimple in licenceSets)
        {
            var licenceSet = new LicenceSet
            {
                LicenceSetType = (LicenceSetType)licenceSetSimple.LicenceSetType
            };

            var licenceSetLicenceIds = await databaseReadService.GetLicenceSetLicencesAsync(
                licenceSetSimple.LicenceSetId,
                processRun.ProcessRunId);

            var licences = new List<Licence>();

            foreach (var licenceSetLicence in licenceSetLicenceIds)
            {
                var licence = await databaseReadService.GetLicenceAsync(licenceSetLicence.LicenceId!.Value);
                licence!.LicenceVersion.SetExplicitLicenceVersionId(licenceSetLicence.LicenceVersionId!);
                
                licences.Add(licence);
            }

            licenceSet.Licences = licences.ToArray();
            licenceSet.AggregateSets = await databaseReadService.GetAggregateSets(licenceSetSimple.LicenceSetId);

            if (licenceSet.AggregateSets?.Length == 0)
            {
                licenceSet.AggregateSets = null;
            }
            
            returnList.Add(licenceSet);
        }

        return returnList;
    }
    
    public async Task<List<LicenceSet>> GetLicenceSetsAsync(Guid fileId)
    {
        var processRun = (await ogDatabaseReadService.GetMostRecentProcessRunAsync(fileId))!;

        var licenceSets = await databaseReadService.GetLicenceSetsSimpleAsync(
            fileId,
            processRun.ProcessRunId);

        return await GetLicenceSetsSharedAsync(licenceSets, processRun);
    }

    public Task<Dictionary<Guid, List<LicenceFileMapEntry>>> GetLicenceFileIdsAsync(int processRunId)
    {
        return databaseReadService.GetLicenceFileIdsAsync(processRunId);
    }

    public Task<Dictionary<int, string>> GetLicenceNumberFlagReasonsAsync(int processRunId)
    {
        return databaseReadService.GetLicenceNumberFlagReasonsAsync(processRunId);
    }
    
    public async Task<long> UpsertLicenceListItemAsync(
        UpsertLicenceListItem item,
        CancellationToken cancellationToken = default)
    {
        return await databaseWriteService.UpsertLicenceListItemAsync(item, cancellationToken);
    }

    public async Task UpsertLicenceListItemManyAsync(
        IReadOnlyCollection<UpsertLicenceListItem> items,
        CancellationToken cancellationToken = default)
    {
        await databaseWriteService.UpsertLicenceListItemManyAsync(items, cancellationToken);
    }

    public async Task<List<LicenceListItemAggregate>> GetLicencesListSearchAsync(int processRunId,
        ProcessRunQuery query)
    {
        return await databaseReadService.GetLicencesListSearchAsync(processRunId, query);
    }

    public async Task<int> GetLicencesListSearchCountAsync(int processRunId, ProcessRunQuery query)
    {
        return await databaseReadService.GetLicencesListSearchCountAsync(processRunId, query);
    }

    public async Task<List<LicenceListItemAggregate>> GetLicenceEstateAsync(LicenceEstateQuery query)
    {
        return await databaseReadService.GetLicenceEstateAsync(query);
    }

    public async Task<int> GetLicenceEstateCountAsync(LicenceEstateQuery query)
    {
        return await databaseReadService.GetLicenceEstateCountAsync(query);
    }

    public async Task<Dictionary<int, int>> GetLicenceEstateQueueCountsAsync(LicenceEstateQuery query)
    {
        return await databaseReadService.GetLicenceEstateQueueCountsAsync(query);
    }

    public async Task<List<LicenceRunHistoryItem>> GetLicenceRunHistoryAsync(string licenceNumber)
    {
        return await databaseReadService.GetLicenceRunHistoryAsync(licenceNumber);
    }

    public async Task<Dictionary<int, string>> GetLicenceRunDataAsync(
        string licenceNumber,
        int[] processRunIds)
    {
        return await databaseReadService.GetLicenceRunDataAsync(licenceNumber, processRunIds);
    }

    public async Task<List<string>> GetLicenceListStatusesAsync(int? processRunId)
    {
        return await databaseReadService.GetLicenceListStatusesAsync(processRunId);
    }

    public async Task<List<int>> GetLicenceListProcessRunIdsAsync()
    {
        return await databaseReadService.GetLicenceListProcessRunIdsAsync();
    }

    public async Task<List<string>> GetLicenceEstateLicenceNumbersAsync()
    {
        return await databaseReadService.GetLicenceEstateLicenceNumbersAsync();
    }

    public async Task<List<string>> GetLicenceListIssuersAsync(int? processRunId)
    {
        return await databaseReadService.GetLicenceListDistinctIssuersAsync(processRunId);
    }

    public async Task<List<int>> GetLicenceListRegionIdsAsync(int processRunId)
    {
        return await databaseReadService.GetLicenceListRegionIdsAsync(processRunId);
    }

    public async Task<List<string>> GetLicenceListLicenceSetIdsAsync(int? processRunId)
    {
        return await databaseReadService.GetLicenceListLicenceSetIdsAsync(processRunId);
    }

    public async Task<List<string>> GetLicenceListIssueYearsAsync(int? processRunId)
    {
        return await databaseReadService.GetLicenceListIssueYearsAsync(processRunId);
    }
}