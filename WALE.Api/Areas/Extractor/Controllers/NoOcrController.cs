using Microsoft.AspNetCore.Mvc;
using WALE.Api.Areas.Extractor.Controllers.Models;
using WALE.ProcessFile.Core.Interfaces;
using WALE.ProcessFile.Core.Models.NoOcrService;

namespace WALE.Api.Areas.Extractor.Controllers;

[ApiController]
[Area("Extractor")]
[Route("/[area]/[controller]/[action]")]
public class NoOcrController(
    ICacheService cacheService,
    IOutputService outputService) : Controller
{
    [HttpPost]
    public async Task<ActionResult> SaveNoOcrPageTextLinesAsync(
    [FromBody] SaveNoOcrPageTextLinesRequest request)
    {
        await cacheService.SaveNoOcrPageTextLinesAsync(
            new NoOcrServicePageCacheRequest
            {
                FileId = request.fileId,
                PageNumber = request.pageNumber,
                NoOcrServiceName = request.noOcrServiceName,
                ProcessRunId = request.processRunId
            },
            request.pageLines!);

        return Ok();
    }
    
    [HttpPost]
    public async Task<ActionResult> SaveMultipleNoOcrPageTextLinesAsync(
        [FromBody] SaveMultipleNoOcrPageTextLinesRequest request)
    {
        await cacheService.SaveNoOcrPagesTextLinesAsync(
            request.pages
                .Select(page => (
                    new NoOcrServicePageCacheRequest
                    {
                        FileId = page.fileId,
                        PageNumber = page.pageNumber,
                        NoOcrServiceName = page.noOcrServiceName,
                        ProcessRunId = page.processRunId
                    },
                    page.pageLines!))
                .ToList());

        return Ok();
    }

    [HttpPost]
    public async Task<ActionResult> SaveNoOcrPagesMetadataAsync(
        [FromBody] SaveNoOcrPageTextLinesRequest request)
    {
        await cacheService.SaveNoOcrPagesMetadataAsync(
            new NoOcrServiceMetadataCacheRequest
            {
                FileId = request.fileId,
                NoOcrServiceName = request.noOcrServiceName,
                ProcessRunId = request.processRunId
            },
            request.pageLines!);

        return Ok();
    }
    
    [HttpPost]
    public async Task<ActionResult> SaveAllPagesTextAsync(
        [FromBody] SaveAllPagesTextRequest request)
    {
        await outputService.SaveAllPagesTextAsync(
            request.documentLines!,
            request.fileId,
            request.noOcrServiceName!,
            request.processRunId);

        return Ok();
    }
    
    [HttpPost]
    public async Task<ActionResult> SaveNoOcrImagesMetadataAsync(
        [FromBody] SaveNoOcrImagesMetadataRequest request)
    {
        await cacheService.SaveNoOcrImagesMetadataAsync(
            new NoOcrServiceMetadataCacheRequest
            {
                FileId = request.fileId,
                NoOcrServiceName = request.noOcrServiceName,
                ProcessRunId = request.processRunId
            },
            request.imagesMetadata!);

        return Ok();
    }
}