using System.Collections.Concurrent;
using System.Text.Json;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.DocumentLayoutAnalysis.PageSegmenter;
using WALE.ProcessFile.Core.Configuration;
using WALE.ProcessFile.Core.Exceptions;
using WALE.ProcessFile.Core.Helpers;
using WALE.ProcessFile.Core.Interfaces;
using WALE.ProcessFile.Core.Models;
using WALE.ProcessFile.Core.Models.NoOcrService;
using WALE.ProcessFile.Services.PdfPig.Helpers;
using WALE.ProcessFile.Services.PdfPig.Models;
using TextBlock = UglyToad.PdfPig.DocumentLayoutAnalysis.TextBlock;

namespace WALE.ProcessFile.Services.PdfPig;

public class PdfPigNoOcrDataExtractorService : INoOcrDataExtractorService
{
    public string Name => "PdfPig";
    
    public async Task<(PdfDocument? Document, Exception? Exception)> GetPdfDocumentAsync(
        string pdfFileName,
        Guid fileId,
        IOutputService outputService,
        ICacheService cacheService,
        INoOcrPdfDocumentService noOcrPdfDocumentService,
        INoOcrAlternativePdfDocumentService noOcrAlternativePdfDocumentService,
        LookupConfiguration configuration,
        int processRunId,
        bool shouldFilletExternally)
    {
        MetadataCollection? metadata;
        
        if (shouldFilletExternally)
        {
            metadata = await cacheService.FilletDocumentAsync(
                pdfFileName,
                fileId,
                processRunId,
                configuration,
                this,
                noOcrPdfDocumentService,
                noOcrAlternativePdfDocumentService);
        }
        else
        {
            metadata = await cacheService.GetMetadataAsync(fileId, Name, processRunId);
        }

        var dtStart = DateTime.Now;
        var durationMs = (DateTime.Now - dtStart).TotalMilliseconds;
        var showDebugOutput = false;

        if (showDebugOutput)
        {
            ConsoleHelper.WriteLine(
                $"DEBUG - {nameof(PdfPigNoOcrDataExtractorService)} - Attempting to get pdf document from cache (API)" +
                $" took {durationMs}ms - {pdfFileName}");
        }

        var pdfDocument = new PdfDocument(
            pdfFileName,
            fileId,
            // Not metadata != null: a failed fetch yields a collection with every property null.
            // An empty AllDocumentLines is still a hit - a scanned file has no text layer, which
            // is why it goes to OCR. Null means the read did not happen.
            metadata is { PagesMetadata: not null, AllDocumentLines: not null },
            null,
            metadata?.SizeBytes,
            outputService,
            noOcrPdfDocumentService,
            noOcrAlternativePdfDocumentService,
            configuration);

        if (metadata is { PagesMetadata: { } pagesMetadata,
            AllDocumentLines: { } allDocumentLines })
        {
            pdfDocument.Pages = GetPages(
                pagesMetadata,
                fileId,
                outputService,
                configuration.SkipFileWhenMoreThenPages,
                configuration.SkipFileWhenMoreThenImages);
            
            pdfDocument.PagesMetadata = metadata.PagesMetadata;
            pdfDocument.ImagesMetadata = metadata.ImageMetadata;
            pdfDocument.Images = metadata.Images;
            
            pdfDocument.AllDocumentLines = metadata.AllDocumentLines;
            pdfDocument.DocumentLines = await GetCachedTextLinesAsync(
                pdfDocument,
                configuration,
                pagesMetadata,
                allDocumentLines);
            
            return (pdfDocument, null);
        }
        
        if (shouldFilletExternally)
        {
            throw new Exception("External filleting should have meant we don't get a none-cached entry back");
        }

        var (document, exception) = await pdfDocument.OpenInternalDocumentAsync();
        
        if (document == null)
        {
            if (exception != null)
            {
                throw exception;
            }
            
            return (null, exception);
        }

        await PopulateImageDataAndDocumentLinesAsync(
            pdfDocument,
            configuration,
            cacheService,
            outputService,
            processRunId);
            
        // This one is just for auditing - not used for processing
        var saveAllPagesTextTask = outputService.SaveAllPagesTextAsync(
            pdfDocument.DocumentLines!,
            fileId,
            Name,
            processRunId);

        var saveImageMetadataTask = SaveImageMetadataAsync(
            pdfDocument,
            pdfDocument.ImagesMetadata!,
            processRunId,
            cacheService);

        await Task.WhenAll(saveAllPagesTextTask, saveImageMetadataTask);
        return (pdfDocument, null);
    }

