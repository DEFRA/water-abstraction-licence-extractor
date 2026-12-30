using System.Text.Json;
using WALE.ProcessFile.Core.Configuration;
using WALE.ProcessFile.Core.Helpers;
using WALE.ProcessFile.Core.Models;
using WALE.ProcessFile.Core.Models.Dms;
using WALE.ProcessFile.Core.Models.NoOcrService;
using WALE.ProcessFile.Core.Models.OcrService;

namespace WALE.ProcessFile.Core.Interfaces;

public interface ICacheService
{
    public string? CacheFolderOrUrl { get; set; }
    
    public Task SetupAsync();

    public Task ClearCacheAsync(Guid fileId);
    
    public Task ClearCacheAsync();
    
    public Task<byte[]> DeflateImageAsync(Guid fileId, int imageNumber, int pageNumber, int processRunId, string extension, string serviceName);

    public Task<string> GetImageReferenceAsync(
        int pageNumber,
        int imageNumber,
        Guid fileId,
        string extension,
        string serviceName,
        int? width = null,
        int? height = null);
    
    public Task<byte[]?> GetImageBytesAsync(OcrServiceImageDataCacheRequest request);
    
    public Task<List<ImageDetails>> GetImagesAsync(OcrServiceImageDataCacheRequest request);
    
    public Task<string> GetNoOcrPageReferenceAsync(NoOcrServicePageCacheRequest request);
    
    public Task<string?> GetNoOcrPagesMetadataAsync(NoOcrServiceMetadataCacheRequest request);
    
    public Task<string?> GetNoOcrImagesMetadataAsync(NoOcrServiceMetadataCacheRequest request);

    public Task<Dictionary<int, string>?> GetNoOcrAllPagesTextLinesAsync(NoOcrServiceMetadataCacheRequest request);
    
    public Task<Dictionary<string, string>> GetAllOcrTextAsync(OcrServiceAllTextCacheRequest request);

    public Task<string?> GetOcrImageTextAsync(OcrServiceImageTextCacheRequest request);
    
    public Task<string?> GetOcrScreenshotTextAsync(OcrServiceImageTextCacheRequest request);
    
    Task<List<LineAndWords>> GetAndSaveTemporaryOcrImageTextAsync(
        OcrServiceImageTextCacheRequest request);
    
    Task<List<LineAndWords>> GetAndSaveTemporaryOcrScreenshotTextAsync(
        OcrServiceImageTextCacheRequest request);

    public Task<int> SaveImageOnPageAsync(
        byte[] bytes,
        int width,
        int height,
        Guid fileId,
        string noOcrServiceName,
        int imageNumber,
        int pageNumber,
        string extension,
        int processRunId);
    
    public Task<Dictionary<string, object>?> SaveNoOcrPagesMetadataAsync(
        NoOcrServiceMetadataCacheRequest request,
        List<Dictionary<string, object>> pagesMetadata);

    /// The string overloads on this interface take JSON that is already in the form it is stored in, so
    /// that it doesn't have to be deserialised only to be serialised again.
    public Task SaveNoOcrPagesMetadataAsync(
        NoOcrServiceMetadataCacheRequest request,
        string pagesMetadata) =>
        SaveNoOcrPagesMetadataAsync(request, Deserialize<List<Dictionary<string, object>>>(pagesMetadata));
    
    public Task SaveNoOcrImagesMetadataAsync(
        NoOcrServiceMetadataCacheRequest request,
        ImageMetadata imagesMetadata);

    public Task SaveNoOcrImagesMetadataAsync(
        NoOcrServiceMetadataCacheRequest request,
        string imagesMetadata) =>
        SaveNoOcrImagesMetadataAsync(request, Deserialize<ImageMetadata>(imagesMetadata));
    
    public Task<Dictionary<int, string>> SaveNoOcrPagesTextLinesAsync(
        List<(NoOcrServicePageCacheRequest Request, string PageLines)> pages);

    public Task<NoOcrServicePageCacheRequest> SaveNoOcrPageTextLinesAsync(
        NoOcrServicePageCacheRequest request,
        string pageLines);

    public Task SaveOcrImageTextAsync(
        OcrServiceImageTextCacheRequest request,
        string pageLines);
    
    public Task SaveOcrImageTextAsync(
        OcrServiceImageTextCacheRequest request,
        List<LineAndWords> pageLines);
    
    public Task SaveOcrScreenshotTextAsync(
        OcrServiceImageTextCacheRequest request,
        string pageLines);
    
    public Task SaveOcrScreenshotTextAsync(
        OcrServiceImageTextCacheRequest request,
        List<LineAndWords> pageLines);

    Task SaveTemporaryOcrImageTextAsync(
        OcrServiceImageTextCacheRequest request,
        List<LineAndWords> pageLines);

    Task SaveTemporaryOcrImageTextAsync(
        OcrServiceImageTextCacheRequest request,
        string pageLines) =>
        SaveTemporaryOcrImageTextAsync(request, Deserialize<List<LineAndWords>>(pageLines));
    
    Task SaveTemporaryOcrScreenshotTextAsync(
        OcrServiceImageTextCacheRequest request,
        List<LineAndWords> pageLines);

    Task SaveTemporaryOcrScreenshotTextAsync(
        OcrServiceImageTextCacheRequest request,
        string pageLines) =>
        SaveTemporaryOcrScreenshotTextAsync(request, Deserialize<List<LineAndWords>>(pageLines));

    Task<MetadataCollection?> GetMetadataAsync(
        Guid fileId,
        string noOcrServiceName,
        int processRunId);
    
    Task<List<DmsFileIdInformation>> GetDmsFileIdInformationAsync();

    Task<List<DmsFileIdInformation>> GetDmsFileIdInformationAsync(Guid fileId);

    Task AddDmsFileIdInformationAsync(DmsFileIdInformation newDmsFileIdInformation);

    Task<List<DmsExtract>> GetDmsExtractAsync(int skip, int take, string extractType);

    Task<List<Override>> GetOverridesAsync();

    Task SaveDmsFileReaderResultAsync(DmsFileReaderResult dmsFileReaderResult);

    Task<List<DmsFileReaderResult>> GetDmsFileReaderResultsAsync();

    Task SaveImportRunDateAsync(string dataSource);

    Task<string?> GetImportRunDateAsync(string dataSource);
    
    Task<HashSet<string>> GetFirstNamesAsync();
    
    Task<DmsFileData?> GetDmsFileDataAsync(string? licenceNumber);

    /// By licence number, or null if they can't be read all at once.
    Task<Dictionary<string, DmsFileData>?> GetAllDmsFileDataAsync() =>
        Task.FromResult<Dictionary<string, DmsFileData>?>(null);
    
    Task<MetadataCollection?> FilletDocumentAsync(
        string? pdfFileName,
        Guid fileId,
        int processRunId,
        LookupConfiguration lookupConfiguration,
        INoOcrDataExtractorService noOcrDataExtractorService,
        INoOcrPdfDocumentService noOcrPdfDocumentService,
        INoOcrAlternativePdfDocumentService noOcrAlternativePdfDocumentService);

    private static T Deserialize<T>(string json) =>
        JsonSerializer.Deserialize<T>(json, JsonHelper.GetSerializerOptions())!;
}