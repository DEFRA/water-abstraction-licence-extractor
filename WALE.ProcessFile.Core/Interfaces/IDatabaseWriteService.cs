using WALE.ProcessFile.Core.Models;
using WALE.ProcessFile.Core.Models.Dms;
using WALE.ProcessFile.Core.Models.NoOcrService;
using WALE.ProcessFile.Core.Enums;
using WALE.ProcessFile.Core.Models.OcrService;

namespace WALE.ProcessFile.Core.Interfaces;

public interface IDatabaseWriteService
{
    public Task<ProcessRun> AddProcessRunAsync(ProcessRun processRun);
    
    public Task<ProcessRun> MarkProcessRunCompleteIfCompleteAsync(ProcessRun processRun);
    
    public Task<ProcessRunFile> AddProcessRunFileAsync(ProcessRunFile processRunFile);

    public Task<ProcessRunFile> CompleteProcessRunFileAsync(ProcessRunFile processRunFile);
    
    public Task<ProcessRunFile> ReportErrorProcessRunFileAsync(ProcessRunFile processRunFile);
    
    public Task SaveMatchAsync(int matchesResultId, string? labelName, string? labelGroupName, string data);

    public Task SaveMatchesAsync(
        int matchesResultId,
        IReadOnlyCollection<(string? LabelName, string? LabelGroupName, string Data)> matches);

    public Task<int> SaveStubMatchesResultAsync(string filename, Guid fileId, int processRunId, bool isUpdate = false);
    
    Task<int> SaveErrorMatchesResultAsync(
        string filename,
        Guid fileId,
        int processRunId,
        string? error,
        bool isUpdate,
        ScrapeStatus status = ScrapeStatus.Error);
    
    public Task<int> SaveMatchesResultAsync(string matchesResult, Guid fileId, int processRunId, bool isUpdate);

    Task<NoOcrServicePageCacheRequest> SaveNoOcrPageAsync(NoOcrServicePageCacheRequest request, string data, int processRunId);
    
    Task SaveNoOcrImagesMetadata(NoOcrServiceMetadataCacheRequest request, string imagesMetadataStr, int processRunId);
    
    Task<NoOcrServiceMetadataCacheRequest> SaveNoOcrPagesMetadata(NoOcrServiceMetadataCacheRequest request, string dataStr, int processRunId);

    Task DeleteNoOcrPagesMetadataAsync(NoOcrServiceMetadataCacheRequest request);
   
    Task SaveAllPagesTextAsync(string documentLinesStr, Guid fileId, string noOcrServiceName, int processRunId);

    Task SaveDocumentTextAsync(Guid fileId, string sourceService, int formatVersion, string text);

    // Metadata only - image_on_page.data holds an empty placeholder for rows written this way.
    // Real bytes live in S3 (see IImageService); this exists so GetImagesAsync's listing keeps
    // working without a schema change.
    Task SaveImageOnPageMetadataAsync(
        int width,
        int height,
        Guid fileId,
        string noOcrServiceName,
        int imageNumber,
        int pageNumber,
        string extension,
        int processRunId);

    Task SaveOcrImageTextAsync(OcrServiceImageTextCacheRequest request, string data, int processRunId);
    
    Task SaveOcrScreenshotTextAsync(OcrServiceImageTextCacheRequest request, string data, int processRunId);
    
    Task SaveTemporaryOcrImageTextAsync(OcrServiceImageTextCacheRequest request, string data, int processRunId);
    
    Task SaveTemporaryOcrScreenshotTextAsync(OcrServiceImageTextCacheRequest request, string data, int processRunId);
    
    Task ClearCacheAsync();
    
    Task ClearCacheAsync(Guid fileId);
    
    Task UpdateProcessRunAsync(ProcessRun processRun);
    
    Task UpdateProcessRunNameAsync(int processRunId, string? name);
    
    Task AddDmsFileIdInformationAsync(DmsFileIdInformation newDmsFileIdInformation);

    Task SaveDmsFileReaderResultAsync(DmsFileReaderResult dmsFileReaderResult);
    
    Task SaveImportRunDateAsync(string dataSource);

    Task DeleteTemporaryOcrImageTextAsync(OcrServiceImageTextCacheRequest request);

    Task DeleteTemporaryOcrScreenshotTextAsync(OcrServiceImageTextCacheRequest request);
}