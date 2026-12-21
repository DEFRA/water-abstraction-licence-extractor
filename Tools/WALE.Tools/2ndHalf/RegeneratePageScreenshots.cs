using WALE.ProcessFile.Core.Configuration;
using WALE.ProcessFile.Core.Helpers;
using WALE.ProcessFile.Core.Interfaces;
using WALE.ProcessFile.Core.Models;
using WALE.ProcessFile.Services.Cache;
using WALE.ProcessFile.Services.Docnet;
using WALE.ProcessFile.Services.Helpers;
using WALE.ProcessFile.Services.Output;
using WALE.ProcessFile.Services.PdfPig;
using WALE.ProcessFile.Services.Services;
using WALE.Tools.Config;

namespace WALE.Tools._2ndHalf;

/// Re-renders page screenshots for files whose PdfPig screenshot holds the Docnet render - a
/// PdfPig folder with no Docnet sibling is the signature. Re-processing does not fix them: on a
/// cache hit the extractor returns before the screenshot step, so only a cold extraction
/// re-renders, and that re-runs OCR and Azure too.
public static class RegeneratePageScreenshots
{
    private static readonly INoOcrPdfDocumentService DocumentService = new PdfPigNoOcrPdfDocumentService();

    private static readonly INoOcrAlternativePdfDocumentService AlternativeDocumentService =
        new DocnetNoOcrAlternativePdfDocumentService();

    /// `fileIdListPath` holds one file id per line, taken from a page-screenshot/ listing: the
    /// ids with a PdfPig entry and no Docnet one. That signature clears as this tool runs.
    public static async Task RunAsync(string fileIdListPath, int processRunId)
    {
        var fileIds = (await File.ReadAllLinesAsync(fileIdListPath))
            .Select(line => line.Trim())
            .Where(line => Guid.TryParse(line, out _))
            .Select(Guid.Parse)
            .Distinct()
            .ToList();

        ConsoleHelper.WriteLine($"Re-rendering screenshots for {fileIds.Count} files");

        var httpClient = HttpHelper.GetResilientHttpClient(
            KeyConfig.ApiBaseUrl,
            300,
            KeyConfig.ApiRequestsPerSecond);

        ICacheService cacheService = new ApiCacheService(httpClient);
        IOutputService outputService = new ApiOutputService(httpClient);
        IFileService fileService = new ApiFileService(httpClient);

        // The file id is the part after "__" in the stored name, so one listing maps every id to
        // its file without a database round trip.
        var filenamesByFileId = (await fileService.GetAllFilesAsync())
            .Select(filename => (filename, id: ExtractFileId(filename)))
            .Where(entry => entry.id != null)
            .GroupBy(entry => entry.id!.Value)
            .ToDictionary(group => group.Key, group => group.First().filename);

        var configuration = new LookupConfiguration(
            [],
            [],
            fileService,
            cacheService,
            outputService,
            null!,
            null!,
            null!,
            null!,
            regionId: 0,
            DateTime.Now);

        var done = 0;
        var skipped = 0;
        var failed = 0;

        foreach (var fileId in fileIds)
        {
            if (!filenamesByFileId.TryGetValue(fileId, out var pdfFilename))
            {
                ConsoleHelper.WriteLine($"SKIP - no file in S3 for {fileId}");
                skipped++;
                continue;
            }

            try
            {
                var pages = await RegenerateAsync(
                    pdfFilename,
                    fileId,
                    outputService,
                    configuration,
                    processRunId);

                done++;
                ConsoleHelper.WriteLine($"{done} of {fileIds.Count} - {pdfFilename} ({pages} pages)");
            }
            catch (Exception exception)
            {
                failed++;
                ConsoleHelper.WriteLine($"FAILED - {pdfFilename} - {exception.Message}");
            }
        }

        ConsoleHelper.WriteLine($"Finished: {done} re-rendered, {skipped} not found, {failed} failed");
    }

    private static async Task<int> RegenerateAsync(
        string pdfFilename,
        Guid fileId,
        IOutputService outputService,
        LookupConfiguration configuration,
        int processRunId)
    {
        var pdfDocument = new PdfDocument(
            pdfFilename,
            fileId,
            // Not from cache: the point is to open the PDF and render it again.
            false,
            null,
            null,
            outputService,
            DocumentService,
            AlternativeDocumentService,
            configuration);

        if (await pdfDocument.OpenInternalDocumentAsync() == null)
        {
            throw new Exception("Could not open the document");
        }

        var pages = pdfDocument.Pages;

        foreach (var page in pages)
        {
            // Writes the missing Docnet object as well as the corrected PdfPig one.
            await outputService.SavePageScreenshotAsync(
                pdfDocument,
                page.Number,
                DocumentService.Name,
                fileId,
                processRunId);
        }

        return pages.Count;
    }

    private static Guid? ExtractFileId(string filename)
    {
        var separator = filename.LastIndexOf("__", StringComparison.Ordinal);

        if (separator < 0)
        {
            return null;
        }

        var candidate = Path.GetFileNameWithoutExtension(filename[(separator + 2)..]);

        return Guid.TryParse(candidate, out var fileId) ? fileId : null;
    }
}
