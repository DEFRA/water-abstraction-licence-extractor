using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using WALE.ProcessFile.Core.Configuration;
using WALE.ProcessFile.Core.Exceptions;
using WALE.ProcessFile.Core.Helpers;
using WALE.ProcessFile.Core.Interfaces;
using WALE.ProcessFile.Core.Models;
using WALE.ProcessFile.Core.Models.Dms;
using WALE.ProcessFile.Core.Models.NoOcrService;
using WALE.ProcessFile.Core.Models.OcrService;
using WALE.ProcessFile.Database.PostgreSQL.Helpers;

namespace WALE.ProcessFile.Services.Cache;

/// <param name="httpClient"></param>
/// <param name="loadDmsFileIdsUpFront">
/// Fetches the DMS history of every file on the first lookup, rather than a request for each file. Worth it for a
/// process that handles many files, but not for one that handles a file at a time.
/// </param>
public class ApiCacheService(HttpClient httpClient, bool loadDmsFileIdsUpFront = false) : ICacheService
{
    private readonly Lock _dmsFileIdsLock = new();
    private Task<ConcurrentDictionary<Guid, ImmutableList<DmsFileIdInformation>>?>? _dmsFileIds;

    public string? CacheFolderOrUrl { get; set; } = httpClient.BaseAddress?.ToString();

    
    public Task SetupAsync()
    {
        return Task.CompletedTask;
    }
    
    public async Task ClearCacheAsync(Guid fileId)
    {
        var path = $"/Extractor/Cache/ClearSingle?fileId={fileId}";
       
        var httpContent = new StringContent("{}", System.Text.Encoding.UTF8, "application/json");
        var response = await HttpHelper.RateLimiter.Enqueue(() =>
            httpClient.PostAsync(new Uri(httpClient.BaseAddress!, path), httpContent));
        
        response.EnsureSuccessStatusCode();
    }

    public async Task ClearCacheAsync()
    {
        var path = "/Extractor/Cache/ClearAll";
       
        var httpContent = new StringContent("{}", System.Text.Encoding.UTF8, "application/json");
        var response = await HttpHelper.RateLimiter.Enqueue(() =>
            httpClient.PostAsync(new Uri(httpClient.BaseAddress!, path), httpContent));
        
        response.EnsureSuccessStatusCode();
    }

    public async Task<byte[]> DeflateImageAsync(
        Guid fileId,
        int imageNumber,
        int pageNumber,
        int processRunId,
        string extension,
        string serviceName)
    {
        var path = $"/Extractor/Images/DeflateImage?fileId={fileId}"
           + $"&imageNumber={imageNumber}&pageNumber={pageNumber}"
           + $"&processRunId={processRunId}&extension={extension}&serviceName={serviceName}";
        
        var response = await HttpHelper.RateLimiter.Enqueue(() =>
            httpClient.GetAsync(path));
        response.EnsureSuccessStatusCode();

        return await response.Content.ReadAsByteArrayAsync();
    }

    public Task<string> GetImageReferenceAsync(int pageNumber, int imageNumber, Guid fileId, string extension, string serviceName,
        int? width = null, int? height = null)
    {
        return Task.FromResult(
            ImageReferenceHelper.GetImageReference(pageNumber, imageNumber, fileId, extension));
    }

    public async Task<byte[]?> GetImageBytesAsync(OcrServiceImageDataCacheRequest request)
    {
        var path = $"/Extractor/Images/GetImage?pageNumber={request.PageNumber}"
           + $"&imageNumber={request.ImageNumber}&fileId={request.FileId}"
           + $"&noOcrServiceName={request.NoOcrServiceName}&extension={request.Extension}";

        var response = await HttpHelper.RateLimiter.Enqueue(() =>
            httpClient.GetAsync(path));
        
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsByteArrayAsync();
    }

