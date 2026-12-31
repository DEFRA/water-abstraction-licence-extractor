using WALE.ProcessFile.Core.Models;
using WRADI.Core.AbstractionLicence.Enums;
using WRADI.Core.AbstractionLicence.Models;
using WRADI.Core.AbstractionLicence.Models.ProcessRunLicenceDisplay;
using WRADI.Core.AbstractionLicence.Models.Table;

namespace WRADI.Core.AbstractionLicence.Interfaces;

public interface IAbstractionLicenceDatabaseReadService
{
    Task<List<Licence>> GetLicencesSearchAsync(
        int processRunId,
        ProcessRunQuery query,
        bool includeNotScraped = false);
    
    Task<List<Licence>> GetLicencesAsync(int processRunId, int skip, int take);
    
    Task<List<LicenceSetTable>> GetLicenceSetsSimpleAsync(int processRunId);

    Task<List<LicenceSetTable>> GetLicenceSetsSimpleByLicenceIdAsync(int licenceId);    
    
    Task<List<LicenceSetTable>> GetLicenceSetsSimpleAsync(Guid fileId, int processRunId);
    
    Task<List<LicenceSetLicence>> GetLicenceSetLicencesAsync(int processRunId);
    
    Task<List<LicenceSetLicence>> GetLicenceSetLicencesAsync(int licenceSetId, int processRunId);
    
    Task<LicenceSetType[]> GetLicenceSetTypes(int licenceSetId);
    
    Task<List<(int LicenceSetId, LicenceSetType Type)>> GetLicenceSetTypesForProcessRun(int processRunId);
    
    Task<Aggregate[]?> GetAggregateSets(int licenceSetId);
    
    Task<List<(int LicenceSetId, Aggregate[] AggregateSet)>> GetAggregateSetsForProcessRun(int processRunId);

    Task<Licence?> GetLicenceAsync(int licenceId);
    
    Task<Licence?> GetLicenceAsync(Guid fileId, int processRunId);
    
    Task<Licence?> GetLicenceAsync(string licenceNumber, int processRunId);

    Task<Licence?> GetNewestLicenceAsync(string permitNumber);
    
    Task<IEnumerable<LicenceSectionVerification>> GetLicenceSectionVerificationsAsync(Guid licenceFileId, string sourceLicenceNumber);

    Task<IEnumerable<LicenceSectionVerification>> GetAllVerificationsAsync(int maxProcessRunId);
    
    Task<IEnumerable<LicenceSectionVerification>> GetExportVerificationsAsync(int skip, int take);

    Task<IEnumerable<LicenceSectionVerification>> GetVerificationsBackupVersionAsync(int versionNumber);
    
    Task<List<NaldLinkedLicenceRawData>> GetNaldLinkedLicenceRawDataAsync();

    Task<List<NaldLicence>> GetNaldImpoundmentLicencesAsync(int skip, int take);
    
    Task<List<NaldLicence>> GetNaldImpoundmentAndAbstractionLicencesAsync(int skip, int take);

    Task<(
        HashSet<(string, int)> Live,
        HashSet<(string, int)> Lapsed,
        HashSet<(string, int)> Expired,
        HashSet<(string, int)> Revoked,
        HashSet<(string, int)> Impoundment)> GetNaldLicenceNumbersAsync(short? regionCode);
    
    Task<(
        HashSet<(string, int)> Live,
        HashSet<(string, int)> Terminated,
        HashSet<(string, int)> Revoked)> GetNaldImpoundmentLicenceNumbersAsync(short? regionCode);

    Task<List<NaldAbstractionLicenceDataLine>> GetNaldAbsLicencesAsync(short? regionCode, int skip, int take);

    Task<List<NaldLicenceVersionDataLine>> GetNaldLicenceVersionsAsync(short? regionCode, bool allVersions, int skip, int take);
    
    Task<List<NaldImpoundmentLicenceVersionDataLine>> GetNaldImpoundmentLicenceVersionsAsync(short? regionCode, bool allVersions, int skip, int take);

