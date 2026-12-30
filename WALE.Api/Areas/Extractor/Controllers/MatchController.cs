using Microsoft.AspNetCore.Mvc;
using WALE.Api.Areas.Extractor.Controllers.Models;
using WALE.ProcessFile.Core.Interfaces;

namespace WALE.Api.Areas.Extractor.Controllers;

[ApiController]
[Area("Extractor")]
[Route("/[area]/[controller]/[action]")]
public class MatchController(IOutputService outputService) : Controller
{
    [HttpPost]
    public async Task<IActionResult> SaveAsync([FromBody] SaveMatchRequest matchRequest)
    {
        await outputService.SaveMatchAsync(
            matchRequest.matchesResultId,
            matchRequest.labelName!,
            matchRequest.labelGroupName!,
            matchRequest.data!);
        
        return Ok();
    }
    
    [HttpPost]
    public async Task<IActionResult> SaveMultipleAsync([FromBody] SaveMatchesRequest matchesRequest)
    {
        await outputService.SaveMatchesAsync(matchesRequest.matches!);
        return Ok();
    }
}