    public async Task<List<ImageDetails>>
        GetImagesAsync(OcrServiceImageDataCacheRequest request)
    {
        var path = $"/Extractor/Images/GetAll?fileId={request.FileId}&noOcrServiceName={request.NoOcrServiceName}";
        
        var response = await HttpHelper.RateLimiter.Enqueue(() =>
            httpClient.GetAsync(path));
        
        response.EnsureSuccessStatusCode();

        var content = await response.Content.ReadAsStringAsync();
        return JsonSerializer.Deserialize<List<ImageDetails>>(
            content,
            JsonHelper.GetSerializerOptions())!;
    }

    public Task<string> GetNoOcrPageReferenceAsync(NoOcrServicePageCacheRequest request)
    {
        return Task.FromResult(
            ImageReferenceHelper.GetNoOcrPageReferenceAsync(
                request.FileId!,
                request.NoOcrServiceName!,
                request.PageNumber));
    }

    public Task<string?> GetNoOcrPagesMetadataAsync(NoOcrServiceMetadataCacheRequest request)
    {
        throw new NotImplementedException();
    }

    public Task<string?> GetNoOcrImagesMetadataAsync(NoOcrServiceMetadataCacheRequest request)
    {
        throw new NotImplementedException();
    }

    public Task<Dictionary<int, string>?> GetNoOcrAllPagesTextLinesAsync(NoOcrServiceMetadataCacheRequest request)
    {
        throw new NotImplementedException();
    }
    
    private static readonly TimeSpan AllOcrTextTimeToLive = TimeSpan.FromMinutes(2);

    public async Task<Dictionary<string, string>> GetAllOcrTextAsync(OcrServiceAllTextCacheRequest request)
    {
        var path = $"/Extractor/Ocr/GetAllText?fileId={request.FileId}"
            + $"&ocrServiceName={request.OcrServiceName}";

        var response = await HttpHelper.RateLimiter.Enqueue(() =>
            httpClient.GetAsync(path));

        response.EnsureSuccessStatusCode();

        return await HttpHelper.ReadJsonAsync<Dictionary<string, string>>(response) ?? [];
    }

    /// A warm container processes many files in turn, so entries are per file and short-lived.
    /// Safe to hold for the file: the OCR services use what this returns only when the document
    /// itself came from cache, so a save during the run cannot be read back stale.
    private Task<Dictionary<string, string>> GetAllOcrTextCachedAsync(Guid fileId, string? ocrServiceName) =>
        ReferenceDataCache.GetAsync(
            $"{nameof(ApiCacheService)}.AllOcrText|{httpClient.BaseAddress}|{fileId}|{ocrServiceName}",
            AllOcrTextTimeToLive,
            () => GetAllOcrTextAsync(
                new OcrServiceAllTextCacheRequest
                {
                    FileId = fileId,
                    OcrServiceName = ocrServiceName
                }));

    public async Task<string?> GetOcrImageTextAsync(OcrServiceImageTextCacheRequest request)
    {
        var allText = await GetAllOcrTextCachedAsync(request.FileId, request.OcrServiceName);

        return allText.GetValueOrDefault(
            OcrServiceAllTextCacheRequest.ImageKey(request.PageNumber, request.ImageNumber));
    }

    public async Task<string?> GetOcrScreenshotTextAsync(OcrServiceImageTextCacheRequest request)
    {
        var allText = await GetAllOcrTextCachedAsync(request.FileId, request.OcrServiceName);

        return allText.GetValueOrDefault(
            OcrServiceAllTextCacheRequest.ScreenshotKey(request.PageNumber));
    }

    public async Task<List<LineAndWords>> GetAndSaveTemporaryOcrImageTextAsync(OcrServiceImageTextCacheRequest request)
    {
        var path = $"/Extractor/Ocr/GetAndSaveTemporaryImageText?pageNumber={request.PageNumber}"
            + $"&imageNumber={request.ImageNumber}&fileId={request.FileId}"
            + $"&ocrServiceName={request.OcrServiceName}&processRunId={request.ProcessRunId}";

        var response = await HttpHelper.RateLimiter.Enqueue(() =>
            httpClient.GetAsync(path));
        
        var content = await response.Content.ReadAsStringAsync();
        response.EnsureSuccessStatusCode();

        return JsonSerializer.Deserialize<List<LineAndWords>>(content, JsonHelper.GetSerializerOptions())!;
    }

