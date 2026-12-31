using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using WALE.ProcessFile.Core.Constants;
using WALE.ProcessFile.Core.Interfaces;
using WALE.ProcessFile.Core.Models;
using WALE.ProcessFile.Core.Models.Dms;

namespace WALE.Api.Areas.Extractor.Controllers;

[ApiController]
[Area("Extractor")]
[Route("/[area]/[controller]/[action]")]
public class DmsController(ICacheService cacheService) : Controller
{
    [HttpGet]
    public async Task<IActionResult> GetFileDataAsync([FromQuery] string? licenceNumber)
    {
        var dmsFileData = await cacheService.GetDmsFileDataAsync(licenceNumber);
        return Ok(dmsFileData);
    }
    
    [HttpGet]
    public async Task<IActionResult> GetAllFileDataAsync()
    {
        var dmsFileData = await cacheService.GetAllDmsFileDataAsync();
        return Ok(dmsFileData);
    }
    
    [HttpGet]
    public async Task<IActionResult> GetFileIdsAsync()
    {
        var dmsFileIdInformation =
            await cacheService.GetDmsFileIdInformationAsync();
        
        return Ok(dmsFileIdInformation);
    }
    
    [HttpGet]
    public async Task<IActionResult> GetFileIdInformationAsync([FromQuery] Guid fileId)
    {
        var dmsFileIdInformation =
            await cacheService.GetDmsFileIdInformationAsync(fileId);
        
        return Ok(dmsFileIdInformation);
    }
    
    [HttpPost]
    public async Task<ActionResult> AddFileIdInformationAsync(
        [FromBody] DmsFileIdInformation request)
    {
        await cacheService.AddDmsFileIdInformationAsync(request);
        return Ok();
    }
    
    [HttpGet]
    public async Task<IActionResult> GetExtractAsync(
        [FromQuery] int skip = 0,
        [FromQuery] int take = int.MaxValue,
        // Required rather than defaulted: a caller that omits it would otherwise be served the
        // licence extract, which reads as plausible data for any other document type.
        [FromQuery][Required] string extractType = "")
    {
        if (string.IsNullOrWhiteSpace(extractType))
        {
            return BadRequest($"extractType is required - '{DocumentTypes.AbstractionLicence}' "
                + $"or '{DocumentTypes.WrInspectionReport}'");
        }

        var dmsExtract = await cacheService.GetDmsExtractAsync(skip, take, extractType);
        return Ok(dmsExtract);
    }
    
    [HttpPost]
    public async Task<ActionResult> SaveDmsFileReaderResultAsync(
        [FromBody] DmsFileReaderResult request)
    {
        await cacheService.SaveDmsFileReaderResultAsync(request);
        return Ok();
    }
    
    [HttpGet]
    public async Task<ActionResult> GetDmsFileReaderResultsAsync()
    {
        var dmsFileReaderResults = await cacheService.GetDmsFileReaderResultsAsync();
        return Ok(dmsFileReaderResults);
    }
}