using System.Text.Json;
using SkiaSharp;
using WALE.ProcessFile.Core.Configuration;
using WALE.ProcessFile.Core.Constants;
using WALE.ProcessFile.Core.Enums;
using WALE.ProcessFile.Core.Helpers;
using WALE.ProcessFile.Core.Interfaces;
using WALE.ProcessFile.Core.Models;
using WALE.ProcessFile.Database.PostgreSQL.Helpers;

namespace WALE.ProcessFile.Services.Output;

public class DatabaseOutputService(
    IDatabaseReadService databaseReadService,
    IDatabaseWriteService databaseWriteService,
    IImageService imageService,
    bool saveToMatchTable = true) : IOutputService
{
    public string? OutputFolder { get; set; } = null;

    public Task SetupAsync()
    {
        // Nothing to do in this case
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
        var s3Key = ImageReferenceHelper.GetPageScreenshotThumbnailS3Key(fileId, pdfServiceName, pageNumber);

        return await imageService.DownloadAsync(s3Key)
            ?? await databaseReadService.GetPageScreenshotThumbnailAsync(pageNumber, fileId, pdfServiceName);
    }

    public async Task<List<byte[]?>> GetPageScreenshotDataAsync(int pageNumber, string pdfServiceName, Guid fileId)
    {
        var requested = await GetPageScreenshotAsync(pageNumber, fileId, pdfServiceName);
        var docnet = await GetPageScreenshotAsync(pageNumber, fileId, GeneralConstants.DocnetExtractorServiceName);

        return
        [
            requested,
            docnet
        ];
    }

    private async Task<byte[]?> GetPageScreenshotAsync(int pageNumber, Guid fileId, string noOcrServiceName)
    {
        var s3Key = ImageReferenceHelper.GetPageScreenshotS3Key(fileId, noOcrServiceName, pageNumber);

        return await imageService.DownloadAsync(s3Key)
            ?? await databaseReadService.GetPageScreenshotAsync(pageNumber, fileId, noOcrServiceName);
    }

    public Task<ProcessRun> StartProcessRunAsync(ProcessRun processRun)
    {
        return databaseWriteService.AddProcessRunAsync(processRun);
    }

    public Task<ProcessRun> MarkProcessRunCompleteIfCompleteAsync(ProcessRun processRun)
    {
        return databaseWriteService.MarkProcessRunCompleteIfCompleteAsync(processRun);
    }

    public Task UpdateProcessRunNameAsync(int processRunId, string? name)
    {
        return databaseWriteService.UpdateProcessRunNameAsync(processRunId, name);
    }

    public Task<ProcessRunFile> AddProcessRunFileAsync(ProcessRunFile processRunFile)
    {
        return databaseWriteService.AddProcessRunFileAsync(processRunFile);
    }

    public Task<ProcessRunFile> MarkProcessRunFileCompleteAsync(ProcessRunFile processRunFile)
    {
        return databaseWriteService.CompleteProcessRunFileAsync(processRunFile);
    }

    public Task<ProcessRunFile> ReportErrorProcessRunFileAsync(ProcessRunFile processRunFile)
    {
        return databaseWriteService.ReportErrorProcessRunFileAsync(processRunFile);
    }
    
    public async Task SaveMatchesAsync(List<MatchToSave> matches)
    {
        if (!saveToMatchTable)
        {
            return;
        }

        var tasks = new List<Task>();

        foreach (var match in matches)
        {
            tasks.Add(SaveMatchAsync(match.MatchesResultId, match.LabelName, match.LabelGroupName, match.Data!));

            if (tasks.Count == 5)
            {
                await Task.WhenAll(tasks);
                tasks.Clear();
            }
        }

        await Task.WhenAll(tasks);
        tasks.Clear();
    }

    public Task SaveMatchAsync(int matchesResultId, string? labelName, string? labelGroupName, LabelGroupResult data)
    {
        if (!saveToMatchTable)
        {
            return Task.CompletedTask;
        }

        var matchStr = JsonSerializer.Serialize(data, JsonHelper.GetSerializerOptions());
        return SaveMatchAsync(matchesResultId, labelName, labelGroupName, matchStr);
    }

    public Task SaveMatchAsync(int matchesResultId, string? labelName, string? labelGroupName, string data)
    {
        return saveToMatchTable
            ? databaseWriteService.SaveMatchAsync(matchesResultId, labelName, labelGroupName, data)
            : Task.CompletedTask;
    }

    public Task<int> SaveStubMatchesResultAsync(string filename, Guid fileId, int processRunId, bool isUpdate = false)
    {
        return databaseWriteService.SaveStubMatchesResultAsync(filename, fileId, processRunId, isUpdate);
    }

    public Task<int> SaveErrorMatchesResultAsync(
        string filename,
        Guid fileId,
        int processRunId,
        string? error,
        bool isUpdate,
        ScrapeStatus status = ScrapeStatus.Error)
    {
        return databaseWriteService.SaveErrorMatchesResultAsync(filename, fileId, processRunId, error, isUpdate, status);
    }

    public Task<int> SaveMatchResultAsync(MatchesResult matchesResult, Guid fileId, int processRunId, bool isUpdate)
    {
        var matchesResultStr = JsonSerializer.Serialize(matchesResult, JsonHelper.GetSerializerOptions());

        return SaveMatchResultAsync(matchesResultStr, fileId, processRunId, isUpdate);
    }

    public Task<int> SaveMatchResultAsync(string matchesResult, Guid fileId, int processRunId, bool isUpdate)
    {
        return databaseWriteService.SaveMatchesResultAsync(matchesResult, fileId, processRunId, isUpdate);
    }

    public Task<int> SaveMatchResultWithMatchesAsync(
        MatchesResult matchesResult,
        Guid fileId,
        int processRunId,
        bool isUpdate)
    {
        var matchesResultStr = JsonSerializer.Serialize(matchesResult, JsonHelper.GetSerializerOptions());

        return SaveMatchResultWithMatchesAsync(matchesResultStr, fileId, processRunId, isUpdate);
    }

    public async Task<int> SaveMatchResultWithMatchesAsync(
        string matchesResult,
        Guid fileId,
        int processRunId,
        bool isUpdate)
    {
        var matchesResultId = await databaseWriteService.SaveMatchesResultAsync(
            matchesResult,
            fileId,
            processRunId,
            isUpdate);

        if (!saveToMatchTable)
        {
            return matchesResultId;
        }

        // Each match is already in the JSON above, so is cut out of it rather than serialised again
        using var document = JsonDocument.Parse(matchesResult);

        if (!document.RootElement.TryGetProperty("matches", out var matches)
            || matches.ValueKind != JsonValueKind.Array
            || matches.GetArrayLength() == 0)
        {
            return matchesResultId;
        }

        var matchesToSave = matches
            .EnumerateArray()
            .Select(match => (
                GetStringOrNull(match, "matchedLabelName"),
                GetStringOrNull(match, "labelGroupName"),
                match.GetRawText()))
            .ToList();

        await databaseWriteService.SaveMatchesAsync(matchesResultId, matchesToSave);

        return matchesResultId;
    }

    // Nulls are left out of the JSON
    private static string? GetStringOrNull(JsonElement element, string propertyName)
    {
        return element.TryGetProperty(propertyName, out var value) ? value.GetString() : null;
    }
    
    public Task<List<MatchResultError>> GetProcessRunNonOkFilesAsync(
        int processRunId,
        string? status,
        string? exception,
        int skip,
        int take)
    {
        return databaseReadService.GetProcessRunNonOkFilesAsync(
            processRunId, status, exception, skip, take);
    }

    public Task<int> GetProcessRunNonOkFilesCountAsync(int processRunId, string? status, string? exception)
    {
        return databaseReadService.GetProcessRunNonOkFilesCountAsync(processRunId, status, exception);
    }

    public Task<List<ProcessRunFailureGroup>> GetProcessRunFailureGroupsAsync(int processRunId)
    {
        return databaseReadService.GetProcessRunFailureGroupsAsync(processRunId);
    }

    public Task<List<string>> GetProcessRunFilesWithNoResultAsync(int processRunId)
    {
        return databaseReadService.GetProcessRunFilesWithNoResultAsync(processRunId);
    }

    public Task<ProcessRunFileCounts> GetProcessRunFileCountsAsync(int processRunId)
    {
        return databaseReadService.GetProcessRunFileCountsAsync(processRunId);
    }

    public async Task<List<MatchResultSimple>> GetSimpleMatchResults(int processRunId)
    {
        return await databaseReadService.GetSimpleMatchResults(processRunId);
    }

    public async Task<int> SavePageScreenshotAsync(
        PdfDocument pdfDocument,
        int pageNumber,
        string noOcrServiceName,
        Guid fileId,
        int processRunId)
    {
        var images = await pdfDocument.GetPageAsSkBitmapAsync(pageNumber, noOcrServiceName);

        try
        {
            foreach (var (providerName, bitmap) in images)
            {
                var bytes = await GetAsJpegAsync(bitmap);

                await SavePageScreenshotInternalAsync(
                    pageNumber,
                    providerName,
                    fileId,
                    bytes,
                    processRunId);
            }

            return images.Sum(i => i.Bitmap.ByteCount);
        }
        finally
        {
            foreach (var (_, bitmap) in images)
            {
                bitmap.Dispose();
            }
        }
    }

    public async Task SavePageScreenshotInternalAsync(
        int pageNumber,
        string noOcrServiceName,
        Guid fileId,
        byte[] data,
        int processRunId)
    {
        var s3Key = ImageReferenceHelper.GetPageScreenshotS3Key(fileId, noOcrServiceName, pageNumber);
        await imageService.UploadAsync(s3Key, new MemoryStream(data), "image/jpeg");
    }

    public Task SaveAllPagesTextAsync(List<DocumentLine> documentLines, Guid fileId, string noOcrServiceName,
        int processRunId)
    {
        var documentLinesStr = JsonSerializer.Serialize(documentLines, JsonHelper.GetSerializerOptions());
        return SaveAllPagesTextAsync(documentLinesStr, fileId, noOcrServiceName, processRunId);
    }

    public Task SaveAllPagesTextAsync(string documentLines, Guid fileId, string noOcrServiceName, int processRunId)
    {
        return databaseWriteService.SaveAllPagesTextAsync(documentLines, fileId, noOcrServiceName, processRunId);
    }
    
    public Task<List<ProcessRun>> GetProcessRunsAsync()
    {
        return databaseReadService.GetProcessRunsAsync();
    }

    public Task<List<ProcessRun>> GetAllProcessRunsAsync()
    {
        return databaseReadService.GetAllProcessRunsAsync();
    }

    public Task<MatchesResult?> GetMatchesResultAsync(int matchesResultId)
    {
        return databaseReadService.GetMatchesResult(matchesResultId);
    }

    public Task<MatchesResult?> GetMatchesResultAsync(Guid fileId)
    {
        return databaseReadService.GetMatchesResult(fileId);
    }

    public Task<MatchesResult?> GetMatchesResultAsync(Guid fileId, int processRunId)
    {
        return databaseReadService.GetMatchesResult(fileId, processRunId);
    }

    public Task SaveThumbnailAsync(Guid fileId)
    {
        return Task.CompletedTask;
    }

    public Task SavePageScreenshotThumbnailAsync(int pageNumber, string serviceName, Guid fileId, byte[] thumbnail,
        int processRunId)
    {
        var s3Key = ImageReferenceHelper.GetPageScreenshotThumbnailS3Key(fileId, serviceName, pageNumber);
        return imageService.UploadAsync(s3Key, new MemoryStream(thumbnail), "image/jpeg");
    }

    public Task UpdateProcessRunByLicenceNumbersAsync(int processRunId, string[] licenceNumbers)
    {
        throw new NotImplementedException();
    }

    public Task UpdateProcessRunListProjectionAsync(int processRunId)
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
}