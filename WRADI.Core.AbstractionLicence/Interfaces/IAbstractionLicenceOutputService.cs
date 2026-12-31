using WALE.ProcessFile.Core.Models;
using WRADI.Core.AbstractionLicence.Models;

namespace WRADI.Core.AbstractionLicence.Interfaces;

public interface IAbstractionLicenceOutputService
{
    public string? OutputFolder { get; set; }

    public Task SaveLicenceSetsAsync(Dictionary<string, LicenceSet> licenceSets, Guid? fileId, int processRunId);

    public Task SaveLicenceSetAsync(LicenceSet licenceSet, int processRunId);

    /// <summary>
    /// Saves each of the licence sets that the run does not already hold.
    /// </summary>
    public Task SaveLicenceSetsAsync(IReadOnlyList<LicenceSet> licenceSets, int processRunId);

    /// <summary>
    /// Saves the licence set in place of any the run has already saved under its own id or the replaced ids.
    /// </summary>
    public Task ReplaceLicenceSetsAsync(
        LicenceSet licenceSet,
        IReadOnlyCollection<string> replacedLicenceSetIds,
        int processRunId);

    public Task<int> SaveLicenceAsync(Licence licence, int processRunId);

    /// <summary>
    /// Saves licences the run does not hold yet, returning their ids in the order the licences were given.
    /// </summary>
    public Task<IReadOnlyList<int>> SaveLicencesAsync(IReadOnlyList<Licence> licences, int processRunId);

    public Task UpdateLicenceAsync(Licence licence, int licenceId, int processRunId);
    
    public Task SaveListDataAsync(List<OutputListDataItem> listData, int processRunId);
    
    Task<List<Licence>> GetLicencesAsync(int processRunId, int skip, int take);

    Task<List<Licence>> GetLicencesSearchAsync(
        int processRunId,
        ProcessRunQuery processRunQuery,
        bool includeNotScraped = false);

    Task<Dictionary<string, LicenceSet>> GetProcessRunLicenceSetsAsync(int processRunId);
    
    Task<Dictionary<string, LicenceSet>> GetLicenceSetsAsync(int processRunId, List<Licence> licences);
    
    Task<List<LicenceSet>> GetLicenceSetsAsync(Guid fileId);
    
    Task<List<LicenceSet>> GetLicenceSetsAsync(int licenceId);

    Task<Licence?> GetLicenceAsync(int licenceId, bool applyVerifications = false);
    
    Task<Licence?> GetLicenceAsync(Guid fileId, int processRunId, bool applyVerifications = false);

    Task<Licence?> GetLicenceAsync(string licenceNumber, int processRunId, bool applyVerifications = false);
    
    Task<LinkedLicence[]?> GetLinkedLicencesAsync(string permitNumber);

    Task<IEnumerable<LicenceSectionVerification>> GetLicenceSectionVerificationsAsync(Guid licenceFileId, string sourceLicenceNumber);

    Task<IEnumerable<LicenceSectionVerification>> GetAllVerificationsAsync(int maxProcessRunId);
    Task<IEnumerable<LicenceSectionVerification>> GetExportVerificationsAsync(int skip, int take);
    
    Task<VerificationBackupVersion> GetCurrentVerificationsBackupVersionAsync();
    Task<int> GetCurrentVerificationsCountAsync();
    Task<int> GetCurrentBackupVerificationsCountAsync();
    Task<IEnumerable<LicenceSectionVerification>> GetVerificationsBackupVersionAsync(int versionNumber);

    Task<int> CreateVerificationsBackupVersionAsync(IEnumerable<LicenceSectionVerification> verifications);
    
    Task<bool> ImportVerificationsAsync(IEnumerable<LicenceSectionVerification> verifications);
    Task<Dictionary<string, LicenceVerificationLookups>> GetVerificationLookupsBySectionNameAsync(int maxProcessRunId);

    Task<int> SaveLicenceSectionVerificationAsync(LicenceSectionVerification verification);

    Task<int> DeleteLicenceSectionVerificationAsync(int licenceSectionVerificationId);

    Task<int> DeleteLicenceSectionVerificationsAsync(IEnumerable<int> licenceSectionVerificationIds);

    Task<int> GetTotalLicenceCountAsync(int processRunId, ProcessRunQuery processRunQuery);

    Task<List<string>> GetDistinctIssuersAsync(int processRunId);

    Task<List<int>> GetDistinctRegionIdsAsync(int processRunId);

    Task<List<string>> GetDistinctIssueDatesAsync(int processRunId);

    Task<Dictionary<Guid, List<LicenceFileMapEntry>>> GetLicenceFileIdsAsync(int processRunId);

    Task<Dictionary<int, string>> GetLicenceNumberFlagReasonsAsync(int processRunId);
    
    Task FinishProcessRunAsync(ProcessRun processRun);

    Task UpdateProcessRunByLicenceNumbersAsync(
        int processRunId,
        string[] licenceNumbers);

    Task UpdateLicenceListProcessRunAsync(
        int processRunId);
    
    Task<List<DocumentNaldPurposeMap>> GetDocumentNaldPurposeMapAsync();
    
    Task AddDocumentNaldPurposeMapAsync(string documentDescription, NaldPurposeData naldPurpose, string matchType);
    
    Task AddDocumentNaldPurposeMatchAsync(string licNo, string documentDescription, NaldPurposeData naldPurpose, string matchType);
    
    Task<Dictionary<Guid, string>> GetThumbnailPathsAsync(int processRunId);
}