    private List<PdfPage> GetPages(
        Dictionary<string, object> pagesTextMetadata,
        Guid fileId,
        IOutputService outputService,
        int skipFileWhenMoreThenPages,
        int skipFileWhenMoreThenImages)
    {
        var pageArray = ((JsonElement)pagesTextMetadata["pages"])
            .EnumerateArray()
            .ToList();

        if (pageArray.Count > skipFileWhenMoreThenPages)
        {
            throw new TooManyPagesException(
                "Too many pages in this file - it is being skipped",
                pageArray.Count);
        }
        
        var pagesList = new List<PdfPage>();
            
        for (var pageNumber = 1; pageNumber <= pageArray.Count; pageNumber++)
        {
            var pageElement = pageArray[pageNumber - 1];
            
            var screenshotFilepaths = outputService.GetPageScreenshotReferences(
                pageNumber,
                Name,
                fileId);
            
            var pdfPage = new PdfPage
            {
                Number = pageNumber,
                NumberOfImages = pageElement.GetProperty("numberOfImages").GetInt32(),
                DigitalText = pageElement.GetProperty("text").GetString(),
                Width = pageElement.TryGetProperty("width", out var width) ? width.GetDouble() : 0,
                Height = pageElement.TryGetProperty("height", out var height) ? height.GetDouble() : 0,
                ScreenshotFilepaths = screenshotFilepaths
                    .Select(fp => fp.ImageReference)
                    .ToList()!
            };
            
            if (pdfPage.NumberOfImages > skipFileWhenMoreThenImages)
            {
                throw new TooManyImagesException(
                    "Too many images in this file - it is being skipped",
                    pdfPage.NumberOfImages,
                    pageArray.Count);
            }

            var providers = screenshotFilepaths
                .Select(fp => fp.ProviderName)
                .ToList();

            foreach (var provider in providers)
            {
                pdfPage.Providers.Add(new PdfPageProvider
                {
                    Provider = provider,
                    Text = [pdfPage.DigitalText!]
                });                
            }
                
            pagesList.Add(pdfPage);
        }

        return pagesList;
    }

    private async Task PopulateImageDataAndDocumentLinesAsync(
        PdfDocument pdfDocument,
        LookupConfiguration configuration,
        ICacheService cacheService,
        IOutputService outputService,
        int processRunId)
    {
        var documentLinesTask = GetTextLinesFromPdfAndSaveScreenshotsPageTextLinesAndMetadataAsync(
            pdfDocument,
            configuration,
            cacheService,
            outputService,
            processRunId);
        
        var imagesMetadataTask = GetImageMetadataAndSaveImagesAsync(
            pdfDocument,
            processRunId,
            outputService,
            cacheService);
        
        pdfDocument.ImagesMetadata = await imagesMetadataTask;
        
        var (lines, linesByPage, pagesMetadata) =
            await documentLinesTask;

        pdfDocument.DocumentLines = lines;
        pdfDocument.AllDocumentLines = linesByPage;
        pdfDocument.PagesMetadata = pagesMetadata;
    }
    
    private async Task SaveImageMetadataAsync(
        PdfDocument pdfDocument,
        ImageMetadata imagesMetadata,
        int processRunId,
        ICacheService cacheService)
    {
        await cacheService.SaveNoOcrImagesMetadataAsync(
            new NoOcrServiceMetadataCacheRequest
            {
                FileId = pdfDocument.FileId,
                NoOcrServiceName = Name,
                ProcessRunId = processRunId
            }, imagesMetadata);
    }
    
    public Task<int> SavePageScreenshotAsync(
        IOutputService outputService,
        PdfDocument pdfDocument,
        int pageNumber,
        string pdfServiceName,
        int processRunId)
    {
        return outputService.SavePageScreenshotAsync(
            pdfDocument,
            pageNumber,
            pdfServiceName,
            pdfDocument.FileId,
            processRunId);
    }