    Task<List<NaldLicencePurposeDataLine>> GetNaldLicencePurposesAsync(short? regionCode, int skip, int take);

    Task<List<NaldLicencePointDataLine>> GetNaldLicencePointsAsync(short? regionCode, int skip, int take);

    Task<List<NaldLicenceQuantitiesDataLine>> GetNaldLicenceQuantitiesAsync(short? regionCode, int skip, int take);
    
    Task<int> GetNaldLicenceIncrementNumberAsync(string permitNumber, int issueNumber);
    
    Task<NaldAbstractionData?> GetNaldAbstractionLicenceAsync(string licenceNumber, bool slashesRemoved, bool includeDetail = true);
    
    Task<List<LicenceFinderResult>> GetLicenceFinderResultsAsync(int skip, int take);
    
    Task<List<VersionFileToDownload>> GetVersionFilesToDownloadAsync(string licenceType);
    
    Task<List<VersionFile>> GetVersionFilesAsync(string licenceType);
    
    Task<LicenceFinderResult> GetLicenceFinderResultAsync(Guid fileId);
    
    Task<int> GetTotalLicenceCountAsync(int processRunId,  ProcessRunQuery processRunQuery);
    
    Task<List<string>> GetDistinctIssuersAsync(int processRunId);
    
    Task<List<int>> GetDistinctRegionIdsAsync(int processRunId);
    
    Task<List<string>> GetDistinctIssueDatesAsync(int processRunId);

    Task<Dictionary<Guid, List<LicenceFileMapEntry>>> GetLicenceFileIdsAsync(int processRunId);

    Task<Dictionary<int, string>> GetLicenceNumberFlagReasonsAsync(int processRunId);

    Task<List<LicenceListItemAggregate>> GetLicencesListSearchAsync(
        int processRunId,
        ProcessRunQuery query,
        CancellationToken cancellationToken = default);
    
    Task<List<string>> GetLicenceListDistinctIssuersAsync(int? processRunId);

    Task<List<string>> GetLicenceListStatusesAsync(int? processRunId);

    Task<List<int>> GetLicenceListProcessRunIdsAsync();

    Task<List<string>> GetLicenceEstateLicenceNumbersAsync();
    
    Task<List<int>> GetLicenceListRegionIdsAsync(int processRunId);
    
    Task<List<string>> GetLicenceListLicenceSetIdsAsync(int? processRunId);
    
    Task<List<string>> GetLicenceListIssueYearsAsync(int? processRunId);

    Task<int> GetLicencesListSearchCountAsync(
        int processRunId,
        ProcessRunQuery query);

    Task<List<LicenceListItemAggregate>> GetLicenceEstateAsync(
        LicenceEstateQuery query,
        CancellationToken cancellationToken = default);

    Task<int> GetLicenceEstateCountAsync(
        LicenceEstateQuery query,
        CancellationToken cancellationToken = default);

    Task<Dictionary<int, int>> GetLicenceEstateQueueCountsAsync(
        LicenceEstateQuery query,
        CancellationToken cancellationToken = default);

    Task<List<LicenceRunHistoryItem>> GetLicenceRunHistoryAsync(
        string licenceNumber,
        CancellationToken cancellationToken = default);

    Task<Dictionary<int, string>> GetLicenceRunDataAsync(
        string licenceNumber,
        int[] processRunIds,
        CancellationToken cancellationToken = default);

    Task<List<NaldLicenceNumberHistoryDb>> GetNaldLicenceNumberHistoryAsync();
    
    Task<NaldImpoundmentData?> GetNaldImpoundmentLicenceAsync(string licenceNumber);
    
    Task<List<DocumentNaldPurposeMap>> GetDocumentNaldPurposeMapAsync();
    
    Task<VerificationBackupVersion> GetCurrentVerificationsBackupVersionAsync();
    Task<int> GetCurrentVerificationsCount();
    Task<int> GetCurrentBackupVerificationsCount();
    
    Task<List<Licence>> GetLicencesByFileIdAsync(Guid fileId);
}