    public async Task<List<LineAndWords>> GetAndSaveTemporaryOcrScreenshotTextAsync(OcrServiceImageTextCacheRequest request)
    {
        var path = $"/Extractor/Ocr/GetAndSaveTemporaryScreenshotText?pageNumber={request.PageNumber}"
            + $"&fileId={request.FileId}"
            + $"&ocrServiceName={request.OcrServiceName}&processRunId={request.ProcessRunId}";

        var response = await HttpHelper.RateLimiter.Enqueue(() =>
            httpClient.GetAsync(path));
        
        var content = await response.Content.ReadAsStringAsync();
        response.EnsureSuccessStatusCode();

        return JsonSerializer.Deserialize<List<LineAndWords>>(content, JsonHelper.GetSerializerOptions())!;
    }

    public async Task<int> SaveImageOnPageAsync(
        byte[] bytes,
        int width,
        int height,
        Guid fileId,
        string noOcrServiceName,
        int imageNumber,
        int pageNumber,
        string extension,
        int processRunId)
    {
        //var dtStart = DateTime.UtcNow;
        var path = $"/Extractor/Images/SaveImageOnPage?width={width}&height={height}&fileId={fileId}" +
            $"&noOcrServiceName={noOcrServiceName}&imageNumber={imageNumber}&pageNumber={pageNumber}" +
            $"&extension={extension}&processRunId={processRunId}";

        var contentType = extension.Equals("png", StringComparison.OrdinalIgnoreCase)
            ? "image/png"
            : "image/jpeg";
        
        using var form = new MultipartFormDataContent();
        var imageContent = new ByteArrayContent(bytes, 0, bytes.Length);
        imageContent.Headers.ContentType = MediaTypeHeaderValue.Parse(contentType);
        form.Add(imageContent, "image", $"image.{extension}");

        var response = await HttpHelper.RateLimiter.Enqueue(() =>
            httpClient.PostAsync(new Uri(httpClient.BaseAddress!, path), form));
        response.EnsureSuccessStatusCode();

        var content = await response.Content.ReadAsStringAsync();

        //var tsDuration = (DateTime.UtcNow - dtStart).TotalMilliseconds.ToString("0.0");
        //ConsoleHelper.WriteLine(
        //    $"SaveImageOnPageAsync API call (P{pageNumber}, {noOcrServiceName}) took {tsDuration}ms");

        return int.Parse(content);
    }

    public async Task<Dictionary<string, object>?> SaveNoOcrPagesMetadataAsync(
        NoOcrServiceMetadataCacheRequest request,
        List<Dictionary<string, object>> pagesMetadata)
    {
        var path = "/Extractor/NoOcr/SaveNoOcrPagesMetadata";
        var pagesMetadataJson = JsonSerializer.Serialize(pagesMetadata, JsonHelper.GetSerializerOptions());
        
        var json = JsonSerializer.Serialize(new
        {
            request.FileId,
            request.NoOcrServiceName,
            request.ProcessRunId,
            pageLines = pagesMetadataJson
        }, JsonHelper.GetSerializerOptions());
        
        var httpContent = new StringContent(json, Encoding.UTF8, "application/json");
        var response = await HttpHelper.RateLimiter.Enqueue(() =>
            httpClient.PostAsync(new Uri(httpClient.BaseAddress!, path), httpContent));
        response.EnsureSuccessStatusCode();

        var responseContent = await response.Content.ReadAsStringAsync();
        var responseJson = JsonSerializer.Deserialize<Dictionary<string, object>>(
            responseContent,
            JsonHelper.GetSerializerOptions());
        
        return responseJson!;
    }

    public async Task SaveNoOcrImagesMetadataAsync(NoOcrServiceMetadataCacheRequest request, ImageMetadata imagesMetadata)
    {
        var path = "/Extractor/NoOcr/SaveNoOcrImagesMetadata";

        var json = JsonSerializer.Serialize(new
        {
            request.FileId,
            request.NoOcrServiceName,
            request.ProcessRunId,
            ImagesMetadata = JsonSerializer.Serialize(imagesMetadata, JsonHelper.GetSerializerOptions())
        }, JsonHelper.GetSerializerOptions());
        
        var httpContent = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
        var response = await HttpHelper.RateLimiter.Enqueue(() =>
            httpClient.PostAsync(new Uri(httpClient.BaseAddress!, path), httpContent));
        response.EnsureSuccessStatusCode();
    }

