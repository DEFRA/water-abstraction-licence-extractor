using WRADI.Core.AbstractionLicence.Models;
using WRADI.Core.AbstractionLicence.Models.ProcessRunLicenceDisplay.DTOs;

namespace WRADI.Core.AbstractionLicence.Interfaces;

public interface IAbstractionLicenceDatabaseWriteService
{
    Task UpdateLicenceSetLicenceAsync(LicenceSetLicence licenceSetLicence);
    
    Task InsertLicenceSetLicenceAsync(int licenceSetId, int? licenceId, string? licenceNumber, string licenceVersionId, int processRunId);

    Task SaveLicenceSetTypeAsync(int licenceSetId, int licenceSetType, int processRunId);
    
    Task SaveAggregateSetAsync(int licenceSetId, string? aggregateSetAggregateSetId, string serialize, int processRunId);
    
    Task<int> SaveLicenceSectionVerificationAsync(LicenceSectionVerification verification);

    Task<int> DeleteLicenceSectionVerificationAsync(int licenceSectionVerificationId);

    Task<int> DeleteLicenceSectionVerificationsAsync(IEnumerable<int> licenceSectionVerificationIds);

    Task SaveLicenceFinderResultsAsync(List<LicenceFinderResult> results, string licenceType);
    
    Task ClearLicenceFinderResultsAsync(string licenceType);

    Task ClearVersionFilesAsync(string licenceType);

    Task ClearVersionFilesToDownloadAsync(string licenceType);
    
    Task SaveVersionFilesToDownloadAsync(List<VersionFileToDownload> results, string licenceType);

    Task SaveVersionFilesAsync(List<VersionFile> results, string licenceType);
    
    public Task<int> SaveLicenceSetAsync(string licenceSetId, string shortLicenceSetId, int processRunId);

    Task DeleteLicenceSetsAsync(IReadOnlyCollection<int> licenceSetIds, int processRunId);

    public Task UpdateLicenceAsync(
        int licenceId,
        string licenceData,
        Guid? fileId,
        int processRunId,
        string status,
        string? filename,
        string? permitNumber,
        string? licenceNumber,
        int matchesResultId);

    public Task<int> SaveLicenceAsync(
        string? licenceNumber,
        int matchesResultId,
        string? filename,
        string status,
        string licenceData,
        Guid? fileId,
        string? permitNumber,
        int processRunId);
    
    Task<long> UpsertLicenceListItemAsync(UpsertLicenceListItem item, CancellationToken cancellationToken = default);

    Task<IReadOnlyCollection<long>> UpsertLicenceListItemManyAsync(IReadOnlyCollection<UpsertLicenceListItem> items,
        CancellationToken cancellationToken = default);

    Task AddDocumentNaldPurposeMapAsync(string documentDescription, NaldPurposeData naldPurpose, string matchType);
    
    Task AddDocumentNaldPurposeMatchAsync(string licNo, string documentDescription, NaldPurposeData naldPurpose, string matchType);
    
    Task<int> CreateVerificationsBackupVersionAsync(IEnumerable<LicenceSectionVerification>  verifications);

    Task<bool> ImportVerificationsAsync(IEnumerable<LicenceSectionVerification> verifications);
}