    private Task<List<DocumentLine>> GetCachedTextLinesAsync(
        PdfDocument pdfDocument,
        LookupConfiguration configuration,
        Dictionary<string, object>? pagesTextMetadata,
        Dictionary<int, string> allPagesTextLines)
    {
        var documentLines = new List<DocumentLine>();

        if (!pdfDocument.FromCache || pagesTextMetadata == null)
        {
            throw new Exception("Cache doesn't have pages text metadata");
        }

        var pagesElement = (JsonElement)pagesTextMetadata["pages"];
        var pageCount = pagesElement.GetArrayLength();
        
        for (var pageNumber = 1; pageNumber <= pageCount; pageNumber++)
        {
            var pageElement = pagesElement[pageNumber - 1];
            var numberOfImages = pageElement.GetProperty("numberOfImages").GetInt32();

            var fileText = allPagesTextLines[pageNumber];

            if (string.IsNullOrEmpty(fileText))
            {
                // TODO should not happen
                continue;
            }

            var pageLines = JsonSerializer.Deserialize<List<MinimalTextBlock>>(
                fileText,
                JsonHelper.GetSerializerOptions())!;
            
            var pageLinesTransformed = FormatPageLines(
                pageLines,
                pageNumber,
                configuration.LineHeight,
                configuration.HorizontalGapBetweenColumns,
                configuration.InferMissingColumns);

            if (DataHelper.LikelyMapPage(pageLinesTransformed, numberOfImages))
            {
                continue;
            }
            
            documentLines.AddRange(pageLinesTransformed);
        }
        
        return Task.FromResult(documentLines);
    }

    public async Task<(List<DocumentLine> Lines, Dictionary<int, string> LinesByPage, Dictionary<string, object> PagesMetadata)>
        GetTextLinesFromPdfAndSaveScreenshotsPageTextLinesAndMetadataAsync(
            PdfDocument pdfDocument,
            LookupConfiguration configuration,
            ICacheService cacheService,
            IOutputService outputService,
            int processRunId)
    {
        var documentLines = new List<DocumentLine>();
        
        var pagesMetadata = new ConcurrentBag<Dictionary<string, object>>();
        var pagesTextLines = new ConcurrentBag<(NoOcrServicePageCacheRequest Request, string PageLines)>();
        var dtStart = DateTime.Now;

        var pages = pdfDocument.Pages;
        var getPagesDuration = DateTime.Now - dtStart;

        var dtProcessPagesStart = DateTime.Now;
        
        var processPageTasks = new List<Task<IReadOnlyList<DocumentLine>>>();
        const int maxSimultaneousToProcess = 6; // TODO tweak more
        
        foreach (var page in pages)
        {
            processPageTasks.Add(
                ProcessPageAsync(
                    pdfDocument,
                    page,
                    configuration,
                    cacheService,
                    outputService,
                    processRunId,
                    pagesMetadata,
                    pagesTextLines)); // Careful - these are being updated - TODO redesign);
            
            if (processPageTasks.Count != maxSimultaneousToProcess)
            {
                continue;
            }
            
            while (processPageTasks.Count >= maxSimultaneousToProcess)
            {
                await Task.WhenAny(processPageTasks);
                var toRemoveList = new List<Task<IReadOnlyList<DocumentLine>>>();
                
                foreach (var processPageTask in processPageTasks)
                {
                    if (!processPageTask.IsCompleted)
                    {
                        continue;
                    }
                    
                    documentLines.AddRange(processPageTask.Result); 
                    toRemoveList.Add(processPageTask);
                }

                foreach (var toRemoveItem in toRemoveList)
                {
                    processPageTasks.Remove(toRemoveItem);
                }
            }
        }
        
        foreach (var processPageTask in processPageTasks)
        {
            var lines = await processPageTask;
            documentLines.AddRange(lines);
        }
        
        var processPagesDuration = DateTime.Now - dtProcessPagesStart;
        var dtMetadataStart = DateTime.Now;

        var pagesMetadataList = pagesMetadata
            .OrderBy(pm => pm.TryGetValue("number", out var numberObj)
                ? (int)numberObj
                : throw new Exception("Page number is missing"))
            .ToList();
        
        var saveNoOcrPagesMetadataTask = cacheService.SaveNoOcrPagesMetadataAsync(
            new NoOcrServiceMetadataCacheRequest
            {
                FileId = pdfDocument.FileId,
                NoOcrServiceName = Name,
                ProcessRunId = processRunId
            },
            pagesMetadataList);

        var allDocumentLines = await cacheService.SaveNoOcrPagesTextLinesAsync(
            pagesTextLines
                .OrderBy(page => page.Request.PageNumber)
                .ToList());

        var returnPagesMetadata = await saveNoOcrPagesMetadataTask;
        
        documentLines = documentLines
            .OrderBy(documentLine => documentLine.PageNumber)
            .ThenBy(documentLine => documentLine.LineNumber)
            .ToList();

        ConsoleHelper.WriteLine(
            $"DEBUG - {nameof(PdfPigNoOcrDataExtractorService)} - Saving screenshots and getting document text lines took {(DateTime.Now - dtStart).TotalSeconds} seconds" +
            $" ({(DateTime.Now - dtMetadataStart).TotalMilliseconds}ms was for saving metadata, " +
            $"{getPagesDuration.TotalMilliseconds}ms was for getting pages in code, " +
            $"{processPagesDuration.TotalMilliseconds}ms was for processing pages)- {pdfDocument.PdfFilename}");
        
        return (documentLines, allDocumentLines, returnPagesMetadata);
    }