    /// Page text runs to hundreds of kilobytes, so the batch is split to stay inside the
    /// request size limit that GET 413s already show is real.
    private const int MaxBatchedPageLinesBytes = 4 * 1024 * 1024;

    public async Task<Dictionary<int, string>> SaveNoOcrPagesTextLinesAsync(
        List<(NoOcrServicePageCacheRequest Request, string PageLines)> pages)
    {
        var returnDictionary = new Dictionary<int, string>();
        
        var batch = new List<(NoOcrServicePageCacheRequest Request, string PageLines)>();
        var batchBytes = 0;

        foreach (var page in pages)
        {
            returnDictionary.Add(page.Request.PageNumber, page.PageLines);
            
            if (batch.Count > 0 && batchBytes + page.PageLines.Length > MaxBatchedPageLinesBytes)
            {
                // Push what's already there (not including this page)
                await PostPagesTextLinesAsync(batch);
                
                // Reset batch
                batch = [];
                batchBytes = 0;
            }

            batch.Add(page);
            batchBytes += page.PageLines.Length;
        }

        if (batch.Count > 0)
        {
            await PostPagesTextLinesAsync(batch);
        }

        return returnDictionary;
    }

    private async Task PostPagesTextLinesAsync(
        List<(NoOcrServicePageCacheRequest Request, string PageLines)> pages)
    {
        var path = "/Extractor/NoOcr/SaveMultipleNoOcrPageTextLines";

        var json = JsonSerializer.Serialize(new
        {
            pages = pages.Select(page => new
            {
                page.Request.FileId,
                page.Request.PageNumber,
                page.Request.NoOcrServiceName,
                page.Request.ProcessRunId,
                pageLines = page.PageLines
            })
        }, JsonHelper.GetSerializerOptions());

        var httpContent = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
        var response = await HttpHelper.RateLimiter.Enqueue(() =>
            httpClient.PostAsync(new Uri(httpClient.BaseAddress!, path), httpContent));
        response.EnsureSuccessStatusCode();
    }

    public async Task<NoOcrServicePageCacheRequest> SaveNoOcrPageTextLinesAsync(
        NoOcrServicePageCacheRequest request,
        string pageLines)
    {
        var path = "/Extractor/NoOcr/SaveNoOcrPageTextLines";

        var json = JsonSerializer.Serialize(new
        {
            request.FileId,
            request.PageNumber,
            request.NoOcrServiceName,
            request.ProcessRunId,
            pageLines
        }, JsonHelper.GetSerializerOptions());
        
        var httpContent = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
        var response = await HttpHelper.RateLimiter.Enqueue(() =>
            httpClient.PostAsync(new Uri(httpClient.BaseAddress!, path), httpContent));
        response.EnsureSuccessStatusCode();

        return request;
    }

    public async Task SaveOcrImageTextAsync(OcrServiceImageTextCacheRequest request, string pageLines)
    {
        var path = "/Extractor/Ocr/SaveOcrImageText";

        var json = JsonSerializer.Serialize(new
        {
            request.FileId,
            request.OcrServiceName,
            request.ProcessRunId,
            request.PageNumber,
            request.ImageNumber,
            PageLines = pageLines
        }, JsonHelper.GetSerializerOptions());
        
        var httpContent = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
        var response = await HttpHelper.RateLimiter.Enqueue(() =>
            httpClient.PostAsync(new Uri(httpClient.BaseAddress!, path), httpContent));
        response.EnsureSuccessStatusCode();
    }

