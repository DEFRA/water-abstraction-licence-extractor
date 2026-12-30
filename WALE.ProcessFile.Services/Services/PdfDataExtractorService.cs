using System.Data;
using System.Text.RegularExpressions;
using WALE.ProcessFile.Core.Configuration;
using WALE.ProcessFile.Core.Constants;
using WALE.ProcessFile.Core.Enums;
using WALE.ProcessFile.Core.Exceptions;
using WALE.ProcessFile.Core.Helpers;
using WALE.ProcessFile.Core.Interfaces;
using WALE.ProcessFile.Core.Models;
using WALE.ProcessFile.Core.Models.Dms;
using WALE.ProcessFile.Core.Models.OcrService;
using WALE.ProcessFile.Services.Formats;
using WALE.ProcessFile.Services.Helpers;
using WALE.ProcessFile.Services.Models;

namespace WALE.ProcessFile.Services.Services;

public class PdfDataExtractorService(
    INoOcrDataExtractorService noOcrDataExtractorService,
    IEnumerable<IOcrDataExtractorService> ocrDataExtractorServices,
    ICacheService cacheService,
    IOutputService outputService,
    INoOcrPdfDocumentService noOcrPdfDocumentService,
    INoOcrAlternativePdfDocumentService noOcrAlternativePdfDocumentService,
    IMessageQueueService  apiMessageQueueService,
    int id = -1,
    string documentType = "AbstractionLicence") : IPdfDataExtractorService
{
    public int Id { get; set; } = id;
    public bool InUse { get; set; } = false;
    private string Name => noOcrPdfDocumentService.Name!;
    
    public async Task<(bool StopExecution, bool? AlreadySaved, MatchesResult? Item)> GetMatchesAsync(
        string pdfFileName,
        DmsFileData dmsDataForFile,
        LookupConfiguration configuration,
        List<string> previouslyParsedFiles,
        int processRunId)
    {
        if (pdfFileName.Split('/').Length > 1)
        {
            Console.WriteLine($"WARNING - {nameof(PdfDataExtractorService)} - Pdf file name should not contain full path");
            pdfFileName = FileHelper.GetFilenameWithExtension(pdfFileName)!;
        }

        if (configuration.UseLockExclusivity)
        {
            var (stopExecution, matchesResult) = await CheckExclusiveAccess(
                dmsDataForFile,
                configuration.RegionId,
                pdfFileName,
                processRunId,
                configuration.CurrentLockRetryCount,
                configuration.LockInProcess);

            if (stopExecution)
            {
                return (true, null, null);
            }

            var reclaimingTransientError =
                matchesResult?.Status == ScrapeStatus.TransientError;

            if (matchesResult != null && !reclaimingTransientError)
            {
                return (false, true, matchesResult);
            }

            ConsoleHelper.WriteLine($"INFO - {nameof(PdfDataExtractorService)} - Save stub matches result (took out lock" +
                $"{(reclaimingTransientError ? ", reclaiming TransientError" : string.Empty)}) for {dmsDataForFile.FileId}");
            
            await outputService.SaveStubMatchesResultAsync(
                pdfFileName,
                dmsDataForFile.FileId,
                processRunId,
                isUpdate: reclaimingTransientError);
        }

        try
        {
            return (false, false, await GetMatchesInternalAsync(
                pdfFileName,
                dmsDataForFile.FileId,
                configuration,
                previouslyParsedFiles,
                processRunId));
        }
        catch (Exception ex)
        {
            // A threshold skip is deliberate and the caller already logs it, so saving a row here
            // as well counts a skipped file as a failed one.
            if (ex is TooManyPagesException or TooManyImagesException)
            {
                throw;
            }

            // Transient (e.g. OCR throttling): leave the row reclaimable so the queue's retry of this
            // message re-OCRs the file. Anything else is terminal for this run, as before.
            var status = ex is OcrServiceTransientException
                ? ScrapeStatus.TransientError
                : ScrapeStatus.Error;

            await outputService.SaveErrorMatchesResultAsync(
                pdfFileName,
                dmsDataForFile.FileId,
                processRunId,
                ex.ToString(),
                configuration.UseLockExclusivity,
                status);

            throw;
        }
    }

    public async Task SaveMatchResultAsync(MatchesResult matchesResult, Guid fileId, int processRunId, bool isUpdate)
    {
        var matchResultId = await outputService.SaveMatchResultAsync(
            matchesResult,
            fileId,
            processRunId,
            isUpdate);

        matchesResult.MatchesResultId = matchResultId;
        var dtStartSaveMatches = DateTime.Now;

        if (matchesResult.Matches == null)
        {
            return;
        }

        var matches = matchesResult.Matches
            .Select(match => new MatchToSave
            {
                MatchesResultId = matchResultId,
                LabelName = match.MatchedLabelName,
                LabelGroupName = match.LabelGroupName,
                Data = match
            })
            .ToList();

        await outputService.SaveMatchesAsync(matches);

        var saveDuration = (DateTime.Now - dtStartSaveMatches).TotalMilliseconds;
        ConsoleHelper.WriteLine(
            $"INFO - {nameof(PdfDataExtractorService)} - Saved {matches.Count} matches {fileId} in {saveDuration}ms at {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
    }

    private async Task<(bool ShouldStopExecution, MatchesResult? Item)> CheckExclusiveAccess(
        DmsFileData dmsDataForFile,
        int regionId,
        string pdfFileName,
        int processRunId,
        int currentLockRetryCount,
        bool lockInProcess)
    {
        const int maxLockRetries = 5;
        
        if (currentLockRetryCount > maxLockRetries)
        {
            return (true, null);
        }
        
        var existingLicenceInRun = await
            outputService.GetMatchesResultAsync(dmsDataForFile.FileId, processRunId);
        
        if (existingLicenceInRun == null)
        {
            return (false ,null);
        }
        
        if (existingLicenceInRun.Status != ScrapeStatus.InProgress)
        {
            return (false, existingLicenceInRun);
        }
        
        const int delayInSeconds = 5;        
        
        if (lockInProcess)
        {
            existingLicenceInRun = await
                outputService.GetMatchesResultAsync(dmsDataForFile.FileId, processRunId);

            ConsoleHelper.WriteLine($"INFO - {nameof(PdfDataExtractorService)} - Waiting for {dmsDataForFile.FileId}");
            
            const int maxWaitTimeSeconds = 50;
            var maxFinishDateTime = DateTime.Now.AddSeconds(maxWaitTimeSeconds);
            
            while (existingLicenceInRun?.Status == ScrapeStatus.InProgress
                && DateTime.Now <= maxFinishDateTime)
            {
                await Task.Delay(delayInSeconds * 1000);
                ConsoleHelper.WriteLine($"INFO - {nameof(PdfDataExtractorService)} - Waiting again for {dmsDataForFile.FileId}");
                
                existingLicenceInRun = await
                    outputService.GetMatchesResultAsync(dmsDataForFile.FileId, processRunId);
            }

            if (existingLicenceInRun?.Status != ScrapeStatus.InProgress)
            {
                ConsoleHelper.WriteLine($"INFO - {nameof(PdfDataExtractorService)} - Lock now released for {dmsDataForFile.FileId}");
                return (false, existingLicenceInRun);
            }
            
            ConsoleHelper.WriteLine($"ERROR - {nameof(PdfDataExtractorService)} - Gave up waiting for lock to be released for {dmsDataForFile.FileId}");
            return (true, null);
        }
    
        const int inProcessDelayInMilliseconds = 1000;
        await Task.Delay(inProcessDelayInMilliseconds);
        
        await apiMessageQueueService.AddToFileProcessQueue(
            new FileProcessSingleRequest
            {
                DelayInSeconds = delayInSeconds,
                DestinationFileName = dmsDataForFile.DestinationFileName,
                DmsPath = dmsDataForFile.DmsPath,
                FileId = dmsDataForFile.FileId,
                FilePath = pdfFileName,
                PermitNumber = dmsDataForFile.PermitNumber,
                ProcessRunId = processRunId,
                RegionId = regionId,
                RequestedAt = DateTime.Now,
                LockRetryCount = currentLockRetryCount + 1,
                DocumentType = documentType
            });

        return (true, null);
    }

    /// A cached document returns before its screenshots are rendered, so a page that falls back
    /// to them can find none stored - locally about one cached file in ten holds any. The render
    /// is kept, so this cost is paid once per page and not on later runs.
    private async Task EnsurePageScreenshotExistsAsync(
        PdfDocument pdfDocument,
        int pageNumber,
        int processRunId)
    {
        try
        {
            var stored = await outputService.GetPageScreenshotDataAsync(
                pageNumber,
                GeneralConstants.PdfPigDataExtractorServiceName,
                pdfDocument.FileId);

            if (stored.Any(bytes => bytes is { Length: > 0 }))
            {
                return;
            }
        }
        catch (Exception exception)
        {
            ConsoleHelper.WriteLine($"INFO - {nameof(PdfDataExtractorService)} - could not read a stored "
                + $"screenshot for page {pageNumber} - {exception.Message}");
        }

        try
        {
            await outputService.SavePageScreenshotAsync(
                pdfDocument,
                pageNumber,
                GeneralConstants.PdfPigDataExtractorServiceName,
                pdfDocument.FileId,
                processRunId);

            ConsoleHelper.WriteLine($"INFO - {nameof(PdfDataExtractorService)} - rendered the missing "
                + $"screenshot for page {pageNumber} - {pdfDocument.PdfFilename}");
        }
        catch (Exception exception)
        {
            // The page still has its embedded images to fall back on, so a failure here is not fatal.
            ConsoleHelper.WriteLine($"ERROR - {nameof(PdfDataExtractorService)} - could not render a "
                + $"screenshot for page {pageNumber} - {exception.Message}");
        }
    }

    private async Task<MatchesResult> GetMatchesInternalAsync(
        string pdfFileName,
        Guid fileId,
        LookupConfiguration configuration,
        List<string> previouslyParsedPaths,
        int processRunId)
    {
        if (fileId == Guid.Empty)
        {
            ConsoleHelper.WriteLine($"ERROR - {nameof(PdfDataExtractorService)} - File Id is empty for {pdfFileName}");
            throw new Exception("FileId is empty");
        }
        
        var returnResult = new MatchesResult
        {
            Filename = pdfFileName,
            MatchesResultId = -1,
            FileId = fileId,
            RegionCode = configuration.RegionId,
            Status = ScrapeStatus.Ok,
            ServicesUsed =
            [
                noOcrDataExtractorService.Name,
                GeneralConstants.DocnetExtractorServiceName
            ] // TODO, tidy this up
        };
        
        var dtStart = DateTime.Now;
        var additionalInformationStore = new Dictionary<string, object?>();
        
        var pdfDocument = await noOcrDataExtractorService.GetPdfDocumentAsync(
            pdfFileName,
            fileId,
            outputService,
            cacheService,
            noOcrPdfDocumentService,
            noOcrAlternativePdfDocumentService,
            configuration,
            processRunId,
            true);

        if (pdfDocument == null)
        {
            returnResult.ErrorMessage = "Could not open pdf document";
            ConsoleHelper.WriteLine($"ERROR - {nameof(PdfDataExtractorService)} - Could not open pdf document '{pdfFileName}'");
            
            return returnResult;
        }
        
        var durationMs = (DateTime.Now - dtStart).TotalMilliseconds;
        
        if (pdfDocument.FromCache)
        {
            ConsoleHelper.WriteLine(
                $"DEBUG - {nameof(PdfDataExtractorService)} - Getting pdf document from cache. " +
                $"Took {durationMs}ms - {pdfDocument.PdfFilename}");
        }
        else
        {
            var sizeKb = ((pdfDocument.SizeBytes ?? -1) / 1024.0).ToString("0.0");
            
            ConsoleHelper.WriteLine(
                $"DEBUG - {nameof(PdfDataExtractorService)} - Getting pdf document from s3. " +
                $"Size = {sizeKb}kb." +
                $"Took {durationMs}ms - {pdfDocument.PdfFilename}");            
        }
        
        if (pdfDocument.DocumentLines == null)
        {
            throw new Exception($"ERROR - {nameof(PdfDataExtractorService)} - TextLines hasn't been initialized");
        }
        
        if (pdfDocument.ImagesMetadata == null)
        {
            throw new Exception($"ERROR - {nameof(PdfDataExtractorService)} - ImagesMetadata hasn't been initialized");
        }
        
        dtStart = DateTime.Now;

        returnResult.NumberOfPages = pdfDocument.Pages.Count;
        returnResult.Pages = pdfDocument.Pages;
        
        var isOcr = false;

        List<DocumentLine>? documentLines = null;
        var documentTables = new List<DocumentTable>();

        var allLabels = configuration
            .Labels
            .SelectMany(label => label.Labels)
            .ToList();
        
        var needsToParseStructuredTables = allLabels
            .Any(label => label.LayoutExtractor is LayoutExtractor.TableBased
                or LayoutExtractor.LetterBasedAndTableBased
                && label.LayoutExtractorTableShape is LayoutExtractorTableShape.Default
                    or LayoutExtractorTableShape.Structured);
        
        var needsToParseUnstructuredTables = allLabels
            .Any(label => label.LayoutExtractor is LayoutExtractor.TableBased
                or LayoutExtractor.LetterBasedAndTableBased
                && label.LayoutExtractorTableShape is LayoutExtractorTableShape.Unstructured);

        var needsToParseText = allLabels
            .Any(label => label.LayoutExtractor is LayoutExtractor.Default
                or LayoutExtractor.LetterBased
                or LayoutExtractor.LetterBasedAndTableBased);
        
        if (needsToParseStructuredTables)
        {
            if (configuration.StructuredTableExtractorService == null)
            {
                throw new NoNullAllowedException(
                    $"{nameof(configuration.StructuredTableExtractorService)} cannot be null when config requires structured tables");
            }
            
            var structuredDocumentTables =
                await configuration.StructuredTableExtractorService.GetTablesAsync(
                    pdfDocument,
                    fileId,
                    processRunId);
            
            foreach (var table in structuredDocumentTables)
            {
                table.TableType = DocumentTableType.Structured;
            }
            
            documentTables.AddRange(structuredDocumentTables);
        }
        
        if (needsToParseUnstructuredTables)
        {
            if (configuration.UnstructuredTableExtractorService == null)
            {
                throw new NoNullAllowedException(
                    $"{nameof(configuration.UnstructuredTableExtractorService)} cannot be null when config requires unstructured tables");
            }
            
            var unstructuredDocumentTables =
                await configuration.UnstructuredTableExtractorService.GetTablesAsync(
                    pdfDocument,
                    fileId,
                    processRunId);
            
            foreach (var table in unstructuredDocumentTables)
            {
                table.TableType = DocumentTableType.Unstructured;
            }
            
            documentTables.AddRange(unstructuredDocumentTables);
        }
        
        if (needsToParseText)
        {
            documentLines = pdfDocument.DocumentLines;
        }
        
        var labelGroupMatches = await GetLabelGroupMatchesAsync(
            documentLines,
            documentTables,
            configuration.Labels,
            isOcr,
            noOcrDataExtractorService.Name,
            previouslyParsedPaths,
            configuration.RegionId,
            processRunId,
            configuration,
            additionalInformationStore);

        ConsoleHelper.WriteLine(
            $"DEBUG - {nameof(PdfDataExtractorService)} - Getting digital text label matches took {(DateTime.Now - dtStart).TotalMilliseconds}ms" +
            $" - {pdfDocument.PdfFilename}");
        
        // De-dupe
        var newLabelGroupMatches = new List<LabelGroupResult>();

        foreach (var labelGroupMatch in labelGroupMatches)
        {
            var exists = newLabelGroupMatches.Any(lgm =>
                lgm.LabelGroupName == labelGroupMatch.LabelGroupName
                && DataHelper.GetFirstLineTextFromMatch(lgm) == DataHelper.GetFirstLineTextFromMatch(labelGroupMatch));

            if (exists)
            {
                continue;
            }
            
            newLabelGroupMatches.Add(labelGroupMatch);
        }

        labelGroupMatches = newLabelGroupMatches;
        dtStart = DateTime.Now;

        if (!needsToParseText)
        {
            returnResult.Matches = labelGroupMatches;
            return returnResult;
        }
        
        var allImagesInDocument = await cacheService.GetImagesAsync(
            new OcrServiceImageDataCacheRequest
            {
                FileId = fileId,
                NoOcrServiceName = Name
            });

        ConsoleHelper.WriteLine(
            $"DEBUG - {nameof(PdfDataExtractorService)} - Getting all images in document metadata took {(DateTime.Now - dtStart).TotalMilliseconds}ms" +
            $" - {pdfDocument.PdfFilename}");
        
        const int minimumWordsPerPage = 75;
        var wordsPerPage = (int)Math.Ceiling(
            pdfDocument.DocumentLines.SelectMany(l => l.Columns).Sum(c => c.Words.Count)
            / (double)pdfDocument.Pages.Count);

        var isLikelyTextFile = wordsPerPage >= minimumWordsPerPage;
        var totalPagesToProcess = pdfDocument.ImagesMetadata!.Pages.Count;
        
        if (!isLikelyTextFile
            && returnResult.Pages.Count > configuration.MaxPagesToProcessWhenOcrNeeded)
        {
            totalPagesToProcess = configuration.MaxPagesToProcessWhenOcrNeeded;
        }
        
        // Some PDFs have a text component but are mainly scans (not sure how this has come about)
        // So we need to work out if it's predominately a text file (and there are no big images), we don't need to go off and do image lookups
        if (isLikelyTextFile)
        {
            // There are no images - we have finished with looking at text only
            if (allImagesInDocument.Count == 0)
            {
                returnResult.Matches = labelGroupMatches;
                return returnResult;
            }

            var anyImageLargeEnoughToBePageScan = false;

            const int maxPagesToDetermineIfScan = 3;

            var maxPagesToLookAt = totalPagesToProcess;
            if (maxPagesToLookAt > maxPagesToDetermineIfScan)
            {
                maxPagesToLookAt = maxPagesToDetermineIfScan;
            }

            for (var pageNumber = 1; pageNumber <= maxPagesToLookAt; pageNumber++)
            {
                var page = pdfDocument.ImagesMetadata.Pages
                    .Single(p => p.Number == pageNumber);
                
                for (var imageNumber = 1; imageNumber <= page.Images.Count; imageNumber++)
                {
                    var image = allImagesInDocument
                        .FirstOrDefault(i => i.pageNumber == pageNumber && i.imageNumber == imageNumber);

                    if (image == null)
                    {
                        ConsoleHelper.WriteLine($"WARNING - {nameof(PdfDataExtractorService)} - image not " +
                            $"found, P{page.Number} I{imageNumber} {fileId}");
                        
                        continue;
                    }
                    
                    if (!IsPageScan(image.width, image.height))
                    {
                        continue;
                    }

                    anyImageLargeEnoughToBePageScan = true;
                    break;
                }
                
                if (anyImageLargeEnoughToBePageScan)
                {
                    break;
                }
            }
            
            if (!anyImageLargeEnoughToBePageScan)
            {
                returnResult.Matches = labelGroupMatches;
                return returnResult;
            }
        }

        var unmatchedOrMoreWantedLabelLookups =
            GetUnmatchedOrMoreWantedLabels(configuration.Labels, labelGroupMatches, false);
        
        if (unmatchedOrMoreWantedLabelLookups.Count == 0)
        {
            returnResult.Matches = labelGroupMatches;
            return returnResult;
        }

        returnResult.ScannedFile = true;
        isOcr = true;

        if ((DateTime.Now - dtStart).TotalMilliseconds >= 1000)
        {
            ConsoleHelper.WriteLine(
                $"INFO - {nameof(PdfDataExtractorService)} - Checking digital text stuff took {(DateTime.Now - dtStart).TotalMilliseconds}ms" +
                $" - {pdfDocument.PdfFilename}");
        }

        var foundDocumentLines = new List<DocumentLine>();
        
        for (var pageNumber = 1; pageNumber <= totalPagesToProcess; pageNumber++)
        {
            dtStart = DateTime.Now;
            
            var page = pdfDocument.ImagesMetadata.Pages
                .Single(p => p.Number == pageNumber);
           
            var breakPageLoop = false;

            var pageImages = page.Images.ToList(); // They are ordered earlier
            var servicesUsed = new Dictionary<string, double>();
            
            if (pageImages.Count > 10)
            {
                ConsoleHelper.WriteLine($"INFO - Page {pageNumber} had more then 10 images, swapping to screenshot" +
                    $" - {pdfDocument.PdfFilename}");

                await EnsurePageScreenshotExistsAsync(pdfDocument, pageNumber, processRunId);

                pageImages = page.ScreenshotReferences
                    .Select(sr => sr.ImageReference)
                    .ToList()!;

                foreach (var pageImage in pageImages)
                {
                    var extension = pageImage.Split('.').Last();
                    
                    allImagesInDocument.Insert(0, new ImageDetails
                    {
                        pageNumber = pageNumber,
                        imageNumber = 1,
                        extension = extension,
                        width = 2000,
                        height = 2000
                    });   
                }
            }

            for (var imageNumber = 1; imageNumber <= pageImages.Count; imageNumber++)
            {
                var imageReference = pageImages[imageNumber - 1];

                if (imageReference.Contains("-error-", StringComparison.OrdinalIgnoreCase))
                {
                    Console.WriteLine($"INFO - {nameof(PdfDataExtractorService)} - Skipping missing image {imageReference}");
                    continue;
                }
                
                var image = allImagesInDocument
                    .FirstOrDefault(i => i.pageNumber == pageNumber && i.imageNumber == imageNumber);
                
                if (image != null && !IsPageScan(image.width, image.height))
                {
                    continue;
                }
                
                var breakImageLoop = false;

                var serviceImageLines = new List<DocumentLine>();
                var serviceMatchesDict = new Dictionary<IOcrDataExtractorService, List<LabelGroupResult>>();
                
                foreach (var ocrService in ocrDataExtractorServices
                    .OrderBy(service => service.HasDirectCost))
                {
                    servicesUsed.TryAdd(ocrService.Name, 0);
                    var serviceStartTimeUtc = DateTime.UtcNow;

                    try
                    {
                        serviceImageLines =
                            (await ocrService.GetTextLinesFromImageAsync(
                                imageReference,
                                pageNumber,
                                imageNumber,
                                pdfDocument,
                                processRunId,
                                Name)).ToList();
                    }
                    catch (Exception ex)
                    {
                        ConsoleHelper.WriteLine($"ERROR - {ocrService.Name} - {ex} - {imageReference}");
                        // TODO proper logging somewhere

                        var serviceDurationMs = (DateTime.UtcNow - serviceStartTimeUtc).TotalMilliseconds;
                        servicesUsed[ocrService.Name] += serviceDurationMs;

                        var isTransient = ex is OcrServiceTransientException;

                        // Record it on the result so a page that lost this provider is visible, rather
                        // than the file saving as a normal success that happens to extract differently.
                        returnResult.ServicesFailed.Add(new OcrServiceFailure
                        {
                            ServiceName = ocrService.Name,
                            PageNumber = pageNumber,
                            ImageNumber = imageNumber,
                            IsTransient = isTransient,
                            ErrorType = (ex.InnerException ?? ex).GetType().Name,
                            Message = ex.Message
                        });

                        if (isTransient && ocrService.FailurePolicy == OcrServiceFailurePolicy.FailFileOnTransientError)
                        {
                            // Fail the whole file: the caller marks the queue message as failed and SQS
                            // redelivers it once the visibility timeout passes, by which time the
                            // throttle has usually cleared. Nothing has been cached for this page.
                            ConsoleHelper.WriteLine($"ERROR - {nameof(PdfDataExtractorService)} - {ocrService.Name} " +
                                $"transient failure on page {pageNumber} image {imageNumber}, failing file for retry " +
                                $"- {pdfDocument.PdfFilename}");

                            throw;
                        }

                        // Permanent error, or a supplementary provider: carry on with the other
                        // providers and pages.
                        continue;
                    }

                    // Only counts as "used" once a call has actually completed, so ServicesUsed is
                    // never claimed for a provider that contributed nothing.
                    if (!returnResult.ServicesUsed.Contains(ocrService.Name))
                    {
                        returnResult.ServicesUsed.Add(ocrService.Name);
                    }
                    
                    // No lines found, no point processing that with the other services
                    if (serviceImageLines.Count == 0)
                    {
                        var serviceDurationMs = (DateTime.UtcNow - serviceStartTimeUtc).TotalMilliseconds;
                        servicesUsed[ocrService.Name] += serviceDurationMs;
                        
                        break;
                    }

                    var outputPage = returnResult.Pages
                        .Single(p => p.Number == page.Number);
                    var providers = outputPage.Providers;

                    if (providers.All(p => p.Provider != ocrService.Name))
                    {
                        providers.Add(new PdfPageProvider
                        {
                            Provider = ocrService.Name,
                            Text = serviceImageLines.Select(l => l.Text).ToList()
                        });
                    }
                    
                    if (DataHelper.LikelyMapPage(serviceImageLines, pageImages.Count))
                    {
                        outputPage.LikelyMapPage = true;
                        serviceImageLines = [];

                        var serviceDurationMs = (DateTime.UtcNow - serviceStartTimeUtc).TotalMilliseconds;
                        servicesUsed[ocrService.Name] += serviceDurationMs;
                        
                        break;
                    }
                    
                    var allLinesSoFar = foundDocumentLines.ToList();
                    allLinesSoFar.AddRange(serviceImageLines);
                    
                    var serviceMatches = await GetLabelGroupMatchesAsync(
                        allLinesSoFar,
                        documentTables,
                        unmatchedOrMoreWantedLabelLookups,
                        isOcr,
                        ocrService.Name,
                        previouslyParsedPaths,
                        configuration.RegionId,
                        processRunId,
                        configuration,
                        additionalInformationStore);
                    
                    serviceMatchesDict.Add(ocrService, serviceMatches);
                    var noMatchesFound = serviceMatches.Count == 0;
                    
                    if (noMatchesFound)
                    {
                        var serviceDurationMs = (DateTime.UtcNow - serviceStartTimeUtc).TotalMilliseconds;
                        servicesUsed[ocrService.Name] += serviceDurationMs;
                        
                        continue;
                    }
                    
                    foreach (var ocrResult in serviceMatches)
                    {
                        var matchedLabel = ocrResult.MatchedLabel!;
                        var ifMultiplePreferLast = matchedLabel.TextToMatch!.First().IfMultiplePreferLast;
                        var ifMultiplePreferLongest = matchedLabel.TextToMatch!.First().IfMultiplePreferLongest;

                        if (ifMultiplePreferLast || ifMultiplePreferLongest)
                        {
                            var alreadyOutput = labelGroupMatches
                                .Where(r => r.MatchedLabel?.Name == matchedLabel.Name)
                                .ToList();

                            if (alreadyOutput.Count >= 1)
                            {
                                var i = alreadyOutput
                                    .OrderBy(x => ifMultiplePreferLast ? ((x.LabelStartPageNumber * 100) + x.LabelStartLineNumber) : x.Text?.Count)
                                    .First();
                        
                                labelGroupMatches.Remove(i);
                            }
                        }
                    }
                    
                    var combinedList = labelGroupMatches.ToList();
                    combinedList.AddRange(serviceMatches);
                    
                    var labelsNotMatchedAtAll = GetUnmatchedOrMoreWantedLabels(
                        unmatchedOrMoreWantedLabelLookups,
                        combinedList,
                        true);

                    if (labelsNotMatchedAtAll.Count == 0)
                    {
                        breakImageLoop = true;
                        breakPageLoop = true;

                        var serviceDurationMs = (DateTime.UtcNow - serviceStartTimeUtc).TotalMilliseconds;
                        servicesUsed[ocrService.Name] += serviceDurationMs;
                        
                        break;
                    }
                    
                    var serviceDurationMs1 = (DateTime.UtcNow - serviceStartTimeUtc).TotalMilliseconds;
                    servicesUsed[ocrService.Name] += serviceDurationMs1;
                }
                
                foundDocumentLines.AddRange(serviceImageLines);

                var uniqueServiceMatches = GetUniqueServiceMatches(serviceMatchesDict);
                var uniqueServiceMatchesNotInLabelGroupMatches = new List<LabelGroupResult>();

                foreach (var uniqueServiceMatch in uniqueServiceMatches)
                {
                    var exists = labelGroupMatches.Any(lgm =>
                        lgm.LabelGroupName == uniqueServiceMatch.LabelGroupName
                        && lgm.Text?.FirstOrDefault()?.Text == uniqueServiceMatch.Text?.FirstOrDefault()?.Text);

                    if (exists)
                    {
                        continue;
                    }
                    
                    uniqueServiceMatchesNotInLabelGroupMatches.Add(uniqueServiceMatch);
                }

                labelGroupMatches.AddRange(uniqueServiceMatchesNotInLabelGroupMatches);
                
                unmatchedOrMoreWantedLabelLookups = GetUnmatchedOrMoreWantedLabels(
                    unmatchedOrMoreWantedLabelLookups,
                    labelGroupMatches,
                    false);
                    
                var labelsNotMatchedAtAll2 = GetUnmatchedOrMoreWantedLabels(
                    unmatchedOrMoreWantedLabelLookups,
                    labelGroupMatches,
                    true);

                if (labelsNotMatchedAtAll2.Count == 0)
                {
                    breakPageLoop = true;
                    break;
                }
                
                if (breakImageLoop)
                {
                    break;
                }
            }

            unmatchedOrMoreWantedLabelLookups = GetUnmatchedOrMoreWantedLabels(
                unmatchedOrMoreWantedLabelLookups,
                labelGroupMatches,
                false);
            
            var labelsNotMatchedAtAll3 = GetUnmatchedOrMoreWantedLabels(
                unmatchedOrMoreWantedLabelLookups,
                labelGroupMatches,
                true);
            
            ProfilePage(dtStart, pageNumber, pageImages.Count, pdfDocument, servicesUsed);
            
            if (breakPageLoop || labelsNotMatchedAtAll3.Count == 0)
            {
                break;
            }
        }
        
        noOcrDataExtractorService.Release(pdfDocument);

        returnResult.Matches = labelGroupMatches;
        returnResult.AdditionalInformation = additionalInformationStore;
        
        return returnResult;
    }

    private static void ProfilePage(
        DateTime dtStart,
        int pageNumber,
        int numberOfImages,
        PdfDocument pdfDocument,
        Dictionary<string, double> servicesUsed)
    {
        var duration = DateTime.Now - dtStart;
        var servicesUsedStr = servicesUsed.Select(su => $"{su.Key} ({su.Value}ms)");
        
        ConsoleHelper.WriteLine($"INFO - {nameof(PdfDataExtractorService)} - Page number {pageNumber} ({numberOfImages} images) took {duration.TotalMilliseconds} milliseconds" +
            $". Services used {string.Join(", ", servicesUsedStr)} - {pdfDocument.PdfFilename}");
    }
    
    private static bool IsPageScan(int imageWidth, int imageHeight)
    {
        const int minWidth = 1800;
        const int minHeightWhenWidthEnough = 150;

        var wideEnough = imageWidth >= minWidth && imageHeight >= minHeightWhenWidthEnough;

        if (wideEnough)
        {
            return true;
        }

        const int minHeight = 1800;
        const int minWidthWhenHeightEnough = 150;

        var tallEnough = imageHeight >= minHeight && imageWidth >= minWidthWhenHeightEnough;
        return tallEnough;
    }

    private static int GetSubResultCount(LabelGroupResult match)
    {
        var subResultCount = 0;

        foreach (var subResult in match.SubResults)
        {
            subResultCount += 1;

            foreach (var subResult2 in subResult.SubResults)
            {
                subResultCount += 1;
                                    
                foreach (var subResult3 in subResult2.SubResults)
                {
                    subResultCount += 1;
                                        
                    foreach (var subResult4 in subResult3.SubResults)
                    {
                        subResultCount += 1;
                                            
                        foreach (var subResult5 in subResult4.SubResults)
                        {
                            subResultCount += 1;
                                                
                            foreach (var subResult6 in subResult5.SubResults)
                            {
                                subResultCount += 1;
                            }
                        }
                    }
                }
            }
        }

        return subResultCount;
    }

    private static void AddHighestConfidenceResult(
        LabelGroupResult match,
        LabelGroupResult alreadyFound,
        List<LabelGroupResult> uniqueServiceMatches)
    {
        var existingConfidence = alreadyFound.Text?.FirstOrDefault()?.OcrConfidence;
        var newConfidence = match.Text?.FirstOrDefault()?.OcrConfidence;

        if (newConfidence > existingConfidence)
        {
            match.AlternativeMatches.AddRange(alreadyFound.AlternativeMatches);
            alreadyFound.AlternativeMatches = [];
            match.AlternativeMatches.Add(alreadyFound);

            uniqueServiceMatches.Remove(alreadyFound);
            uniqueServiceMatches.Add(match);
                            
            return;
        }
                        
        alreadyFound.AlternativeMatches.Add(match);
        match.AlternativeMatches = [];
    }
    
    private static List<LabelGroupResult> GetUniqueServiceMatches(
        Dictionary<IOcrDataExtractorService, List<LabelGroupResult>> serviceMatchesDict)
    {
        var uniqueServiceMatches = new List<LabelGroupResult>();

        foreach (var kvp in serviceMatchesDict.OrderBy(service => service.Key.HasDirectCost))
        {
            var serviceMatches = kvp.Value;

            foreach (var match in serviceMatches)
            {
                var alreadyFound = uniqueServiceMatches
                    .FirstOrDefault(usm => usm.LabelGroupName == match.LabelGroupName);

                if (alreadyFound == null)
                {
                    uniqueServiceMatches.Add(match);
                    continue;
                }

                string? newValue;
                
                switch (alreadyFound.MatchedLabel!.MultipleServiceMatchBehaviour)
                {
                    case MultipleServiceMatchBehaviour.UseHighestOcrConfidence:
                        AddHighestConfidenceResult(match, alreadyFound, uniqueServiceMatches);
                        break;
                    case MultipleServiceMatchBehaviour.UseAllUnique:
                        var multipleAlreadyFound = uniqueServiceMatches
                            .Where(x => x.LabelGroupName == match.LabelGroupName)
                            .ToList();

                        var existingValues = multipleAlreadyFound
                            .Select(af => string.Join(' ', af.Text!.Select(m => m.Text)))
                            .ToList();
                        
                        newValue = string.Join(' ', match.Text!.Select(m => m.Text));

                        if (!existingValues.Contains(newValue))
                        {
                            uniqueServiceMatches.Add(match);
                        }
                        else
                        {
                            var existingItem = uniqueServiceMatches
                                .First(x => x.LabelGroupName == match.LabelGroupName);
                            
                            existingItem.AlternativeMatches.Add(match);
                        }
                        
                        break;
                    case MultipleServiceMatchBehaviour.UseMostSubResultsUseLastServiceResultIfEqual:
                        var subResultCount = GetSubResultCount(match);
                        var alreadyFoundSubResultCount = GetSubResultCount(alreadyFound);

                        if (subResultCount >= alreadyFoundSubResultCount)
                        {
                            match.AlternativeMatches.AddRange(alreadyFound.AlternativeMatches);
                            alreadyFound.AlternativeMatches = [];
                            match.AlternativeMatches.Add(alreadyFound);

                            uniqueServiceMatches.Remove(alreadyFound);
                            uniqueServiceMatches.Add(match);
                        }
                        else
                        {
                            alreadyFound.AlternativeMatches.Add(match);
                        }
                        
                        break;
                    case MultipleServiceMatchBehaviour.UseLastServiceResult:
                        match.AlternativeMatches.AddRange(alreadyFound.AlternativeMatches);
                        alreadyFound.AlternativeMatches = [];
                        match.AlternativeMatches.Add(alreadyFound);

                        uniqueServiceMatches.Remove(alreadyFound);
                        uniqueServiceMatches.Add(match);
                        
                        break;
                    case MultipleServiceMatchBehaviour.UseFirstServiceResult:
                        alreadyFound.AlternativeMatches.Add(match);
                        match.AlternativeMatches = [];
                        
                        break;                        
                    case MultipleServiceMatchBehaviour.UseLongestUseLastServiceResultIfEqual:
                        var existingValue = string.Join(' ', alreadyFound.Text!.Select(m => m.Text));
                        newValue = string.Join(' ', match.Text!.Select(m => m.Text));

                        if (newValue.Length >= existingValue.Length)
                        {
                            match.AlternativeMatches.AddRange(alreadyFound.AlternativeMatches);
                            alreadyFound.AlternativeMatches = [];
                            match.AlternativeMatches.Add(alreadyFound);

                            uniqueServiceMatches.Remove(alreadyFound);
                            uniqueServiceMatches.Add(match);
                        }
                        else
                        {
                            alreadyFound.AlternativeMatches.Add(match);
                        }
                        
                        break;
                    case MultipleServiceMatchBehaviour.UseBestLicenceNumberUseLastServiceResultIfEqual:
                        var existingLicenceNumber = string.Join(' ', alreadyFound.Text!.Select(m => m.Text));
                        var existingDocumentLine = new DocumentLine
                        {
                            Columns = [
                                new()
                                {
                                    Words = [new(
                                        existingLicenceNumber,
                                        null,
                                        new DocumentLineWordCoordinates(-1, -1, -1, -1),
                                        null)]
                                }
                            ]
                        };
                        
                        var existingValueNumberOfParts = existingLicenceNumber.Split('/').Length;
                        var existingValueNumberOfDigits = existingLicenceNumber.Count(char.IsDigit);
                        var existingValueLength = existingLicenceNumber.Length;
                        
                        var newLicenceNumber = string.Join(' ', match.Text!.Select(m => m.Text));
                        var newDocumentLine = new DocumentLine
                        {
                            Columns = [
                                new()
                                {
                                    Words = [new(
                                        newLicenceNumber,
                                        null,
                                        new DocumentLineWordCoordinates(-1, -1, -1, -1),
                                        null)]
                                }
                            ]
                        };
                        
                        var newValueNumberOfParts = newLicenceNumber.Split('/').Length;
                        var newValueNumberOfDigits = newLicenceNumber.Count(char.IsDigit);
                        var newValueLength = newLicenceNumber.Length;

                        if (newValueLength > existingValueLength
                            || newValueNumberOfDigits > existingValueNumberOfDigits
                            || newValueNumberOfParts > existingValueNumberOfParts)
                        {
                            match.AlternativeMatches.AddRange(alreadyFound.AlternativeMatches);
                            alreadyFound.AlternativeMatches = [];
                            match.AlternativeMatches.Add(alreadyFound);

                            uniqueServiceMatches.Remove(alreadyFound);
                            uniqueServiceMatches.Add(match);
                        }
                        else
                        {
                            alreadyFound.AlternativeMatches.Add(match);
                        }
                        
                        break;
                    case MultipleServiceMatchBehaviour.UseFullestDateUseLastServiceResultIfMultipleFull:
                        var existingDate = Date.GetDateFromString(alreadyFound.Text?.FirstOrDefault()?.Text);
                        var newDate = Date.GetDateFromString(match.Text?.FirstOrDefault()?.Text);

                        if (existingDate == null)
                        {
                            match.AlternativeMatches.AddRange(alreadyFound.AlternativeMatches);
                            alreadyFound.AlternativeMatches = [];
                            match.AlternativeMatches.Add(alreadyFound);

                            uniqueServiceMatches.Remove(alreadyFound);
                            uniqueServiceMatches.Add(match);
                        }
                        else if (newDate == null)
                        {
                            alreadyFound.AlternativeMatches.Add(match);
                        }
                        else
                        {
                            var existingDateHasDayField = existingDate.Value.Day > 1;
                            var existingDateIsPost1911 = existingDate.Value.Year >= 1911;
                            var existingDateYearHasLastDigitSet = existingDateIsPost1911 && int.Parse(existingDate.Value.Year.ToString()[3].ToString()) > 0;
                            
                            var newDateHasDayField = newDate.Value.Day > 1;
                            var newDateIsPost1911 = newDate.Value.Year >= 1911;
                            var newDateYearHasLastDigitSet = newDateIsPost1911 && int.Parse(newDate.Value.Year.ToString()[3].ToString()) > 0;
                            
                            if (newDateHasDayField && newDateIsPost1911
                                && (!existingDateHasDayField || !existingDateIsPost1911 || (newDateYearHasLastDigitSet && !existingDateYearHasLastDigitSet)))
                            {
                                match.AlternativeMatches.AddRange(alreadyFound.AlternativeMatches);
                                alreadyFound.AlternativeMatches = [];
                                match.AlternativeMatches.Add(alreadyFound);

                                uniqueServiceMatches.Remove(alreadyFound);
                                uniqueServiceMatches.Add(match);
                            }
                            else
                            {
                                alreadyFound.AlternativeMatches.Add(match);
                            }
                        }
                        
                        break;
                    case MultipleServiceMatchBehaviour.UseFullestDateUseHighestOcrConfidenceIfMultipleFull:
                        var existingDate1 = Date.GetDateFromString(alreadyFound.Text?.FirstOrDefault()?.Text);
                        var newDate1 = Date.GetDateFromString(match.Text?.FirstOrDefault()?.Text);

                        if (existingDate1 == null)
                        {
                            match.AlternativeMatches.AddRange(alreadyFound.AlternativeMatches);
                            alreadyFound.AlternativeMatches = [];
                            match.AlternativeMatches.Add(alreadyFound);

                            uniqueServiceMatches.Remove(alreadyFound);
                            uniqueServiceMatches.Add(match);
                        }
                        else if (newDate1 == null)
                        {
                            alreadyFound.AlternativeMatches.Add(match);
                        }
                        else
                        {
                            var existingDateHasDayField = existingDate1.Value.Day > 1;
                            var existingDateIsPost1911 = existingDate1.Value.Year >= 1911;
                            var existingDateYearHasLastDigitSet = existingDateIsPost1911 && int.Parse(existingDate1.Value.Year.ToString()[3].ToString()) > 0;
                            
                            var newDateHasDayField = newDate1.Value.Day > 1;
                            var newDateIsPost1911 = newDate1.Value.Year >= 1911;
                            var newDateYearHasLastDigitSet = newDateIsPost1911 && int.Parse(newDate1.Value.Year.ToString()[3].ToString()) > 0;
                            
                            if (newDateHasDayField && newDateIsPost1911
                                && (!existingDateHasDayField || !existingDateIsPost1911 || (newDateYearHasLastDigitSet && !existingDateYearHasLastDigitSet)))
                            {
                                match.AlternativeMatches.AddRange(alreadyFound.AlternativeMatches);
                                alreadyFound.AlternativeMatches = [];
                                match.AlternativeMatches.Add(alreadyFound);

                                uniqueServiceMatches.Remove(alreadyFound);
                                uniqueServiceMatches.Add(match);
                            }
                            else
                            {
                                AddHighestConfidenceResult(match, alreadyFound, uniqueServiceMatches);
                            }
                        }
                        
                        break;                    
                    default:
                        throw new Exception("MultipleServiceMatchBehaviour is not set, or not known");
                }
            }
        }

        return uniqueServiceMatches;
    }
    
    private static List<(string LabelGroupName, List<LabelToMatch> Labels)> GetUnmatchedOrMoreWantedLabels(
        List<(string LabelGroupName, List<LabelToMatch> Labels)> labels,
        List<LabelGroupResult> labelGroupMatches,
        bool onlyNotFoundAtAll)
    {
        return labels
            .Where(labelLookup =>
            {
                var doesntMatchAnyFound = labelGroupMatches.All(r =>
                    r.LabelGroupName != labelLookup.LabelGroupName);
                
                var fullLabel = labelGroupMatches.FirstOrDefault(lgm =>
                    lgm.MatchedLabel != null
                    && labelLookup.Labels.Any(l => l.Name == lgm.MatchedLabel.Name))?.MatchedLabel;

                var ifMultiplePreferLast = fullLabel?.TextToMatch?.FirstOrDefault()?.IfMultiplePreferLast ?? false;
                var ifMultiplePreferLongest = fullLabel?.TextToMatch?.FirstOrDefault()?.IfMultiplePreferLongest ?? false;                
                var canGoOverPageBoundary = fullLabel?.CanGoOverPageBoundary ?? false;
                var lookingForMultiple = fullLabel?.MultipleMatchBehaviour
                    is MultipleMatchBehaviour.FindMultipleInstancesOfLabelWithASingleValuePerLabel
                        or MultipleMatchBehaviour.FindMultipleInstancesOfLabelWithMultipleValuesPerLabel;
                
                return doesntMatchAnyFound
                    || lookingForMultiple
                    || (!onlyNotFoundAtAll && (ifMultiplePreferLast || ifMultiplePreferLongest || canGoOverPageBoundary));
            })
            .ToList();
    }
    
    private async Task<List<LabelGroupResult>> GetLabelGroupMatchesAsync(
        List<DocumentLine>? documentLines,
        IReadOnlyList<DocumentTable>? documentTables,
        IReadOnlyList<(string LabelGroupName, List<LabelToMatch> Labels)> labelLookups,
        bool isOcr,
        string serviceName,
        List<string> previouslyParsedPaths,
        int regionCode,
        int processRunId,
        LookupConfiguration lookupConfiguration,
        Dictionary<string, object?> additionalInformationStore)
    {
        var labelGroupMatches = new List<LabelGroupResult>();

        var linesEmpty = documentLines == null || documentLines.Count == 0;
        var tablesEmpty = documentTables == null || documentTables.Count == 0;
        
        if (linesEmpty && tablesEmpty)
        {
            return labelGroupMatches;
        }

        var lines = StandardiseLines(documentLines);
        var wrappedLines = DocumentLineWrapped.WrapLines(lines, false);
        var joinedLines = lines != null ? string.Join(',', lines.Select(line => line.Text)) : null;
        var documentLineService = lines != null ? new DocumentLineService(lines) : null;

        var labelPositionIndexNeeded = labelLookups.Any(labelLookup =>
            labelLookup.Labels.Any(label => label.BoundSameLineWalkByOtherLabelPositions));

        var labelPositionIndex = labelPositionIndexNeeded
            ? BuildLabelPositionIndex(wrappedLines, labelLookups)
            : null;

        foreach (var (labelGroupName, labels) in labelLookups)
        {
            if (AlreadyMatchedLabelGroup(labelGroupMatches, labelGroupName))
            {
                continue;
            }
            
            foreach (var label in labels)
            {
                var isTextLabel = label.LayoutExtractor is 
                    LayoutExtractor.Default
                    or LayoutExtractor.LetterBased
                    or LayoutExtractor.LetterBasedAndTableBased;
                
                var isTableLabel = label.LayoutExtractor is 
                    LayoutExtractor.TableBased
                    or LayoutExtractor.LetterBasedAndTableBased;
                
                var isRegularExpression = label.TextToMatch?.Any(text => text.Regex != null) == true;
                var labelIsInDocumentLines = isTextLabel
                    && (isRegularExpression || LabelIsInDocumentLines(label, joinedLines));
                var labelIsInDocumentTables = isTableLabel
                    && (isRegularExpression || LabelIsInDocumentTables(label, documentTables));
                
                if (!labelIsInDocumentLines && !labelIsInDocumentTables)
                {
                    continue;
                }

                IReadOnlyList<LabelGroupResult> labelGroupMatchResult = [];

                if (labelIsInDocumentTables)
                {
                    labelGroupMatchResult =
                        await FindLabelGroupMatchesHelper.FindLabelGroupMatchesInTablesAsync(
                            documentTables!,
                            [label],
                            isOcr,
                            serviceName,
                            labelGroupName,
                            labelGroupMatches,
                            previouslyParsedPaths,
                            regionCode,
                            processRunId,
                            lookupConfiguration,
                            this,
                            documentLineService,
                            additionalInformationStore,
                            labelPositionIndex);

                    // Earlier matches can share their words with the document's lines, and this can change them
                    DocumentLineWrapped.DropTextCache(wrappedLines);
                }
                
                if (labelIsInDocumentLines && labelGroupMatchResult.Count == 0)
                {
                    labelGroupMatchResult =
                        await FindLabelGroupMatchesHelper.FindLabelGroupMatchesInLinesAsync(
                            wrappedLines!,
                            [label],
                            isOcr,
                            serviceName,
                            labelGroupName,
                            labelGroupMatches,
                            previouslyParsedPaths,
                            regionCode,
                            processRunId,
                            lookupConfiguration,
                            this,
                            documentLineService,
                            additionalInformationStore,
                            labelPositionIndex);
                }
                
                if (!labelIsInDocumentTables && !labelIsInDocumentLines)
                {
                    throw new Exception("Neither lines nor tables passed");
                }

                if (!ShouldClaimLabelGroup(
                        labelGroupMatchResult, label.RequireTextToBePresent, label.RequireCompleteDateToClaimGroup,
                        label.IgnoreBlockIfContains))
                {
                    continue;
                }

                foreach (var labelGroup in labelGroupMatchResult)
                {
                    labelGroup.LabelGroupName = labelGroupName;
                }

                labelGroupMatches.AddRange(labelGroupMatchResult);
                break;
            }
        }

        return labelGroupMatches;
    }

    /// <summary>
    /// For LabelToMatch.BoundSameLineWalkByOtherLabelPositions - each label group's own (X, Y)
    /// position at its first occurrence in the document. First occurrence wins: grid fields
    /// render at a consistent X down a section, so it's a reasonable proxy without a more
    /// expensive median calculation. Y is recorded so callers can restrict to the same section
    /// (see FindSectionEndTop) rather than any coincidentally similar X.
    /// </summary>
    private static Dictionary<string, (double Left, double Top)>? BuildLabelPositionIndex(
        IReadOnlyList<DocumentLineWrapped>? lines,
        IReadOnlyList<(string LabelGroupName, List<LabelToMatch> Labels)> labelLookups)
    {
        if (lines == null)
        {
            return null;
        }
        
        var index = new Dictionary<string, (double Left, double Top)>();

        foreach (var wrappedLine in lines)
        {
            var line = wrappedLine.Line;

            if (line == null)
            {
                continue;
            }

            foreach (var column in line.Columns)
            {
                var firstWord = column.Words.FirstOrDefault();

                var columnText = column.Text;

                if (firstWord == null || string.IsNullOrEmpty(columnText))
                {
                    continue;
                }

                foreach (var (labelGroupName, labelAlternates) in labelLookups)
                {
                    if (index.ContainsKey(labelGroupName))
                    {
                        continue;
                    }

                    var matchesThisGroup = labelAlternates
                        .SelectMany(label => label.TextStart ?? [])
                        .Any(textStart =>
                            !string.IsNullOrWhiteSpace(textStart.Text)
                            && columnText.StartsWith(textStart.Text, StringComparison.OrdinalIgnoreCase));

                    if (matchesThisGroup)
                    {
                        index[labelGroupName] = (firstWord.Coordinates.Left, line.Top);
                    }
                }
            }
        }

        return index;
    }

    private static bool AlreadyMatchedLabelGroup(
        IEnumerable<LabelGroupResult> returnList,
        string type)
    {
        return returnList.Any(returnItem => returnItem.LabelGroupName == type);
    }

    // Numeric date: 2-4 groups separated by /.- , last group 2 or 4 digits
    // ("25/03/26", "06/05/2026", "25.03.2026").
    private static readonly Regex CompleteNumericDateRegex = new(@"\b\d{1,2}[./-]\d{1,2}[./-]\d{2,4}\b");

    // Month-name date: month+day or day+month (with an optional ordinal suffix, itself
    // possibly a separate token e.g. "15 th May") followed by a 2-4 digit year
    // ("Jul 26 2019", "26 Jul 19", "15 th May 2026").
    private static readonly Regex CompleteMonthNameDateRegex = new(
        @"\b((Jan|Feb|Mar|Apr|May|Jun|Jul|Aug|Sep|Oct|Nov|Dec)[a-z]*\.?\s*,?\s*\d{1,2}" +
        @"|\d{1,2}\s*(?:st|nd|rd|th)?\s+(Jan|Feb|Mar|Apr|May|Jun|Jul|Aug|Sep|Oct|Nov|Dec)[a-z]*\.?)" +
        @"\s*,?\s*\d{2,4}\b",
        RegexOptions.IgnoreCase);

    /// <summary>
    /// Decides whether an alternate's match result is good enough to claim its label group
    /// and stop trying further alternates. An empty result never claims. A non-empty result
    /// claims unless the label opted into RequireTextToClaimGroup and every matched line's
    /// Text is blank, or opted into RequireCompleteDateToClaimGroup and the joined text of no
    /// alternate looks like a complete date.
    /// </summary>
    internal static bool ShouldClaimLabelGroup(
        IReadOnlyList<LabelGroupResult> labelGroupMatch,
        bool requireTextToClaimGroup,
        bool requireCompleteDateToClaimGroup = false,
        IReadOnlyList<string>? ignoreBlockIfContains = null)
    {
        if (labelGroupMatch.Count == 0)
        {
            return false;
        }

        // Joined, not per-line: a day/month fragment and its year can land on separate lines
        // of the same match (e.g. a wrapped continuation).
        if (requireCompleteDateToClaimGroup
            && !labelGroupMatch.Any(lgm =>
            {
                var joined = string.Join(" ", lgm.Text?.Select(t => t.Text) ?? []);
                return CompleteNumericDateRegex.IsMatch(joined) || CompleteMonthNameDateRegex.IsMatch(joined);
            }))
        {
            return false;
        }

        if (ignoreBlockIfContains is { Count: > 0 }
            && labelGroupMatch.All(lgm =>
            {
                var joined = string.Join(" ", lgm.Text?.Select(t => t.Text) ?? []);
                return ignoreBlockIfContains.Any(term => joined.Contains(term, StringComparison.OrdinalIgnoreCase));
            }))
        {
            return false;
        }

        if (!requireTextToClaimGroup)
        {
            return true;
        }

        return labelGroupMatch.Any(lgm =>
            lgm.Text?.Any(line => !string.IsNullOrWhiteSpace(line.Text)) == true);
    }

    public async Task<List<LabelGroupResult>> ProcessSubLabelsAsync(
        LabelToMatch label,
        IReadOnlyList<DocumentLine> lines,
        bool isOcr,
        string? serviceName,
        string labelGroupName,
        List<string> previouslyParsedPaths,
        int regionCode,
        int processRunId,
        LookupConfiguration lookupConfiguration,
        IDocumentLineService documentLineService,
        Dictionary<string, object?> additionalInformationStore)
    {
        var subResults = new List<LabelGroupResult>();
        
        if (label.SubLabels?.Count > 0)
        {
            var wrappedLines = DocumentLineWrapped.WrapLines(lines, true);
            
            foreach (var subLabel in label.SubLabels)
            {
                var instanceWrappedLines = wrappedLines;
                
                if (subLabel is { PreviousLinesToFetch: > 0, GoOutsideTextBlock: true })
                {
                    instanceWrappedLines = instanceWrappedLines.ToList();
                    var thisLine = lines[0];
                        
                    var startPageNumber = thisLine.PageNumber;
                    var endPageNumber = startPageNumber;

                    var endLineNumber = thisLine.LineNumber - 1;
                    var startLineNumber = thisLine.LineNumber - subLabel.PreviousLinesToFetch;

                    var extraLines = documentLineService.GetDocumentLines(
                        startPageNumber,
                        startLineNumber,
                        endPageNumber,
                        endLineNumber);

                    extraLines = extraLines
                        .Where(l =>
                            !(l.PageNumber == thisLine.PageNumber && l.LineNumber == thisLine.LineNumber))
                        .OrderBy(l => l.PageNumber)
                        .ThenBy(l => l.LineNumber)
                        .ToList();

                    var newLines = extraLines.ToList();
                    newLines.AddRange(instanceWrappedLines.Select(wl => wl.Line)!);
                        
                    instanceWrappedLines = DocumentLineWrapped.WrapLines(newLines, true);
                }

                if (subLabel.Remove == null && label.Remove != null)
                {
                    subLabel.Remove = label.Remove;
                }
 
                var subLabelGroupMatch =
                    await FindLabelGroupMatchesHelper.FindLabelGroupMatchesInLinesAsync(
                        instanceWrappedLines,
                        [subLabel],
                        isOcr,
                        serviceName,
                        labelGroupName,
                        subResults,
                        previouslyParsedPaths,
                        regionCode,
                        processRunId,
                        lookupConfiguration,
                        this,
                        documentLineService,
                        additionalInformationStore);

                if (subLabelGroupMatch.Count > 0)
                {
                    subResults.AddRange(subLabelGroupMatch);
                }
            }
        }
        
        var groups = subResults
            .GroupBy(x => x.MatchedLabel!.Name)
            .ToList();

        var subResultsToKeep = new List<LabelGroupResult>();
        
        foreach (var groupLoop in groups)
        {
            var group = groupLoop.ToList();

            if (group.Count == 1)
            {
                subResultsToKeep.Add(group[0]);
                continue;
            }

            var groupLabel = group.First().MatchedLabel!;
            
            if (groupLabel.DeDuplicateResults)
            {
                // De-dupe exact text matches
                group = group
                    .GroupBy(g =>
                    {
                        if (g.Text == null)
                        {
                            return string.Empty;
                        }

                        var text = string.Join(string.Empty, g.Text!.Select(t => t.Text));
                        return text;
                    })
                    .Select(g => g.Last())
                    .ToList();
            }
            
            if (!groupLabel.RemoveStartOfBlockSectionsWhenMultiple)
            {
                subResultsToKeep.AddRange(group);
                continue;
            }
            
            // If we found some with an implicit start label, then we don't want others
            // we found with a start of block
            
            var anyDidntStartAtStartOfBlock = group.Any(subResult =>
                subResult.MatchedLabel?.TextToMatch?.FirstOrDefault()?.Text != "[START_OF_BLOCK]");
            
            var countDidStartAtStartOfBlock = group.Count(subResult =>
                subResult.MatchedLabel?.TextToMatch?.FirstOrDefault()?.Text == "[START_OF_BLOCK]");

            if (anyDidntStartAtStartOfBlock && countDidStartAtStartOfBlock > 0)
            {
                var newGroupSubResults = group
                    .Where(subResult => subResult.MatchedLabel?.TextToMatch?.FirstOrDefault()?.Text != "[START_OF_BLOCK]")
                    .ToList();
                
                subResultsToKeep.AddRange(newGroupSubResults);
                continue;
            }

            if (countDidStartAtStartOfBlock > 0)
            {
                subResultsToKeep.Add(group.First());
                continue;
            }
            
            subResultsToKeep.AddRange(group);
        }

        return subResultsToKeep;
    }

    private static List<DocumentLine>? StandardiseLines(IReadOnlyList<DocumentLine>? lines)
    {
        if (lines == null)
        {
            return null;
        }
        
        var newLines = lines.ToList();

        foreach (var line in newLines)
        {
            FormattingHelper.Standardise(line.Columns);   
        }

        return newLines;
    }
    
    private static bool LabelIsInDocumentTables(
        LabelToMatch label,
        IReadOnlyList<DocumentTable>? tables)
    {
        if (tables == null)
        {
            return false;
        }
        
        var labelText = label.TextToMatch!
            .Select(labelTextMatch => labelTextMatch.Text
                .Replace(PositionConstants.EndOfLineMarker, string.Empty)
                .Replace(PositionConstants.EndOfColumnMarker, string.Empty))
            .ToList();
        
        if (labelText.Contains(PositionConstants.StartOfBlockMarker, StringComparer.OrdinalIgnoreCase))
        {
            return true;
        }

        return
            labelText.Any(text =>
                tables.Any(table =>
                    table.Cells.Any(cell =>
                        cell.Content?.Contains(text, StringComparison.OrdinalIgnoreCase) == true)));
    }
    
    private static bool LabelIsInDocumentLines(
        LabelToMatch label,
        string? joinedLines)
    {
        if (joinedLines == null)
        {
            return false;
        }
        
        var labelText = label.TextToMatch!
            .Select(labelTextMatch => labelTextMatch.Text
                .Replace(PositionConstants.EndOfLineMarker, string.Empty)
                .Replace(PositionConstants.EndOfColumnMarker, string.Empty))
            .ToList();
        
        if (labelText.Contains(PositionConstants.StartOfBlockMarker, StringComparer.OrdinalIgnoreCase))
        {
            return true;
        }
        
        return labelText.Any(text => joinedLines.Contains(text,
            StringComparison.OrdinalIgnoreCase));
    }
    
    public void Dispose()
    {
        foreach (var ocrDataExtractorService in ocrDataExtractorServices)
        {
            ocrDataExtractorService.Dispose();
        }
        
        GC.SuppressFinalize(this);
    }
}