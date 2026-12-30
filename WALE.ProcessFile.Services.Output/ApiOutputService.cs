using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using SkiaSharp;
using WALE.ProcessFile.Core.Configuration;
using WALE.ProcessFile.Core.Enums;
using WALE.ProcessFile.Core.Helpers;
using WALE.ProcessFile.Core.Interfaces;
using WALE.ProcessFile.Core.Models;
using WALE.ProcessFile.Database.PostgreSQL.Helpers;

namespace WALE.ProcessFile.Services.Output;

public class ApiOutputService(HttpClient httpClient) : IOutputService
{
    public string? OutputFolder { get; set; }
    
    // A 429 is an exhausted retry rather than a first throttle where the client carries
    // GetTooManyRequestsBackoffPolicy, which the pipeline's does and the Tools ones do not.
    // Absence is 204 with an empty body, which stays a success.
    private async Task<string> GetSuccessfulContentAsync(string path)
    {
        var response = await HttpHelper.RateLimiter.Enqueue(() =>
            httpClient.GetAsync(path));

        var content = await response.Content.ReadAsStringAsync();

        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException(
                $"{(int)response.StatusCode} {response.StatusCode} from {path} - "
                + content[..Math.Min(content.Length, 200)]);
        }

        return content;
    }

    public Task SetupAsync()
    {
        return Task.CompletedTask;
    }

    public List<(string ProviderName, string? ImageReference)> GetPageScreenshotReferences(
        int pageNumber,
        string pdfServiceName,
        Guid fileId)
    {
        return ImageReferenceHelper.GetPageScreenshotReferences(pageNumber, pdfServiceName, fileId);
    }

    public async Task<byte[]?> GetPageScreenshotThumbnailAsync(int pageNumber, string pdfServiceName, Guid fileId)
    {
        var path = $"/Extractor/Images/Thumbnail?fileId={fileId}&serviceName={pdfServiceName}&pageNumber={pageNumber}";

        var content = await GetSuccessfulContentAsync(path);
            
        if (string.IsNullOrEmpty(content))
        {
            throw new NullReferenceException("Page screenshot data returned null");
        }

        return JsonSerializer.Deserialize<byte[]?>(content, JsonHelper.GetSerializerOptions())!;
    }

    public async Task<List<byte[]?>> GetPageScreenshotDataAsync(
        int pageNumber,
        string pdfServiceName,
        Guid fileId)
    {
        var path = $"/Extractor/Images/GetPageScreenshot?fileId={fileId}&serviceName={pdfServiceName}&pageNumber={pageNumber}";

        var content = await GetSuccessfulContentAsync(path);
            
        if (string.IsNullOrEmpty(content))
        {
            throw new NullReferenceException("Page screenshot data returned null");
        }

        return JsonSerializer.Deserialize<List<byte[]?>?>(content, JsonHelper.GetSerializerOptions())!;
    }

    public async Task<ProcessRun> StartProcessRunAsync(ProcessRun processRun)
    {
        var path = "/Extractor/ProcessRun/Create";

        var json = JsonSerializer.Serialize(new
        {
            processRun.Description,
            processRun.NumberOfFiles,
            processRun.Status,
            processRun.DocumentType
        }, JsonHelper.GetSerializerOptions());

        var httpContent = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
        var response = await HttpHelper.RateLimiter.Enqueue(() =>
            httpClient.PostAsync(new Uri(httpClient.BaseAddress!, path), httpContent));

        var content = await response.Content.ReadAsStringAsync();
        response.EnsureSuccessStatusCode();

        processRun.ProcessRunId = int.Parse(content);
        return processRun;
    }

    public async Task<ProcessRun> MarkProcessRunCompleteIfCompleteAsync(ProcessRun processRun)
    {
        var path = "/Extractor/ProcessRun/MarkProcessRunCompleteIfComplete";

        var json = JsonSerializer.Serialize(new
        {
            processRun.ProcessRunId,
        }, JsonHelper.GetSerializerOptions());
        
        var httpContent = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
        var response = await HttpHelper.RateLimiter.Enqueue(() =>
            httpClient.PostAsync(new Uri(httpClient.BaseAddress!, path), httpContent));
        response.EnsureSuccessStatusCode();
        
        var content = await response.Content.ReadAsStringAsync();
        var result = JsonSerializer.Deserialize<ProcessRun>(content, JsonHelper.GetSerializerOptions());
        return result!;
    }

    public async Task UpdateProcessRunNameAsync(int processRunId, string? name)
    {
        var path = "/Extractor/ProcessRun/SetProcessRunName";

        var json = JsonSerializer.Serialize(new
        {
            processRunId,
            name
        }, JsonHelper.GetSerializerOptions());

        var httpContent = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
        var response = await HttpHelper.RateLimiter.Enqueue(() =>
            httpClient.PostAsync(new Uri(httpClient.BaseAddress!, path), httpContent));
        response.EnsureSuccessStatusCode();
    }

    public async Task<ProcessRunFile> AddProcessRunFileAsync(ProcessRunFile processRunFile)
    {
        var path = "/Extractor/ProcessRun/AddProcessRunFile";

        var json = JsonSerializer.Serialize(new
        {
            processRunFile.FileName,
            processRunFile.ProcessRunId,
        }, JsonHelper.GetSerializerOptions());
        
        var httpContent = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
        var response = await HttpHelper.RateLimiter.Enqueue(() =>
            httpClient.PostAsync(new Uri(httpClient.BaseAddress!, path), httpContent));
        response.EnsureSuccessStatusCode();

        var content = await response.Content.ReadAsStringAsync();

        processRunFile.ProcessRunFileId = int.Parse(content);
        return processRunFile;
    }

    public async Task<ProcessRunFile> MarkProcessRunFileCompleteAsync(ProcessRunFile processRunFile)
    {
        var path = "/Extractor/ProcessRun/MarkProcessRunFileComplete";

        var json = JsonSerializer.Serialize(new
        {
            processRunFile.ProcessRunFileId,
            processRunFile.FileName,
            processRunFile.ProcessRunId,
        }, JsonHelper.GetSerializerOptions());
        
        var httpContent = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
        var response = await HttpHelper.RateLimiter.Enqueue(() =>
            httpClient.PostAsync(new Uri(httpClient.BaseAddress!, path), httpContent));
        response.EnsureSuccessStatusCode();

        var content = await response.Content.ReadAsStringAsync();

        processRunFile.ProcessRunFileId = int.Parse(content);
        return processRunFile;
    }

    public async Task<ProcessRunFile> ReportErrorProcessRunFileAsync(ProcessRunFile processRunFile)
    {
        var path = "/Extractor/ProcessRun/ReportErrorProcessRunFile";

        var json = JsonSerializer.Serialize(new
        {
            processRunFile.ProcessRunFileId,
            processRunFile.FileName,
            processRunFile.ProcessRunId,
            processRunFile.ErrorMessage,
        }, JsonHelper.GetSerializerOptions());
        
        var httpContent = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
        var response = await HttpHelper.RateLimiter.Enqueue(() =>
            httpClient.PostAsync(new Uri(httpClient.BaseAddress!, path), httpContent));
        response.EnsureSuccessStatusCode();

        var content = await response.Content.ReadAsStringAsync();

        processRunFile.ProcessRunFileId = int.Parse(content);
        return processRunFile;
    }

    public async Task SaveMatchesAsync(List<MatchToSave> matches)
    {
        var path = "/Extractor/Match/SaveMultiple";

        var json = JsonSerializer.Serialize(new
        {
            matches
        }, JsonHelper.GetSerializerOptions());
        
        var httpContent = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
        var response = await HttpHelper.RateLimiter.Enqueue(() =>
            httpClient.PostAsync(new Uri(httpClient.BaseAddress!, path), httpContent));
        response.EnsureSuccessStatusCode();
    }

    public async Task SaveMatchAsync(int matchesResultId, string? labelName, string? labelGroupName, LabelGroupResult data)
    {
        var path = "/Extractor/Match/Save";

        var json = JsonSerializer.Serialize(new
        {
            matchesResultId,
            labelName,
            labelGroupName,
            data = JsonSerializer.Serialize(data, JsonHelper.GetSerializerOptions())
        }, JsonHelper.GetSerializerOptions());
        
        var httpContent = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
        var response = await HttpHelper.RateLimiter.Enqueue(() =>
            httpClient.PostAsync(new Uri(httpClient.BaseAddress!, path), httpContent));
        response.EnsureSuccessStatusCode();
    }

    public async Task<int> SaveStubMatchesResultAsync(string filename, Guid fileId, int processRunId, bool isUpdate = false)
    {
        var path = "/Extractor/MatchResult/SaveStub";

        var json = JsonSerializer.Serialize(new
        {
            filename,
            fileId,
            ProcessRunId = processRunId,
            isUpdate
        }, JsonHelper.GetSerializerOptions());
        
        var httpContent = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
        var response = await HttpHelper.RateLimiter.Enqueue(() =>
            httpClient.PostAsync(new Uri(httpClient.BaseAddress!, path), httpContent));
        response.EnsureSuccessStatusCode();

        var content = await response.Content.ReadAsStringAsync();
        return int.Parse(content);
    }

    public async Task<int> SaveErrorMatchesResultAsync(
        string filename,
        Guid fileId,
        int processRunId,
        string? error,
        bool isUpdate,
        ScrapeStatus status = ScrapeStatus.Error)
    {
        var path = "/Extractor/MatchResult/SaveError";

        var json = JsonSerializer.Serialize(new
        {
            filename,
            fileId,
            processRunId,
            error,
            isUpdate,
            status = status.ToString()
        }, JsonHelper.GetSerializerOptions());
        
        var httpContent = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
        var response = await HttpHelper.RateLimiter.Enqueue(() =>
            httpClient.PostAsync(new Uri(httpClient.BaseAddress!, path), httpContent));
        response.EnsureSuccessStatusCode();

        var content = await response.Content.ReadAsStringAsync();
        return int.Parse(content);
    }

    public async Task<int> SaveMatchResultAsync(MatchesResult matchesResult, Guid fileId, int processRunId, bool isUpdate)
    {
        using var response = await PostMatchResultAsync(
            "/Extractor/MatchResult/Save", matchesResult, fileId, processRunId, isUpdate);

        response.EnsureSuccessStatusCode();
        return int.Parse(await response.Content.ReadAsStringAsync());
    }

    public async Task<int> SaveMatchResultWithMatchesAsync(
        MatchesResult matchesResult,
        Guid fileId,
        int processRunId,
        bool isUpdate)
    {
        using var response = await PostMatchResultAsync(
            "/Extractor/MatchResult/SaveWithMatches", matchesResult, fileId, processRunId, isUpdate);

        // An API deployed before this endpoint existed
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            var matchesResultId = await SaveMatchResultAsync(matchesResult, fileId, processRunId, isUpdate);

            if (matchesResult.Matches != null)
            {
                await SaveMatchesAsync(matchesResult.Matches
                    .Select(match => new MatchToSave
                    {
                        MatchesResultId = matchesResultId,
                        LabelName = match.MatchedLabelName,
                        LabelGroupName = match.LabelGroupName,
                        Data = match
                    })
                    .ToList());
            }

            return matchesResultId;
        }

        response.EnsureSuccessStatusCode();
        return int.Parse(await response.Content.ReadAsStringAsync());
    }

    private Task<HttpResponseMessage> PostMatchResultAsync(
        string path,
        MatchesResult matchesResult,
        Guid fileId,
        int processRunId,
        bool isUpdate)
    {
        var httpContent = HttpHelper.CreateJsonContent(new
        {
            Matches = matchesResult,
            FileId = fileId,
            ProcessRunId = processRunId,
            IsUpdate = isUpdate
        });

        return HttpHelper.RateLimiter.Enqueue(() =>
            httpClient.PostAsync(new Uri(httpClient.BaseAddress!, path), httpContent));
    }
    
    public async Task<List<MatchResultError>> GetProcessRunNonOkFilesAsync(
        int processRunId,
        string? status,
        string? exception,
        int skip,
        int take)
    {
        var path = $"/BFF/ProcessRuns/GetProcessRunNonOkFiles/{processRunId}"
                   + $"?skip={skip}&take={take}"
                   + (string.IsNullOrEmpty(status) ? string.Empty : $"&status={Uri.EscapeDataString(status)}");

        var content = await GetSuccessfulContentAsync(path);

        return JsonSerializer.Deserialize<ProcessRunNonOkFilesResponse>(
            content,
            JsonHelper.GetSerializerOptions())!.Items;
    }

    public async Task<ProcessRunFileCounts> GetProcessRunFileCountsAsync(int processRunId)
    {
        var path = $"/BFF/ProcessRuns/GetProcessRunNonOkFiles/{processRunId}?skip=0&take=0";

        var content = await GetSuccessfulContentAsync(path);

        var result = JsonSerializer.Deserialize<ProcessRunNonOkFilesResponse>(
            content,
            JsonHelper.GetSerializerOptions())!;

        return new ProcessRunFileCounts
        {
            Declared = result.DeclaredFileCount,
            Processed = result.ProcessedFileCount
        };
    }

    public async Task<List<ProcessRunFailureGroup>> GetProcessRunFailureGroupsAsync(int processRunId)
    {
        var path = $"/BFF/ProcessRuns/GetProcessRunNonOkFiles/{processRunId}?skip=0&take=0";

        var content = await GetSuccessfulContentAsync(path);

        return JsonSerializer.Deserialize<ProcessRunNonOkFilesResponse>(
            content,
            JsonHelper.GetSerializerOptions())!.FailureGroups;
    }

    public async Task<List<string>> GetProcessRunFilesWithNoResultAsync(int processRunId)
    {
        var path = $"/BFF/ProcessRuns/GetProcessRunNonOkFiles/{processRunId}?skip=0&take=0";

        var content = await GetSuccessfulContentAsync(path);

        return JsonSerializer.Deserialize<ProcessRunNonOkFilesResponse>(
            content,
            JsonHelper.GetSerializerOptions())!.FilesWithNoResult;
    }

    public async Task<int> GetProcessRunNonOkFilesCountAsync(int processRunId, string? status, string? exception)
    {
        var path = $"/BFF/ProcessRuns/GetProcessRunNonOkFiles/{processRunId}?skip=0&take=0"
                   + (string.IsNullOrEmpty(status) ? string.Empty : $"&status={Uri.EscapeDataString(status)}");

        var content = await GetSuccessfulContentAsync(path);

        return JsonSerializer.Deserialize<ProcessRunNonOkFilesResponse>(
            content,
            JsonHelper.GetSerializerOptions())!.TotalCount;
    }

    public async Task<List<MatchResultSimple>> GetSimpleMatchResults(int processRunId)
    {
        var path = $"/BFF/FileData/GetSimpleMatchResults?processRunId={processRunId}";

        var content = await GetSuccessfulContentAsync(path);

        return JsonSerializer.Deserialize<List<MatchResultSimple>>(
            content,
            JsonHelper.GetSerializerOptions())!;
    }

    public async Task<int> SavePageScreenshotAsync(
        PdfDocument pdfDocument,
        int pageNumber,
        string noOcrServiceName,
        Guid fileId,
        int processRunId)
    {
        var images = await pdfDocument.GetPageAsSkBitmapAsync(pageNumber, noOcrServiceName);

        var byteSize = 0;
        var tasks = new List<Task<int>>();

        try
        {
            foreach (var (providerName, bitmap) in images)
            {
                tasks.Add(SavePageScreenshotTaskAsync(
                    providerName,
                    bitmap,
                    pageNumber,
                    fileId,
                    processRunId));
            }

            foreach (var task in tasks)
            {
                byteSize += await task;
            }
        }
        finally
        {
            foreach (var (_, bitmap) in images)
            {
                bitmap.Dispose();
            }
        }

        return byteSize;
    }

    private async Task<int> SavePageScreenshotTaskAsync(
        string providerName,
        SKBitmap bitmap,
        int pageNumber,
        Guid fileId,
        int processRunId)
    {
        var bytes = await GetAsJpegAsync(bitmap);

        var dtStart = DateTime.UtcNow;
        var path = $"/Extractor/Images/SavePageScreenshot?pageNumber={pageNumber}&noOcrServiceName={providerName}" +
            $"&fileId={fileId}&processRunId={processRunId}";
        
        using var form = new MultipartFormDataContent();
        var imageContent = new ByteArrayContent(bytes, 0, bytes.Length);
        imageContent.Headers.ContentType = MediaTypeHeaderValue.Parse("image/jpeg");
        form.Add(imageContent, "image", "image.jpg");
        
        var response = await HttpHelper.RateLimiter.Enqueue(() =>
            httpClient.PostAsync(new Uri(httpClient.BaseAddress!, path), form));
        response.EnsureSuccessStatusCode();

        var tsDuration = (DateTime.UtcNow - dtStart).TotalMilliseconds.ToString("0.0");

        if (_showAllLogs)
        {
            ConsoleHelper.WriteLine($"INFO - {nameof(ApiOutputService)} - ${nameof(SavePageScreenshotTaskAsync)} API call (P{pageNumber}, {providerName}) took {tsDuration}ms");
        }

        return bytes.Length;
    }

    public Task SavePageScreenshotInternalAsync(
        int pageNumber,
        string noOcrServiceName,
        Guid fileId,
        byte[] data,
        int processRunId)
    {
        throw new NotImplementedException();
    }

    private static async Task<byte[]> GetAsJpegAsync(SKBitmap bitmap, int quality = 60)
    {
        using var image = SKImage.FromBitmap(bitmap);

        if (image == null)
        {
            throw new FileNotFoundException("Could not load image");
        }
        
        using var data = image.Encode(SKEncodedImageFormat.Jpeg, quality);

        if (data == null)
        {
            throw new FileNotFoundException("Could not encode image");
        }
        
        await using var stream = new MemoryStream();
        data.SaveTo(stream);
        
        await stream.FlushAsync();

        stream.Position = 0;
        var bytes = stream.ToArray();
        stream.Close();

        return bytes;
    }

    public async Task SaveAllPagesTextAsync(
        List<DocumentLine> documentLines,
        Guid fileId,
        string noOcrServiceName,
        int processRunId)
    {
        var path = "/Extractor/NoOcr/SaveAllPagesText";

        var json = JsonSerializer.Serialize(new
        {
            documentLines = JsonSerializer.Serialize(documentLines, JsonHelper.GetSerializerOptions()),
            fileId,
            noOcrServiceName,
            processRunId
        }, JsonHelper.GetSerializerOptions());
        
        var httpContent = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
        var response = await HttpHelper.RateLimiter.Enqueue(() =>
            httpClient.PostAsync(new Uri(httpClient.BaseAddress!, path), httpContent));
        response.EnsureSuccessStatusCode();
    }
    
    public async Task<List<ProcessRun>> GetProcessRunsAsync()
    {
        var path = "/BFF/ProcessRuns/GetProcessRuns";
        
        var response = await HttpHelper.RateLimiter.Enqueue(() =>
            httpClient.GetAsync(new Uri(httpClient.BaseAddress!, path)));
        response.EnsureSuccessStatusCode();

        var content = await response.Content.ReadAsStringAsync();

        var processRuns = JsonSerializer.Deserialize<List<ProcessRun>>(content, JsonHelper.GetSerializerOptions());

        if (processRuns == null)
        {
            throw new FileNotFoundException("Could not load processRuns");
        }
        
        return processRuns;
    }
    
    public async Task<List<ProcessRun>> GetAllProcessRunsAsync()
    {
        var path = "/BFF/ProcessRuns/GetAllProcessRuns";
        
        var response = await HttpHelper.RateLimiter.Enqueue(() =>
            httpClient.GetAsync(new Uri(httpClient.BaseAddress!, path)));
        response.EnsureSuccessStatusCode();

        var content = await response.Content.ReadAsStringAsync();

        var processRuns = JsonSerializer.Deserialize<List<ProcessRun>>(content, JsonHelper.GetSerializerOptions());
        
        if (processRuns == null)
        {
            throw new FileNotFoundException("Could not load processRuns");
        }
        
        return processRuns;
    }

    public async Task<MatchesResult?> GetMatchesResultAsync(int matchesResultId)
    {
        var path = $"/BFF/FileData/GetMatchesResultByMatchesResultId?matchesResultId={matchesResultId}";

        var content = await GetSuccessfulContentAsync(path);

        return string.IsNullOrEmpty(content)
            ? null
            : JsonSerializer.Deserialize<MatchesResult>(content, JsonHelper.GetSerializerOptions())!;
    }

    public Task<MatchesResult?> GetMatchesResultAsync(Guid fileId)
    {
        throw new NotImplementedException();
    }

    public async Task<MatchesResult?> GetMatchesResultAsync(Guid fileId, int processRunId)
    {
        var path = $"/BFF/FileData/GetMatchesResult?fileId={fileId}&processRunId={processRunId}";

        var content = await GetSuccessfulContentAsync(path);

        return string.IsNullOrEmpty(content)
            ? null
            : JsonSerializer.Deserialize<MatchesResult>(content, JsonHelper.GetSerializerOptions())!;
    }

    public async Task SaveThumbnailAsync(Guid fileId)
    {
        var thumbnailGeneratorUrl = $"/Extractor/Images/Thumbnail?fileId={fileId}&pageNumber=1&serviceName=PdfPig";

        var bytes = await HttpHelper.RateLimiter.Enqueue(() =>
            httpClient.GetByteArrayAsync(new Uri(httpClient.BaseAddress!, thumbnailGeneratorUrl)));
        
        const string uploadUrl = "/Extractor/Images/Upload";

        using var form = new MultipartFormDataContent();
        var fileContent = new StreamContent(new MemoryStream(bytes));
        fileContent.Headers.ContentType = MediaTypeHeaderValue.Parse("image/jpeg");

        var s3Filename = $"thumbnail_{fileId.ToString().ToLower()}.jpg";
        form.Add(fileContent, "file", s3Filename);
            
        var response = await HttpHelper.RateLimiter.Enqueue(() =>
            httpClient.PutAsync(uploadUrl, form));
            
        var responseStr = await response.Content.ReadAsStringAsync();
        response.EnsureSuccessStatusCode();
    }

    public async Task SavePageScreenshotThumbnailAsync(int pageNumber, string serviceName, Guid fileId, byte[] thumbnail, int processRunId)
    {
        var dtStart = DateTime.UtcNow;
        var path = $"/Extractor/Images/SavePageScreenshotThumbnail?pageNumber={pageNumber}&noOcrServiceName={serviceName}" +
                   $"&fileId={fileId}&processRunId={processRunId}";
        
        using var form = new MultipartFormDataContent();
        var imageContent = new ByteArrayContent(thumbnail, 0, thumbnail.Length);
        imageContent.Headers.ContentType = MediaTypeHeaderValue.Parse("image/jpeg");
        form.Add(imageContent, "image", "image.jpg");
        
        var response = await HttpHelper.RateLimiter.Enqueue(() =>
            httpClient.PostAsync(new Uri(httpClient.BaseAddress!, path), form));
        response.EnsureSuccessStatusCode();

        var tsDuration = (DateTime.UtcNow - dtStart).TotalMilliseconds.ToString("0.0");

        if (_showAllLogs)
        {
            ConsoleHelper.WriteLine($"INFO - {nameof(ApiOutputService)} - ${nameof(SavePageScreenshotThumbnailAsync)} API call (P{pageNumber}, {serviceName}) took {tsDuration}ms");
        }
    }
    
    public async Task UpdateProcessRunByLicenceNumbersAsync(int processRunId, string[] licenceNumbers)
    {
        var path =
            $"/BFF/ProcessRuns/UpdateProcessRunByLicenceNumbers/{processRunId}";

        var json = JsonSerializer.Serialize(
            licenceNumbers,
            JsonHelper.GetSerializerOptions());

        using var httpContent = new StringContent(
            json,
            Encoding.UTF8,
            "application/json");

        using var response = await HttpHelper.RateLimiter.Enqueue(
            () => httpClient.PostAsync(
                new Uri(httpClient.BaseAddress!, path),
                httpContent));

        response.EnsureSuccessStatusCode();
    }

    public async Task UpdateProcessRunListProjectionAsync(int processRunId)
    {
        var path = $"/BFF/ProcessRuns/UpdateProcessRunListProjection/{processRunId}";

        var response = await HttpHelper.RateLimiter.Enqueue(() =>
            httpClient.GetAsync(path));
        response.EnsureSuccessStatusCode();
    }

    private static bool _showAllLogs = false;
}