    public async Task SaveOcrImageTextAsync(OcrServiceImageTextCacheRequest request, List<LineAndWords> pageLines)
    {
        var path = "/Extractor/Ocr/SaveOcrImageText";

        var json = JsonSerializer.Serialize(new
        {
            request.FileId,
            request.OcrServiceName,
            request.ProcessRunId,
            request.PageNumber,
            request.ImageNumber,
            PageLines = JsonSerializer.Serialize(pageLines, JsonHelper.GetSerializerOptions())
        }, JsonHelper.GetSerializerOptions());
        
        var httpContent = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
        var response = await HttpHelper.RateLimiter.Enqueue(() =>
            httpClient.PostAsync(new Uri(httpClient.BaseAddress!, path), httpContent));
        response.EnsureSuccessStatusCode();
    }

    public async Task SaveOcrScreenshotTextAsync(OcrServiceImageTextCacheRequest request, string pageLines)
    {
        var path = "/Extractor/Ocr/SaveOcrScreenshotText";
        
        var json = JsonSerializer.Serialize(new
        {
            request.FileId,
            request.PageNumber,
            request.ImageNumber,
            request.OcrServiceName,
            request.ProcessRunId,
            PageLines = pageLines
        }, JsonHelper.GetSerializerOptions());
        
        var httpContent = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
        var response = await HttpHelper.RateLimiter.Enqueue(() =>
            httpClient.PostAsync(new Uri(httpClient.BaseAddress!, path), httpContent));
        response.EnsureSuccessStatusCode();
    }

    public async Task SaveOcrScreenshotTextAsync(OcrServiceImageTextCacheRequest request, List<LineAndWords> pageLines)
    {
        var path = "/Extractor/Ocr/SaveOcrScreenshotText";

        var json = JsonSerializer.Serialize(new
        {
            request.FileId,
            request.PageNumber,
            request.ImageNumber,
            request.OcrServiceName,
            request.ProcessRunId,
            PageLines = JsonSerializer.Serialize(pageLines, JsonHelper.GetSerializerOptions())
        }, JsonHelper.GetSerializerOptions());
        
        var httpContent = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
        var response = await HttpHelper.RateLimiter.Enqueue(() =>
            httpClient.PostAsync(new Uri(httpClient.BaseAddress!, path), httpContent));
        response.EnsureSuccessStatusCode();
    }

    public async Task SaveTemporaryOcrImageTextAsync(
        OcrServiceImageTextCacheRequest request,
        List<LineAndWords> pageLines)
    {
        var path = "/Extractor/Ocr/SaveTemporaryOcrImageText";

        var json = JsonSerializer.Serialize(new
        {
            request.PageNumber,
            request.ImageNumber,
            request.FileId,
            request.OcrServiceName,
            request.ProcessRunId,
            Text = JsonSerializer.Serialize(pageLines, JsonHelper.GetSerializerOptions())
        }, JsonHelper.GetSerializerOptions());
        
        var httpContent = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
        var response = await HttpHelper.RateLimiter.Enqueue(() =>
            httpClient.PostAsync(new Uri(httpClient.BaseAddress!, path), httpContent));
        response.EnsureSuccessStatusCode();
    }

    public async Task SaveTemporaryOcrScreenshotTextAsync(
        OcrServiceImageTextCacheRequest request,
        List<LineAndWords> pageLines)
    {
        var path = "/Extractor/Ocr/SaveTemporaryOcrScreenshotText";

        var json = JsonSerializer.Serialize(new
        {
            request.PageNumber,
            request.FileId,
            request.OcrServiceName,
            request.ProcessRunId,
            Text = JsonSerializer.Serialize(pageLines, JsonHelper.GetSerializerOptions())
        }, JsonHelper.GetSerializerOptions());
        
        var httpContent = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
        var response = await HttpHelper.RateLimiter.Enqueue(() =>
            httpClient.PostAsync(new Uri(httpClient.BaseAddress!, path), httpContent));
        response.EnsureSuccessStatusCode();
    }