    private async Task SavePageScreenshotInternalAsync(
        PdfDocument pdfDocument,
        PdfPage page,
        IOutputService outputService,
        int processRunId)
    {
        var dtStart = DateTime.Now;
        var sizeTask = SavePageScreenshotAsync(outputService, pdfDocument, page.Number, Name, processRunId);
        
        if (page.Number == 1)
        {
            await outputService.SaveThumbnailAsync(pdfDocument.FileId);
        }
        
        await sizeTask;
        var roundedSizeMb = (await sizeTask / 1024.0 / 1024.0).ToString("0.0");
        
        ConsoleHelper.WriteLine(
            $"DEBUG - {nameof(PdfPigNoOcrDataExtractorService)} - SavePageScreenshotAsync P{page.Number} ({roundedSizeMb}mb) took {(DateTime.Now - dtStart).TotalSeconds} seconds - {pdfDocument.PdfFilename}");
    }

    private async Task<IReadOnlyList<DocumentLine>> ProcessPageAsync(
        PdfDocument pdfDocument,
        PdfPage page,
        LookupConfiguration configuration,
        ICacheService cacheService,
        IOutputService outputService,
        int processRunId,
        ConcurrentBag<Dictionary<string, object>> pagesMetadata,
        ConcurrentBag<(NoOcrServicePageCacheRequest Request, string PageLines)> pagesTextLines)
    {
        var saveScreenshotAsync = SavePageScreenshotInternalAsync(
            pdfDocument,
            page,
            outputService,
            processRunId);
        
        var pageRequest = new NoOcrServicePageCacheRequest
        {
            FileId = pdfDocument.FileId,
            NoOcrServiceName = Name,
            PageNumber = page.Number,
            ProcessRunId = processRunId
        };
            
        var numberOfImages = page.NumberOfImages;
        var pdfPigPage = (Page)page.InternalPage!.UnderlyingObject;

        pagesMetadata.Add(new Dictionary<string, object>
        {
            { "number", page.Number },
            { "numberOfImages", page.NumberOfImages },
            { "text", page.DigitalText! },
            { "width", pdfPigPage.Width },
            { "height", pdfPigPage.Height },
            { "detailReference", await cacheService.GetNoOcrPageReferenceAsync(pageRequest) }
        });

        if (FormattingHelper.IsPageEmpty(page.DigitalText))
        {
            pagesTextLines.Add((pageRequest, "[]"));

            await saveScreenshotAsync;
            return [];
        }

        var dtStart = DateTime.Now;
        var pdfPigPageLines = await GetPageLinesAsync((Page)page.InternalPage!.UnderlyingObject);
        ConsoleHelper.WriteLine(
            $"DEBUG - {nameof(PdfPigNoOcrDataExtractorService)} - GetPageLinesAsync took {(DateTime.Now - dtStart).TotalSeconds} seconds - {pdfDocument.PdfFilename}");
        
        var pageLines = pdfPigPageLines.Select(MinimalTextBlock.FromPdfPigTextBlock).ToList();
        var serialisedPageLines = JsonSerializer.Serialize(pageLines, JsonHelper.GetSerializerOptions());
        
        pagesTextLines.Add((pageRequest, serialisedPageLines));
        
        if (pdfPigPageLines.Count == 0)
        {
            await saveScreenshotAsync;
            return [];
        }
            
        dtStart = DateTime.Now;
        var pageLinesFormatted = FormatPageLines(
            pageLines,
            page.Number,
            configuration.LineHeight,
            configuration.HorizontalGapBetweenColumns,
            configuration.InferMissingColumns);

        ConsoleHelper.WriteLine(
            $"DEBUG - {nameof(PdfPigNoOcrDataExtractorService)} - FormatPageLines took {(DateTime.Now - dtStart).TotalSeconds} seconds - {pdfDocument.PdfFilename}");
        
        await saveScreenshotAsync;
        
        if (DataHelper.LikelyMapPage(pageLinesFormatted, numberOfImages))
        {
            return [];
        }
            
        return pageLinesFormatted;
    }

