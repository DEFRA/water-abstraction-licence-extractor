using WALE.ProcessFile.Core.Models;
using WALE.ProcessFile.Core.Models.Dms;
using WALE.ProcessFile.Core.Models.NoOcrService;
using WALE.ProcessFile.Core.Models.OcrService;

namespace WALE.ProcessFile.Core.Interfaces;

public interface IDatabaseReadService
{
    Task<List<DmsFileIdInformation>> GetDmsFileIdInformationAsync();
    
    Task<string?> GetNoOcrPagesMetadataAsync(NoOcrServiceMetadataCacheRequest request);
    
    Task<byte[]?> GetPageScreenshotAsync(int pageNumber, Guid fileId, string noOcrServiceName);
    
    public Task<Dictionary<int, string>?> GetNoOcrAllPagesTextLinesAsync(NoOcrServiceMetadataCacheRequest request);
    
    Task<string?> GetAllPagesTextAsync(Guid fileId, string noOcrServiceName);

    Task<List<OcrCachedPage>> GetOcrCachedPagesAsync(Guid fileId, string[] ocrServiceNamesByPreference);

    Task<StoredDocumentText?> GetStoredDocumentTextAsync(Guid fileId);
    
    Task<string?> GetNoOcrImagesMetadata(NoOcrServiceMetadataCacheRequest request);
    
    Task<Dictionary<string, string>> GetAllOcrTextAsync(OcrServiceAllTextCacheRequest request);

    Task<string?> GetOcrImageTextAsync(OcrServiceImageTextCacheRequest request);
    
    Task<string?> GetOcrScreenshotTextAsync(OcrServiceImageTextCacheRequest request);
    
    Task<string?> GetTemporaryOcrImageTextAsync(OcrServiceImageTextCacheRequest request);
    
    Task<string?> GetTemporaryOcrScreenshotTextAsync(OcrServiceImageTextCacheRequest request);

    Task<byte[]?> GetImageBytesAsync(OcrServiceImageDataCacheRequest request);
    
    Task<List<ImageDetails>> GetImagesAsync(OcrServiceImageDataCacheRequest request);
    
    Task<List<ProcessRun>> GetProcessRunsAsync();
    
    Task<List<ProcessRun>> GetAllProcessRunsAsync();
    
    Task<ProcessRun?> GetMostRecentProcessRunAsync(Guid fileId);
    
    Task<ProcessRun?> GetMostRecentProcessRunAsync(int licenceId);

    Task<MatchesResult?> GetMatchesResult(int matchesResultId);

    Task<MatchesResult?> GetMatchesResult(Guid fileId);

    Task<MatchesResult?> GetMatchesResult(Guid fileId, int processRunId);
    
    Task<List<DmsExtract>> GetDmsExtractAsync(int skip, int take, string extractType);

    Task<List<Override>> GetOverridesAsync();

    Task<List<DmsFileReaderResult>> GetDmsFileReaderResultsAsync();
    
    Task<string?> GetImportRunDateAsync(string dataSource);
    
    Task<byte[]?> GetPageScreenshotThumbnailAsync(int pageNumber, Guid fileId, string noOcrServiceName);
    
    Task<List<DmsFileIdInformation>> GetDmsFileIdInformationAsync(Guid fileId);
    
    Task<DmsFileData?> GetDmsFileDataAsync(string? licenceNumber);

    Task<Dictionary<string, DmsFileData>> GetAllDmsFileDataAsync();
    
    Task<List<MatchResultSimple>> GetSimpleMatchResults(int processRunId);

    Task<List<MatchResultError>> GetProcessRunNonOkFilesAsync(
        int processRunId,
        string? status,
        string? exception,
        int skip,
        int take);

    Task<int> GetProcessRunNonOkFilesCountAsync(int processRunId, string? status, string? exception);

    Task<List<ProcessRunFailureGroup>> GetProcessRunFailureGroupsAsync(int processRunId);

    Task<List<string>> GetProcessRunFilesWithNoResultAsync(int processRunId);

    Task<ProcessRunFileCounts> GetProcessRunFileCountsAsync(int processRunId);
}