    public async Task<MetadataCollection?> GetMetadataAsync(Guid fileId, string noOcrServiceName, int processRunId)
    {
        var path = $"/Extractor/Metadata/Get?fileId={fileId}&noOcrServiceName={noOcrServiceName}";

        var response = await HttpHelper.RateLimiter.Enqueue(() =>
            httpClient.GetAsync(path));

        // A 429 or 500 body deserialises into a MetadataCollection with every property null, and
        // the caller reads a non-null return as a cache hit - so the miss has to be returned here.
        if (!response.IsSuccessStatusCode)
        {
            ConsoleHelper.WriteLine($"WARNING - {nameof(ApiCacheService)} - "
                + $"{(int)response.StatusCode} getting metadata for {fileId}, treating as a miss");

            return null;
        }

        var content = await response.Content.ReadAsStringAsync();

        var metadata = !string.IsNullOrEmpty(content)
            ? JsonSerializer.Deserialize<MetadataCollection?>(content, JsonHelper.GetSerializerOptions())
            : null;

        return metadata?.PagesMetadata == null ? null : metadata;
    }
    
    public async Task<List<DmsFileIdInformation>> GetDmsFileIdInformationAsync()
    {
        var path = "/Extractor/Dms/GetFileIds";

        using var response = await HttpHelper.RateLimiter.Enqueue(() =>
            httpClient.GetAsync(path));
        response.EnsureSuccessStatusCode();

        return (await HttpHelper.ReadJsonAsync<List<DmsFileIdInformation>>(response))!;
    }

    public async Task<List<DmsFileIdInformation>> GetDmsFileIdInformationAsync(Guid fileId)
    {
        if (loadDmsFileIdsUpFront && await GetAllDmsFileIdsAsync() is { } dmsFileIds)
        {
            return dmsFileIds.TryGetValue(fileId, out var history) ? history.ToList() : [];
        }

        var path = $"/Extractor/Dms/GetFileIdInformation?fileId={fileId}";

        var response = await HttpHelper.RateLimiter.Enqueue(() =>
            httpClient.GetAsync(path));
        response.EnsureSuccessStatusCode();

        var content = await response.Content.ReadAsStringAsync();
        return JsonSerializer.Deserialize<List<DmsFileIdInformation>>(
            content,
            JsonHelper.GetSerializerOptions())!;
    }
    
    private Task<ConcurrentDictionary<Guid, ImmutableList<DmsFileIdInformation>>?> GetAllDmsFileIdsAsync()
    {
        lock (_dmsFileIdsLock)
        {
            return _dmsFileIds ??= LoadAsync();
        }

        async Task<ConcurrentDictionary<Guid, ImmutableList<DmsFileIdInformation>>?> LoadAsync()
        {
            try
            {
                return new ConcurrentDictionary<Guid, ImmutableList<DmsFileIdInformation>>(
                    (await GetDmsFileIdInformationAsync())
                        .GroupBy(information => information.FileId)
                        .ToDictionary(group => group.Key, group => group.ToImmutableList()));
            }
            catch (Exception exception)
            {
                // Not fatal, as they can still be looked up one at a time
                ConsoleHelper.WriteLine($"WARNING - {nameof(ApiCacheService)} - could not get all DMS file ids, "
                    + $"looking up each file instead - {exception.Message}");

                return null;
            }
        }
    }

    public async Task<Dictionary<string, DmsFileData>?> GetAllDmsFileDataAsync()
    {
        using var response = await HttpHelper.RateLimiter.Enqueue(() =>
            httpClient.GetAsync("/Extractor/Dms/GetAllFileData"));

        // An API deployed before this endpoint existed
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        response.EnsureSuccessStatusCode();
        return await HttpHelper.ReadJsonAsync<Dictionary<string, DmsFileData>>(response);
    }

    public async Task<DmsFileData?> GetDmsFileDataAsync(string? licenceNumber)
    {
        var path = $"/Extractor/Dms/GetFileData?licenceNumber={licenceNumber}";
        
        var response = await HttpHelper.RateLimiter.Enqueue(() =>
            httpClient.GetAsync(new Uri(httpClient.BaseAddress!, path)));
        
        var content = await response.Content.ReadAsStringAsync();
        response.EnsureSuccessStatusCode();
        
        if (string.IsNullOrEmpty(content))
        {
            return null;
        }
        
        return JsonSerializer.Deserialize<DmsFileData>(
            content,
            JsonHelper.GetSerializerOptions())!;
    }