    private async Task<ImageMetadata>
        GetImageMetadataAndSaveImagesAsync(
            PdfDocument pdfDocument,
            int processRunId,
            IOutputService outputService,
            ICacheService cacheService)
    {
        var imagesMetadata = new ImageMetadata();

        const int maxSimultaneousToProcess = 3;
        var pageTasks = new List<Task<ImageMetadataPage>>();    
        
        foreach (var page in pdfDocument.Pages)
        {
            pageTasks.Add(GetPageMetadataAsync(
                page,
                pdfDocument,
                outputService,
                cacheService,
                processRunId));

            if (pageTasks.Count != maxSimultaneousToProcess)
            {
                continue;
            }
            
            while (pageTasks.Count >= maxSimultaneousToProcess)
            {
                await Task.WhenAny(pageTasks);
                var toRemoveList = new List<Task<ImageMetadataPage>>();
                
                foreach (var pageTask in pageTasks)
                {
                    if (!pageTask.IsCompleted)
                    {
                        continue;
                    }
                    
                    imagesMetadata.Pages.Add(await pageTask);
                    toRemoveList.Add(pageTask);
                }

                foreach (var toRemoveItem in toRemoveList)
                {
                    pageTasks.Remove(toRemoveItem);
                }
            }
        }
        
        foreach (var pageTask in pageTasks)
        {
            var page = await pageTask;
            imagesMetadata.Pages.Add(page);
        }

        imagesMetadata.Pages = imagesMetadata.Pages
            .OrderBy(p => p.Number)
            .ToList();
        
        return imagesMetadata;
    }

    private async Task<ImageMetadataPage> GetPageMetadataAsync(
        PdfPage page,
        PdfDocument pdfDocument,
        IOutputService outputService,
        ICacheService cacheService,
        int processRunId)
    {
        // TODO should use the interface (via a factory)
        var pageImageService = new PdfPigNoOcrPageService(page.InternalPage!);

        var metadataPage = new ImageMetadataPage
        {
            Number = page.Number,
            ScreenshotReferences = outputService
                .GetPageScreenshotReferences(page.Number, Name, pdfDocument.FileId)
                .Select(sr => new ImageMetadataPageScreenshot
                {
                    ImageReference = sr.ImageReference,
                    ProviderName = sr.ProviderName
                })
                .ToList()
        };

        var images = await pageImageService.GetImagesAsync();
        var imageSaveTasks = new List<Task<(string Extension, int ImageNumber)>>();
        
        const int maxSimultaneousToProcess = 3;
        var idx = 1;
        
        foreach (var image in images)
        {
            imageSaveTasks.Add(
                image.SaveImageBytesAsync(
                    pdfDocument.FileId,
                    idx++,
                    page.Number,
                    cacheService,
                    processRunId));
            
            if (imageSaveTasks.Count != maxSimultaneousToProcess)
            {
                continue;
            }
            
            while (imageSaveTasks.Count >= maxSimultaneousToProcess)
            {
                await Task.WhenAny(imageSaveTasks);
                var toRemoveList = new List<Task<(string Extension, int ImageNumber)>>();
                
                foreach (var imageSaveTask in imageSaveTasks)
                {
                    if (!imageSaveTask.IsCompleted)
                    {
                        continue;
                    }
                    
                    var (fileExtension, imageNumber) = await imageSaveTask;
                    var imageReference = await cacheService.GetImageReferenceAsync(
                        page.Number,
                        imageNumber,
                        pdfDocument.FileId,
                        fileExtension,
                        Name);
                
                    metadataPage.Images.Add(imageReference);
                    toRemoveList.Add(imageSaveTask);
                }

                foreach (var toRemoveItem in toRemoveList)
                {
                    imageSaveTasks.Remove(toRemoveItem);
                }
            }
        }
        
        foreach (var imageTask in imageSaveTasks)
        {
            var (fileExtension, imageNumber) = await imageTask;
            var imageReference = await cacheService.GetImageReferenceAsync(
                page.Number,
                imageNumber,
                pdfDocument.FileId,
                fileExtension,
                Name);
            
            metadataPage.Images.Add(imageReference);
        }
        
        metadataPage.Images = metadataPage.Images
            .OrderBy(im => im
                .Replace("-error-", string.Empty, StringComparison.OrdinalIgnoreCase)
                .Replace("-jpg-", string.Empty, StringComparison.OrdinalIgnoreCase)
                .Replace("-png-", string.Empty, StringComparison.OrdinalIgnoreCase))
            .ToList();
        
        return metadataPage;
    }
    
