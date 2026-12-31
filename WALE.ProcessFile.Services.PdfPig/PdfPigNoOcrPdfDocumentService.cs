using System.Text;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Rendering.Skia;
using WALE.ProcessFile.Core.Constants;
using WALE.ProcessFile.Core.Exceptions;
using WALE.ProcessFile.Core.Interfaces;
using WALE.ProcessFile.Services.PdfPig.Models;

namespace WALE.ProcessFile.Services.PdfPig;

public class PdfPigNoOcrPdfDocumentService : INoOcrPdfDocumentService
{
    public async Task<(IInternalPdfDocument? Document, Exception? Exception)> GetPdfDocumentAsync(
        IFileService fileService,
        string filename)
    {
        var (fileStream, exception) = await fileService.GetFileAsStreamAsync(filename, true);

        if (fileStream == null)
        {
            return (null, exception);
        }
        
        var sizeBytes = fileStream.Length;

        ThrowIfTruncated(fileStream, filename);

        var document = PdfDocument.Open(
            fileStream,
            new ParsingOptions
            {
                UseLenientParsing = true,
                SkipMissingFonts = true,
                FilterProvider = ExpandedPdfPigFilterProvider.Instance,
                ClipPaths = false
            });

        document.AddSkiaPageFactory();
        return (new PdfPigInternalPdfDocument(document, fileStream, sizeBytes), null);
    }

    // A partly-uploaded file reaches PdfPig as "Could not find an xref trailer", which reads as a
    // parse bug rather than a bad file, and costs the whole download first. Both markers are
    // checked, and only in the tail, so a file PdfPig could still recover is left to it.
    private static void ThrowIfTruncated(Stream fileStream, string filename)
    {
        const int tailLength = 4096;

        if (!fileStream.CanSeek || fileStream.Length == 0)
        {
            return;
        }

        var length = (int)Math.Min(tailLength, fileStream.Length);
        var tail = new byte[length];

        fileStream.Seek(-length, SeekOrigin.End);
        fileStream.ReadExactly(tail, 0, length);
        fileStream.Seek(0, SeekOrigin.Begin);

        var tailText = Encoding.ASCII.GetString(tail);

        if (tailText.Contains("%%EOF", StringComparison.Ordinal)
            || tailText.Contains("startxref", StringComparison.Ordinal))
        {
            return;
        }

        throw new TruncatedDocumentException(
            $"{filename} ends without %%EOF or startxref in its last {length} bytes "
            + $"of {fileStream.Length}, so the upload is incomplete");
    }

    public string? Name { get; set; } = GeneralConstants.PdfPigDataExtractorServiceName;
}