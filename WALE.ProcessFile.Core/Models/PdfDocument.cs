using System.Diagnostics.CodeAnalysis;
using SkiaSharp;
using WALE.ProcessFile.Core.Configuration;
using WALE.ProcessFile.Core.Constants;
using WALE.ProcessFile.Core.Exceptions;
using WALE.ProcessFile.Core.Interfaces;

namespace WALE.ProcessFile.Core.Models;

public class PdfDocument(
    string pdfFilename,
    Guid fileId,
    bool fromCache,
    byte[]? bytes,
    long? sizeBytes,
    IOutputService outputService,
    INoOcrPdfDocumentService noOcrPdfDocumentService,
    INoOcrAlternativePdfDocumentService noOcrAlternativePdfDocumentService,
    LookupConfiguration configuration)
{
    public bool FromCache { get; } = fromCache;
    
    public byte[]? Bytes { get; set; } = bytes;
    
    public long? SizeBytes { get; set; } = sizeBytes;

    public string PdfFilename { get; } = pdfFilename;

    /// Null if they weren't supplied with the document's metadata
    public List<ImageDetails>? Images { get; set; }

    public Guid FileId { get; set; } = fileId;

    private IFileService FileService { get; } = configuration.FileService;

    private IInternalPdfDocument? InternalDocument { get; set; }
    
    private IAlternativeImageProvider? AlternativeImageProvider { get; set; }
    
    private IOutputService OutputService { get; set; } = outputService;

    INoOcrPdfDocumentService NoOcrPdfDocumentService { get; set; } = noOcrPdfDocumentService;

    INoOcrAlternativePdfDocumentService NoOcrAlternativePdfDocumentService { get; set; } = noOcrAlternativePdfDocumentService;
    
    int SkipFileIfMoreThenPages { get; set; } = configuration.SkipFileWhenMoreThenPages;

    int SkipFileIfMoreThenImages { get; set; } = configuration.SkipFileWhenMoreThenImages;

    public async Task<(IInternalPdfDocument? Document, Exception? Exception)> OpenInternalDocumentAsync()
    {
        if (InternalDocument != null)
        {
            return (InternalDocument, null);
        }

        var (document, exception) = await NoOcrPdfDocumentService.GetPdfDocumentAsync(FileService, PdfFilename);
        InternalDocument = document;

        if (InternalDocument == null)
        {
            return (null, exception);
        }
        
        SizeBytes = InternalDocument.SizeBytes;
        Bytes = StreamToByteArray(InternalDocument.FileStream);
        
        if (Pages.Count > SkipFileIfMoreThenPages)
        {
            throw new TooManyPagesException(
                "Too many pages in this file - it is being skipped",
                Pages.Count);
        }
        
        AlternativeImageProvider = NoOcrAlternativePdfDocumentService.GetAlternativeImageProvider();
        return (InternalDocument, null);
    }

    [field: AllowNull, MaybeNull]
    public IReadOnlyList<PdfPage> Pages
    {
        get
        {
            if (field != null)
            {
                return field;
            }

            if (FromCache && InternalDocument == null)
            {
                throw new Exception("PdfDocument not initialized correctly");
            }

            var internalPages = InternalDocument!.GetPages();

            field = internalPages
                .Select(page =>
                {
                    if (page.NumberOfImages > SkipFileIfMoreThenImages)
                    {
                        throw new TooManyImagesException(
                            "Too many images on this page (in this file) - it is being skipped",
                            page.NumberOfImages,
                            internalPages.Count);
                    }

                    var screenshotPaths = OutputService.GetPageScreenshotReferences(
                        page.Number,
                        "PdfPig",
                        FileId);

                    var pdfPage = new PdfPage
                    {
                        InternalPage = page,
                        Number = page.Number,
                        NumberOfImages = page.NumberOfImages,
                        DigitalText = page.Text,
                        Width = page.Width,
                        Height = page.Height,
                        ScreenshotFilepaths = screenshotPaths
                            .Select(sp => sp.ImageReference)
                            .ToList()!
                    };

                    foreach (var (providerName, _) in screenshotPaths)
                    {
                        pdfPage.Providers.Add(new PdfPageProvider
                        {
                            Provider = providerName,
                            Text = [page.Text!]
                        });
                    }

                    return pdfPage;
                })
                .ToList();

            return field!;
        }
        set;
    }

    /// The caller owns both bitmaps and must dispose them: each is tens of megabytes of native
    /// allocation behind a managed object too small for the GC to feel any pressure over.
    public async Task<List<(string Provider, SKBitmap Bitmap)>> GetPageAsSkBitmapAsync(
        int pageNumber,
        string noOcrServiceName)
    {
        if (FromCache && InternalDocument == null)
        {
            var (document, exception) = await OpenInternalDocumentAsync();

            if (document == null)
            {
                throw new Exception($"Could not open internal document - {exception}", exception);
            }
        }

        var pdfPigBitmap = InternalDocument!.GetPageAsSkBitmap(
            pageNumber,
            3F);

        var docnetBitmap = AlternativeImageProvider!.GetPageAsSkBitmap(
            InternalDocument.FileStream,
            1080,
            1920,
            pageNumber);

        return
        [
            (noOcrServiceName, pdfPigBitmap),
            (GeneralConstants.DocnetExtractorServiceName, docnetBitmap)
        ];
    }

    public List<DocumentLine>? DocumentLines { get; set; }
    
    public ImageMetadata? ImagesMetadata { get; set; }
    
    public Dictionary<int, string>? AllDocumentLines { get; set; }
    
    public Dictionary<string, object>? PagesMetadata { get; set; }

    public void Dispose()
    {
        if (FromCache && InternalDocument == null)
        {
            return;
        }
        
        InternalDocument!.Dispose();
    }
    
    private static byte[] StreamToByteArray(Stream stream)
    {
        if (stream is MemoryStream memoryStream)
        {
            return memoryStream.ToArray();                
        }
        
        return ReadStreamFully(stream);
    }
    
    private static byte[] ReadStreamFully(Stream input)
    {
        // Jon Skeet's accepted answer on StackOverflow
        
        input.Position = 0;
        
        var buffer = new byte[16*1024];
        using var ms = new MemoryStream();
        int read;
        
        while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
        {
            ms.Write(buffer, 0, read);
        }
        
        return ms.ToArray();
    }
}