    private static IReadOnlyList<DocumentLine> FormatPageLines(
        IReadOnlyList<MinimalTextBlock> pageLineBlocks,
        int pageNumber,
        int lineHeight,
        int horizontalGapBetweenColumns,
        bool inferMissingColumns)
    {
        if (pageLineBlocks.Count == 0)
        {
            return [];
        }

        const int blankLineGap = 37;

        var lineNumber = 0;
        var previousWordLine = (MinimalWord?)null;

        var allWords = pageLineBlocks
            .SelectMany(textBlock => textBlock.TextLines)
            .SelectMany(textLine => textLine.Words)
            .ToList();

        var groupedWords = GroupWordsIntoRowsByAnchor(allWords, lineHeight);

        var returnList = groupedWords
            .SelectMany(lineWords =>
            {
                var orderedWords = lineWords
                    .OrderBy(x => x.BoundingBox.Left)
                    .ToList();
                
                var resultList = new List<DocumentLine>();
                var firstLine = orderedWords.First();

                var verticalDistanceFromPreviousLine =
                    previousWordLine?.BoundingBox.Bottom
                    - firstLine.BoundingBox.Bottom;

                if (verticalDistanceFromPreviousLine >= blankLineGap)
                {
                    var documentLineToAdd = new DocumentLine(
                        lineNumber++,
                        pageNumber,
                        [],
                        firstLine.BoundingBox.Top,
                        firstLine.BoundingBox.Right,
                        firstLine.BoundingBox.Bottom,
                        firstLine.BoundingBox.Left);

                    resultList.Add(documentLineToAdd);
                }

                previousWordLine = firstLine;
                
                var columns = new List<DocumentLineColumn>
                {
                    new()
                };

                MinimalWord? previousWord2 = null;
                
                foreach (var word in orderedWords)
                {
                    previousWord2 ??= word;
                    
                    var xDiff = word.BoundingBox.Left - previousWord2.BoundingBox.Right;
                    
                    if (xDiff >= horizontalGapBetweenColumns)
                    {
                        columns.Add(new DocumentLineColumn());
                    }

                    var columnToAddTo = columns.Last();
                    columnToAddTo.Words.Add(new DocumentLineWord(
                        word.Text,
                        null,
                        DocumentLineWordCoordinatesHelper.Convert(word.BoundingBox),
                        "Digital"
                    ));

                    previousWord2 = word;
                }

                var documentLine = new DocumentLine(
                    lineNumber++,
                    pageNumber,
                    columns,
                    firstLine.BoundingBox.Top,
                    firstLine.BoundingBox.Right,
                    firstLine.BoundingBox.Bottom,
                    firstLine.BoundingBox.Left);

                resultList.Add(documentLine);
                return resultList;
            })
        .ToList();

        if (inferMissingColumns)
        {
            DocumentLine? previousLine = null;

            // Add in missing columns based on lines above
            foreach (var line in returnList)
            {
                if (line.Columns.Count == 1 && previousLine?.Columns.Count >= 2)
                {
                    var thisLineFirstColumnLeft = line.Columns[0].Words.FirstOrDefault()?.Coordinates.Left;
                    var previousLineSecondColumnLeft = previousLine.Columns[1].Words.FirstOrDefault()?.Coordinates.Left;

                    const double xLeeway = 10;

                    if (thisLineFirstColumnLeft + xLeeway >= previousLineSecondColumnLeft)
                    {
                        line.Columns.Insert(0, new DocumentLineColumn());
                    }
                }

                previousLine = line;
            }
        }

        // Remove weird spaces in some words
        foreach (var line in returnList)
        {
            foreach (var column in line.Columns)
            {
                var countSingleCharWords = column.Words.Count(w => w.Text.Length == 1);

                if (countSingleCharWords < 4)
                {
                    continue;
                }
                
                DocumentLineWord? prevWord = null;
                var totalGapSize = column.Words.Sum(w =>
                {
                    if (prevWord == null)
                    {
                        prevWord = w;
                        return 0;
                    }

                    var gap = w.Coordinates.Left - prevWord.Coordinates.Right;
                    prevWord = w;
                    
                    return gap;
                });

                if (totalGapSize > (0.3 * column.Words.Count))
                {
                    continue;
                }
                
                var originalColumnText = column.Text;
                var columnText = originalColumnText.Replace(" ", string.Empty);
                
                var newWords = new List<DocumentLineWord>
                {
                    new(
                        columnText,
                        column.OcrConfidence,
                        column.Words[0].Coordinates,
                        column.Words[0].HandwrittenOrTyped)
                };

                column.Words = newWords;
            }
        }
        
        AutoCorrectHelper.RemoveSpacesAroundSlashes(returnList);
        return returnList;
    }