    public async Task AddDmsFileIdInformationAsync(DmsFileIdInformation newDmsFileIdInformation)
    {
        var path = "/Extractor/Dms/AddFileIdInformation";
        var json = JsonSerializer.Serialize(newDmsFileIdInformation, JsonHelper.GetSerializerOptions());

        var httpContent = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
        var response = await HttpHelper.RateLimiter.Enqueue(() =>
            httpClient.PostAsync(new Uri(httpClient.BaseAddress!, path), httpContent));
        response.EnsureSuccessStatusCode();

        if (loadDmsFileIdsUpFront && await GetAllDmsFileIdsAsync() is { } dmsFileIds)
        {
            dmsFileIds.AddOrUpdate(
                newDmsFileIdInformation.FileId,
                _ => [newDmsFileIdInformation],
                (_, history) => history.Add(newDmsFileIdInformation));
        }
    }

    public async Task<List<DmsExtract>> GetDmsExtractAsync(int skip, int take, string extractType)
    {
        var path = $"/Extractor/Dms/GetExtract?skip={skip}&take={take}&extractType={extractType}";

        var response = await HttpHelper.RateLimiter.Enqueue(() =>
            httpClient.GetAsync(path));
        response.EnsureSuccessStatusCode();

        var content = await response.Content.ReadAsStringAsync();
        return JsonSerializer.Deserialize<List<DmsExtract>>(
            content,
            JsonHelper.GetSerializerOptions())!;
    }

    public async Task<List<Override>> GetOverridesAsync()
    {
        var path = "/Extractor/Override/GetAll";

        var response = await HttpHelper.RateLimiter.Enqueue(() =>
            httpClient.GetAsync(path));
        response.EnsureSuccessStatusCode();

        var content = await response.Content.ReadAsStringAsync();
        return JsonSerializer.Deserialize<List<Override>>(
            content,
            JsonHelper.GetSerializerOptions())!;
    }

    public async Task SaveDmsFileReaderResultAsync(DmsFileReaderResult dmsFileReaderResult)
    {
        var path = "/Extractor/Dms/SaveDmsFileReaderResult";
        var json = JsonSerializer.Serialize(dmsFileReaderResult, JsonHelper.GetSerializerOptions());
        
        var httpContent = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
        var response = await HttpHelper.RateLimiter.Enqueue(() =>
            httpClient.PostAsync(new Uri(httpClient.BaseAddress!, path), httpContent));
        response.EnsureSuccessStatusCode();
    }

    public async Task<List<DmsFileReaderResult>> GetDmsFileReaderResultsAsync()
    {
        var path = "/Extractor/Dms/GetDmsFileReaderResults";

        var response = await HttpHelper.RateLimiter.Enqueue(() =>
            httpClient.GetAsync(path));
        response.EnsureSuccessStatusCode();

        var content = await response.Content.ReadAsStringAsync();
        return JsonSerializer.Deserialize<List<DmsFileReaderResult>>(
            content,
            JsonHelper.GetSerializerOptions())!;
    }

    public async Task SaveImportRunDateAsync(string dataSource)
    {
        var path = "/Extractor/Import/SaveDate";
        var json = JsonSerializer.Serialize(new
        {
            DataSource = dataSource
        }, JsonHelper.GetSerializerOptions());
        
        var httpContent = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
        var response = await HttpHelper.RateLimiter.Enqueue(() =>
            httpClient.PostAsync(new Uri(httpClient.BaseAddress!, path), httpContent));
        response.EnsureSuccessStatusCode();
    }

    public async Task<string?> GetImportRunDateAsync(string dataSource)
    {
        var path = "/Extractor/Import/GetDate";

        var response = await HttpHelper.RateLimiter.Enqueue(() =>
            httpClient.GetAsync(path));
        response.EnsureSuccessStatusCode();

        return await response.Content.ReadAsStringAsync();
    }
    
