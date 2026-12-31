namespace WALE.ProcessFile.Core.Interfaces;

public interface INoOcrPdfDocumentService
{
    public Task<(IInternalPdfDocument? Document, Exception? Exception)> GetPdfDocumentAsync(
        IFileService fileService,
        string filename);
    
    string? Name { get; set; }
}