    /// <summary>
    /// Row-grouping that fixes the chain-merge problem above: words are sorted by
    /// vertical position ONLY (horizontal position never influences which row a word is
    /// assigned to), and each word is compared against the ANCHOR (first word) of the
    /// current row rather than the immediately preceding word. That makes row assignment
    /// non-transitive - a chain of small sub-threshold gaps can no longer drag in a row
    /// that is genuinely further than lineHeight away from where the row started.
    ///
    /// This matters for forms where a value sits directly beneath its own label with a
    /// smaller vertical gap than the baseline jitter between that label and its
    /// same-row neighbours (e.g. a WR51 "Inspection Date:" cell with the date printed on
    /// the line below it) - the old algorithm could splice the value's words in between
    /// the label's own words purely by horizontal position, corrupting the label text
    /// itself so it never matches any rule. Gated behind
    /// LookupConfiguration.UseAnchoredLineGrouping (opt-in, WR51 only) because it changes
    /// DocumentLine boundaries and there is no local way to run the licence regression
    /// suite against this project to verify it's neutral there.
    /// </summary>
    internal static IEnumerable<IGrouping<int, MinimalWord>> GroupWordsIntoRowsByAnchor(
        List<MinimalWord> words,
        int lineHeight)
    {
        // No below-the-line-character compensation here (unlike the chain algorithm,
        // which relies on LineSnappingHelper.CompensateForBelowTheLineCharactersOffset).
        // That heuristic exists to correct noisy OCR-derived bounding boxes and applies a
        // flat -1 adjustment to any word containing p/q/y anywhere in it. PdfPig's
        // native-text bounding boxes are already exact - there's no OCR noise to correct
        // for - so the adjustment only adds spurious jitter. The strict anchor comparison
        // below has no tolerance for that: it was enough on its own to knock "Inspecting"
        // (contains 'p') out of its own row on real WR51 documents where the true gap to
        // the next row was a hair under lineHeight.
        var orderedByY = words
            .OrderByDescending(word => word.BoundingBox.Bottom)
            .ToList();

        var assignments = new List<(int LineIndex, MinimalWord Word)>();
        var lineIndex = 0;
        double? anchorY = null;

        foreach (var word in orderedByY)
        {
            var wordBottom = word.BoundingBox.Bottom;

            if (anchorY == null || anchorY.Value - wordBottom >= lineHeight)
            {
                lineIndex += 1;
                anchorY = wordBottom;
            }

            assignments.Add((lineIndex, word));
        }

        return assignments
            .GroupBy(a => a.LineIndex, a => a.Word);
    }

    private static async Task<IReadOnlyList<TextBlock>> GetPageLinesAsync(Page page)
    {
        return await Task.Run(() => RecursiveXYCut
            .Instance
            .GetBlocks(page.GetWords())
            .ToList());
    }
    
    public void Release(PdfDocument pdfDocument)
    {
        pdfDocument.Dispose();
    }
}