    public Task<HashSet<string>> GetFirstNamesAsync()
    {
        return ReferenceDataCache.GetAsync(
            $"{nameof(ApiCacheService)}.FirstNames|{httpClient.BaseAddress}",
            ReferenceDataCache.DefaultTimeToLive,
            FetchFirstNamesAsync);
    }

    private async Task<HashSet<string>> FetchFirstNamesAsync()
    {
        var dtStart = DateTime.UtcNow;
        ConsoleHelper.WriteLine($"INFO - {nameof(ApiCacheService)} - Started getting first names");
        
        var path = "/Extractor/FirstNames/GetAll";

        var response = await HttpHelper.RateLimiter.Enqueue(() =>
            httpClient.GetAsync(path));
        response.EnsureSuccessStatusCode();

        var content = await response.Content.ReadAsStringAsync();
        
        var hashSet = JsonSerializer.Deserialize<HashSet<string>>(
            content,
            JsonHelper.GetSerializerOptions())!; 
        
        var tsDuration = (DateTime.UtcNow - dtStart).TotalSeconds;
        ConsoleHelper.WriteLine($"INFO - {nameof(ApiCacheService)} - Finished getting {hashSet.Count} first names in {tsDuration} seconds");
        
        return hashSet;
    }
    
    public async Task<MetadataCollection?> FilletDocumentAsync(
        string? pdfFileName,
        Guid fileId,
        int processRunId,
        LookupConfiguration lookupConfiguration,
        INoOcrDataExtractorService noOcrDataExtractorService,
        INoOcrPdfDocumentService noOcrPdfDocumentService,
        INoOcrAlternativePdfDocumentService noOcrAlternativePdfDocumentService)
    {
        const string path = "/Extractor/Licence/FilletDocument";
        var dtStart = DateTime.UtcNow;

        var json = JsonSerializer.Serialize(
            new
            {
                pdfFileName,
                fileId,
                lookupConfiguration.RegionId,
                processRunId,
                lookupConfiguration.SkipFileWhenMoreThenPages,
                lookupConfiguration.SkipFileWhenMoreThenImages
            },
            JsonHelper.GetSerializerOptions());

        using var httpContent = new StringContent(
            json,
            Encoding.UTF8,
            "application/json");

        using var response = await HttpHelper.RateLimiter.Enqueue(
            () => httpClient.PostAsync(
                new Uri(httpClient.BaseAddress!, path),
                httpContent));
        
        // 422 is a deliberate skip. Rethrowing the original type puts it in front of the caller's
        // existing TooManyPages/TooManyImages handling, which records a skip rather than a fatal.
        if (response.StatusCode == HttpStatusCode.UnprocessableEntity)
        {
            var skipped = await HttpHelper.ReadJsonAsync<FilletSkippedResponse>(response);

            switch (skipped?.Reason)
            {
                case FilletSkippedResponse.TooManyPages:
                    throw new TooManyPagesException(
                        "Too many pages in this file - it is being skipped",
                        skipped.NumberOfPages);

                case FilletSkippedResponse.TooManyImages:
                    throw new TooManyImagesException(
                        "Too many images on this page (in this file) - it is being skipped",
                        skipped.NumberOfImages,
                        skipped.NumberOfPages);

                case FilletSkippedResponse.Truncated:
                    throw new TruncatedDocumentException(
                        skipped.Detail ?? $"{pdfFileName} is an incomplete upload");
            }
        }

        // On failure the body is the API's own plain-text message, not JSON, so the status has to
        // be checked before anything tries to deserialise it.
        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException(
                $"{(int)response.StatusCode} filleting {pdfFileName}: {await response.Content.ReadAsStringAsync()}");
        }

        var responseDeserialised = await HttpHelper.ReadJsonAsync<FilletDocumentResponse>(response);

        var tsDuration = DateTime.UtcNow - dtStart;
        ConsoleHelper.WriteLine($"INFO - {nameof(ApiCacheService)} - {nameof(FilletDocumentAsync)} for " +
            $"{pdfFileName} responded '{responseDeserialised?.Result}', took {tsDuration.TotalMilliseconds}ms");

        return responseDeserialised!.Metadata;
    }
}