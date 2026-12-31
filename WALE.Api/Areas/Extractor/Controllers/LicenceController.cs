using System.Text.Json;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using WALE.Api.Areas.Extractor.Controllers.Models;
using WALE.ProcessFile.Core.Configuration;
using WALE.ProcessFile.Core.Exceptions;
using WALE.ProcessFile.Core.Helpers;
using WALE.ProcessFile.Core.Interfaces;
using WALE.ProcessFile.Core.Models;
using WALE.ProcessFile.Core.Models.OcrService;
using WRADI.Core.AbstractionLicence.Interfaces;
using WRADI.Core.AbstractionLicence.Models;

namespace WALE.Api.Areas.Extractor.Controllers;

[ApiController]
[Area("Extractor")]
[Route("/[area]/[controller]/[action]")]
public class LicenceController(
    ICacheService cacheService,
    IOutputService outputService,
    IFileService fileService,
    IAbstractionLicenceOutputService abstractionLicenceOutputService,
    INoOcrDataExtractorService noOcrDataExtractorService,
    INoOcrPdfDocumentService noOcrPdfDocumentService,
    INoOcrAlternativePdfDocumentService noOcrAlternativePdfDocumentService) : Controller
{
    [HttpGet]
    public async Task<IActionResult> GetAllAsync(
        [FromQuery] int processRunId,
        [FromQuery] int skip = 0,
        [FromQuery] int take = int.MaxValue)
    {
        var licences = await abstractionLicenceOutputService.GetLicencesAsync(
            processRunId,
            skip,
            take);
        
        return Ok(licences);
    }

    [HttpGet]
    public async Task<IActionResult> GetByLicenceIdAsync(
        [FromQuery] int licenceId,
        [FromQuery] bool applyVerifications = false)
    {
        var licence = await abstractionLicenceOutputService.GetLicenceAsync(licenceId, applyVerifications);
        return Ok(licence);
    }
    
    [HttpGet]
    public async Task<IActionResult> GetByFileIdAsync(
        [FromQuery] Guid fileId,
        [FromQuery] int processRunId,
        [FromQuery] bool applyVerifications = false)
    {
        var licence = await abstractionLicenceOutputService.GetLicenceAsync(fileId, processRunId, applyVerifications);
        return Ok(licence);
    }

    [HttpGet]
    public async Task<IActionResult> GetByLicenceNumberAsync(
        [FromQuery] string licenceNumber,
        [FromQuery] int processRunId,
        [FromQuery] bool applyVerifications = false)
    {
        var licence = await abstractionLicenceOutputService.GetLicenceAsync(licenceNumber, processRunId, applyVerifications);
        return Ok(licence);
    }
    
    [HttpPost]
    public async Task<IActionResult> SaveAsync(
        [FromBody] SaveLicenceRequest request)
    {
        var licence = JsonSerializer.Deserialize<Licence>(
            request.licence!,
            JsonHelper.GetSerializerOptions())!;
        
        var returnId = await abstractionLicenceOutputService.SaveLicenceAsync(
            licence,
            request.processRunId);

        return Ok(returnId);
    }

    [HttpPost]
    public async Task<IActionResult> SaveLicencesAsync(
        [FromBody] SaveLicencesRequest request)
    {
        var licences = request.licences
            .Select(licence => JsonSerializer.Deserialize<Licence>(licence, JsonHelper.GetSerializerOptions())!)
            .ToList();

        var returnIds = await abstractionLicenceOutputService.SaveLicencesAsync(
            licences,
            request.processRunId);

        return Ok(returnIds);
    }
    
    [HttpPost]
    public async Task<IActionResult> UpdateAsync(
        [FromBody] UpdateLicenceRequest request)
    {
        var licence = JsonSerializer.Deserialize<Licence>(
            request.licence!,
            JsonHelper.GetSerializerOptions())!;
        
        await abstractionLicenceOutputService.UpdateLicenceAsync(
            licence,
            request.licenceId,
            request.processRunId);

        return Ok();
    }
    
    [HttpPost]
    public async Task<IActionResult> SaveLicenceSetAsync(
        [FromBody] SaveLicenceSetRequest request)
    {
        var licenceSet = JsonSerializer.Deserialize<LicenceSet>(
            request.licenceSet!,
            JsonHelper.GetSerializerOptions())!;

        foreach (var licence in licenceSet.Licences)
        {
            licence.NoneSchemaData = JsonHelper.MakeJsonElementDictionaryNative(
                licence.NoneSchemaData);
        }
        
        await abstractionLicenceOutputService.SaveLicenceSetAsync(
            licenceSet,
            request.processRunId);

        return Ok();
    }
    
    [HttpPost]
    public async Task<IActionResult> ReplaceLicenceSetsAsync(
        [FromBody] ReplaceLicenceSetsRequest request)
    {
        var licenceSet = JsonSerializer.Deserialize<LicenceSet>(
            request.licenceSet!,
            JsonHelper.GetSerializerOptions())!;

        foreach (var licence in licenceSet.Licences)
        {
            licence.NoneSchemaData = JsonHelper.MakeJsonElementDictionaryNative(
                licence.NoneSchemaData);
        }

        await abstractionLicenceOutputService.ReplaceLicenceSetsAsync(
            licenceSet,
            request.replacedLicenceSetIds,
            request.processRunId);

        return Ok();
    }

    [HttpPost]
    public async Task<IActionResult> SaveLicenceSetsAsync(
        [FromBody] SaveLicenceSetsRequest request)
    {
        var licenceSets = JsonSerializer.Deserialize<Dictionary<string, LicenceSet>>(
            request.licenceSets!,
            JsonHelper.GetSerializerOptions())!;

        foreach (var licenceSet in licenceSets)
        {
            foreach (var licence in licenceSet.Value.Licences)
            {
                licence.NoneSchemaData = JsonHelper.MakeJsonElementDictionaryNative(
                    licence.NoneSchemaData);
            }
        }
        
        await abstractionLicenceOutputService.SaveLicenceSetsAsync(
            licenceSets,
            request.fileId,
            request.processRunId);

        return Ok();
    }

    [HttpPost]
    public async Task<IActionResult> FilletDocumentAsync([FromBody] FilletDocumentRequest request)
    {
        if (request.pdfFileName == null)
        {
            return BadRequest($"{nameof(request.pdfFileName)} is null");
        }
        
        if (request.fileId == Guid.Empty)
        {
            return BadRequest($"{nameof(request.fileId)} is not set");
        }
        
        PdfDocument? pdfDocument;
        Exception? exception;

        // Both exceptions are control flow: the pipeline skips these files on purpose, so they
        // must not escape as a 500.
        try
        {
            (pdfDocument, exception) = await noOcrDataExtractorService.GetPdfDocumentAsync(
                request.pdfFileName!,
                request.fileId,
                outputService,
                cacheService,
                noOcrPdfDocumentService,
                noOcrAlternativePdfDocumentService,
                GetMinimalLookupConfiguration(
                    request.skipFileWhenMoreThenPages,
                    request.skipFileWhenMoreThenImages,
                    request.regionId),
                request.processRunId,
                false);
        }
        catch (TooManyPagesException ex)
        {
            return UnprocessableEntity(new FilletSkippedResponse
            {
                Reason = FilletSkippedResponse.TooManyPages,
                NumberOfPages = ex.NumberOfPages
            });
        }
        catch (TooManyImagesException ex)
        {
            return UnprocessableEntity(new FilletSkippedResponse
            {
                Reason = FilletSkippedResponse.TooManyImages,
                NumberOfPages = ex.NumberOfPages,
                NumberOfImages = ex.NumberOfImages
            });
        }
        catch (TruncatedDocumentException ex)
        {
            return UnprocessableEntity(new FilletSkippedResponse
            {
                Reason = FilletSkippedResponse.Truncated,
                Detail = ex.Message
            });
        }
        catch (Exception ex)
        {
            var typeName = ex.GetType().Name;
            var isNotFound = typeName.Contains("NotFound", StringComparison.InvariantCultureIgnoreCase)
                || typeName.Contains("NoSuchKey", StringComparison.InvariantCultureIgnoreCase);
            
            return UnprocessableEntity(new FilletSkippedResponse
            {
                Reason = isNotFound ? FilletSkippedResponse.NotFound : FilletSkippedResponse.Unknown,
                Detail = ex.Message
            });
        }
        
        if (pdfDocument == null)
        {
            return BadRequest($"Pdf document '{request.pdfFileName}' is not cached and could not be loaded to be filleted. {exception}");
        }
        
        var rawMetadata = new MetadataCollection
        {
            AllDocumentLines = pdfDocument.AllDocumentLines!,
            ImageMetadata = pdfDocument.ImagesMetadata!,
            PagesMetadata = pdfDocument.PagesMetadata!,
            SizeBytes = pdfDocument.SizeBytes,
            // Always the caller's next request otherwise
            Images = await cacheService.GetImagesAsync(new OcrServiceImageDataCacheRequest
            {
                FileId = request.fileId,
                NoOcrServiceName = noOcrDataExtractorService.Name
            })
        };
        
        const string alreadyCached = "ALREADY_CACHED";
        const string filleted = "FILLETED";
        
        var responseObject = new FilletDocumentResponse
        {
            Result = pdfDocument.FromCache ? alreadyCached : filleted,
            Metadata = rawMetadata
        };
        
        return Ok(responseObject);
    }

    private LookupConfiguration GetMinimalLookupConfiguration(
        int skipFileWhenMoreThenPages,
        int skipFileWhenMoreThenImages,
        int regionId)
    {
        return new LookupConfiguration(
            [],
            [],
            fileService,
            cacheService,
            outputService,
            null!,
            null!,
            null!,
            null!,
            regionId,
            DateTime.Now,
            skipFileIfMoreThenPages: skipFileWhenMoreThenPages > 0
                ? skipFileWhenMoreThenPages
                : LookupConfiguration.DefaultSkipFileIfMoreThenPages,
            skipFileIfMoreThenImages: skipFileWhenMoreThenImages > 0
                ? skipFileWhenMoreThenImages
                : LookupConfiguration.DefaultSkipFileIfMoreThenImages);
    }
}