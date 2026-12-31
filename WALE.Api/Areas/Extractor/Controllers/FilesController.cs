using Microsoft.AspNetCore.Mvc;
using WALE.Api.Constants;
using WALE.ProcessFile.Core.Enums;
using WALE.ProcessFile.Core.Interfaces;

namespace WALE.Api.Areas.Extractor.Controllers;

[ApiController]
[Area("Extractor")]
[Route("/[area]/[controller]/[action]")]
public class FilesController(IFileService fileService) : Controller
{
    [HttpGet]
    public async Task<ActionResult> GetAsync(
        [FromQuery] string filename,
        [FromQuery] int chunkIndex = 0,
        [FromQuery] int chunkSize = int.MaxValue)
    {
        var chunkIndexSet = chunkIndex != 0;
        var chunkSizeSet = chunkSize != int.MaxValue;
        
        if (chunkIndexSet || chunkSizeSet)
        {
            var bytes = await fileService.GetFileAsBytesAsync(filename, chunkIndex, chunkSize);
            
            if (bytes == null || bytes.Length == 0)
            {
                return NotFound();
            }
            
            return File(bytes, "application/octet-stream");
        }
        
        var data = await fileService.GetFileAsStreamAsync(filename, false);

        if (data.Stream == null)
        {
            return NotFound(data.Exception?.ToString());
        }
        
        return File(data.Stream, IngressFormats.ContentTypeForFile(filename));
    }
    
    [HttpGet]
    public async Task<ActionResult> ExistsAsync(
        [FromQuery] string filename,
        [FromQuery] string folder)
    {
        var isAssets = "assets".Equals(folder, StringComparison.OrdinalIgnoreCase);
        
        var data = await fileService.ExistsAsync(
            filename,
            isAssets ? StorageFolder.Assets : StorageFolder.Ingress);
        
        return Ok(data);
    }
}