using WALE.ProcessFile.Core.Configuration;
using WALE.ProcessFile.Core.Models;

namespace WALE.ProcessFile.Core.Interfaces;

public interface INoOcrDataExtractorService
{
    public Task<(PdfDocument? Document, Exception? Exception)> GetPdfDocumentAsync(
        string pdfFileName,
        Guid fileId,
        IOutputService outputService,
        ICacheService cacheService,
        INoOcrPdfDocumentService noOcrPdfDocumentService,
        INoOcrAlternativePdfDocumentService noOcrAlternativePdfDocumentService,
        LookupConfiguration configuration,
        int processRunId,
        bool shouldFilletExternally);
    
    public Task<(List<DocumentLine> Lines, Dictionary<int, string> LinesByPage, Dictionary<string, object> PagesMetadata)> 
        GetTextLinesFromPdfAndSaveScreenshotsPageTextLinesAndMetadataAsync(
            PdfDocument pdfDocument,
            LookupConfiguration configuration,
            ICacheService cacheService,
            IOutputService outputService,
            int processRunId);

    public Task<int> SavePageScreenshotAsync(
        IOutputService outputService,
        PdfDocument pdfDocument,
        int pageNumber,
        string pdfServiceName,
        int processRunId);
    
    public void Release(PdfDocument pdfDocument);
    
    public string Name { get; }
}