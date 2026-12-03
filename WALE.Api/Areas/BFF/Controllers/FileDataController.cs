using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;
using WALE.Api.Interfaces;
using WALE.ProcessFile.Core.Enums;
using WALE.ProcessFile.Core.Helpers;
using WALE.ProcessFile.Core.Interfaces;
using WALE.ProcessFile.Core.Models;
using WRADI.Core.AbstractionLicence.Enums;
using WRADI.Core.AbstractionLicence.Interfaces;
using WRADI.Core.AbstractionLicence.Models;
using WRADI.DocumentType.WrInspectionReport.Converters;
using WRADI.DocumentType.WrInspectionReport.Models.Csv;
using WRADI.DocumentType.WrInspectionReport.Enums;
using WRADI.DocumentType.WrInspectionReport.Interfaces;
using WRADI.DocumentType.WrInspectionReport.Services;
using WRADI.Services.Cache.WrInspectionReport.Interfaces;
using WRADI.DocumentType.WrInspectionReport.Models;

namespace WALE.Api.Areas.BFF.Controllers;

[ApiController]
[Area("BFF")]
[Route("/[area]/[controller]/[action]")]
public class FileDataController(
    IOutputService outputService,
    IAbstractionLicenceOutputService abstractionLicenceOutputService,
    IUiProcessRunService uiProcessRunService,
    IFileService fileService,
    IInspectionReportFinderCacheService inspectionReportFinderCacheService,
    IWrInspectionReportSummaryReadService wrInspectionReportSummaryReadService,
    IDocumentTextService documentTextService,
    IMemoryCache memoryCache) : Controller
{
    [HttpGet]
    public async Task<ActionResult> GetWrInspectionReportsByDateAsync(
        [FromQuery] DateOnly? from,
        [FromQuery] DateOnly? to,
        [FromQuery] string? template,
        [FromQuery] int skip = 0,
        [FromQuery] int take = 100,
        [FromQuery] int? processRunId = null)
    {
        // Served from wr_inspection_report_summary, so this is one query rather than a result
        // fetch and a conversion per file.
        var summaries = await wrInspectionReportSummaryReadService.GetPerFileAsync(
            from, to, template, skip, take, processRunId);

        var discovery = await GetDiscoveryAsync();

        return Ok(summaries.Select(summary => new
        {
            fileId = summary.FileId,
            processRunId = summary.ProcessRunId,
            matchesResultId = summary.MatchesResultId,
            inspectionDate = summary.InspectionDate?.ToString("yyyy-MM-dd"),
            formDate = summary.FormDate?.ToString("yyyy-MM-dd"),
            dmsDocumentDate = summary.DmsDocumentDate?.ToString("yyyy-MM-dd"),
            dmsUploadDate = summary.DmsUploadDate?.ToString("yyyy-MM-dd"),
            sortDate = summary.SortDate?.ToString("yyyy-MM-dd"),
            dateSource = summary.DateSource.ToString(),
            dateWarning = summary.DateWarning.ToString(),
            permitNumber = summary.PermitNumber,
            originalFileName = discovery.GetValueOrDefault(summary.FileId.ToString()).FileName,
            template = summary.Template,
            completeness = summary.Completeness,
            isScan = summary.IsScan
        }));
    }

    [HttpGet]
    public async Task<ActionResult<List<(string filename, string status)>>> GetSimpleMatchResultsAsync(
        [FromQuery] int processRunId)
    {
        var result = await outputService.GetSimpleMatchResults(processRunId);
        return Ok(result);
    }
    
    [HttpGet]
    public async Task<ActionResult<MatchesResult?>> GetMatchesResultAsync(
        [FromQuery] Guid fileId,
        [FromQuery] int processRunId)
    {
        var result = await outputService.GetMatchesResultAsync(fileId, processRunId);
        return Ok(result);
    }
    
    // This version of the method just here so the generated TS client doesn't mangle some properties
    [HttpGet]
    public async Task<ActionResult<string?>> MatchesResultStringAsync([FromQuery] Guid fileId)
    {
        var result = await outputService.GetMatchesResultAsync(fileId);
        return Ok(JsonSerializer.Serialize(result, JsonHelper.GetSerializerOptions()));
    }

    // This version of the method just here so the generated TS client doesn't mangle some properties
    [HttpGet]
    public async Task<ActionResult<string?>> WrInspectionReportStringAsync(
        [FromQuery] Guid fileId,
        [FromQuery] int processRunId)
    {
        // What the run recorded, so a converter change cannot alter a past run. A run without a
        // stored form is converted here rather than reprojected, which would write today's output.
        var storedForm = await wrInspectionReportSummaryReadService.GetFormAsync(fileId, processRunId);

        if (storedForm != null)
        {
            return Ok(storedForm);
        }

        var matchesResult = await outputService.GetMatchesResultAsync(fileId, processRunId);
        if (matchesResult == null) return Ok((string?)null);

        var result = WrInspectionReportSchemaConverter.ToForm(matchesResult, null, WrInspectionReportSummaryBuilder.GetKnownTemplate(matchesResult));
        return Ok(JsonSerializer.Serialize(result, JsonHelper.GetSerializerOptions()));
    }

    [HttpGet]
    public async Task<ActionResult> GetWrInspectionReportSummariesAsync(
        [FromQuery] int processRunId)
    {
        var cacheKey = $"wr-inspection-report-summaries:{processRunId}";

        var summaries = await memoryCache.GetOrCreateAsync(
            cacheKey,
            async cacheEntry =>
            {
                cacheEntry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(10);
                return await BuildWrInspectionReportSummariesAsync(processRunId);
            });

        return Ok(summaries);
    }

    private async Task<List<object>> BuildWrInspectionReportSummariesAsync(int processRunId)
    {
        var discovery = await GetDiscoveryAsync();

        // Written as a run completes, and rebuildable on demand, so every column this list shows
        // comes back in one query.
        var projected = await wrInspectionReportSummaryReadService.GetForProcessRunAsync(processRunId);

        var rows = projected
            .Select(summary => (object)new
            {
                fileId = summary.FileId,
                originalFileName = discovery.GetValueOrDefault(summary.FileId.ToString()).FileName,
                template = summary.Template,
                date = summary.SortDate?.ToString("yyyy-MM-dd"),
                dateSource = summary.DateSource.ToString(),
                dateWarning = summary.DateWarning.ToString(),
                completeness = summary.Completeness,
                isScan = summary.IsScan
            })
            .ToList();

        // A file that failed extraction has nothing to project, but its DMS name is known from
        // discovery - without a row it appears in the list as a blank line.
        var projectedFileIds = projected.Select(summary => summary.FileId).ToHashSet();

        rows.AddRange((await outputService.GetSimpleMatchResults(processRunId))
            .Where(result => !projectedFileIds.Contains(result.FileId))
            .Select(result => (object)new
            {
                fileId = result.FileId,
                originalFileName = discovery.GetValueOrDefault(result.FileId.ToString()).FileName,
                template = (string?)null,
                date = (string?)null,
                dateSource = "None",
                dateWarning = "None",
                completeness = 0,
                isScan = false
            }));

        return rows;
    }

    /// The list shows the ingress key, which says nothing about the document. The DMS name, the
    /// permit number and the DMS date are all held only by the discovery result, keyed by the same
    /// file id.
    private async Task<Dictionary<string, DiscoveredFile>> GetDiscoveryAsync() =>
        (await inspectionReportFinderCacheService.GetInspectionReportFinderResultsAsync(0, int.MaxValue))
            .Where(result => !string.IsNullOrWhiteSpace(result.FileId))
            .GroupBy(result => result.FileId!, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(
                group => group.Key,
                group => new DiscoveredFile(
                    group.First().FileName,
                    group.First().PermitNumber,
                    group.First().DocumentDate,
                    // DMS holds an upload date for every file where a document date can be blank,
                    // but the finder does not persist it yet, so some files have no date at all.
                    UploadDate: null),
                StringComparer.OrdinalIgnoreCase);

    private record DiscoveredFile(
        string? FileName,
        string? PermitNumber,
        string? DocumentDate,
        string? UploadDate);


    [HttpGet]
    public async Task<ActionResult<MatchesResult?>> GetMatchesResultByMatchesResultIdAsync(
        [FromQuery] int matchesResultId)
    {
        var result = await outputService.GetMatchesResultAsync(matchesResultId);
        return Ok(result);
    }

    // This version of the method just here so the generated TS client doesn't mangle some properties
    [HttpGet]
    public async Task<ActionResult<string?>> GetMatchesResultByMatchesResultIdStringAsync(
        [FromQuery] int matchesResultId)
    {
        var result = await outputService.GetMatchesResultAsync(matchesResultId);
        return Ok(JsonSerializer.Serialize(result, JsonHelper.GetSerializerOptions()));
    }

    /// <summary>
    /// The dates bound sort_date, not the upload date a process run is scoped by, so the same
    /// window gives a different count here. Omitting both is the only way to reach a document with
    /// no date, which the query drops whenever a bound is given.
    /// </summary>
    [HttpGet]
    public async Task<ActionResult> ExportWrInspectionReportLatestCsvAsync(
        [FromQuery] DateOnly? from = null,
        [FromQuery] DateOnly? to = null,
        [FromQuery] string? template = null,
        [FromQuery] bool excludeInternalColumns = false,
        [FromQuery] int? processRunId = null)
    {
        var lines = await BuildLatestWrInspectionReportCsvLinesAsync(from, to, template, processRunId);
        var bytes = WrInspectionReportReportBuilder.BuildCsv(lines, excludeInternalColumns);

        return File(bytes, "text/csv", $"WR51-Latest-{DescribeWindow(from, to)}.csv");
    }

    [HttpGet]
    public async Task<ActionResult> ExportWrInspectionReportLatestXlsxAsync(
        [FromQuery] DateOnly? from = null,
        [FromQuery] DateOnly? to = null,
        [FromQuery] string? template = null,
        [FromQuery] bool excludeInternalColumns = false,
        [FromQuery] int? processRunId = null)
    {
        var lines = await BuildLatestWrInspectionReportCsvLinesAsync(from, to, template, processRunId);
        var bytes = WrInspectionReportReportBuilder.BuildXlsx(lines, excludeInternalColumns);

        return File(
            bytes,
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            $"WR51-Latest-{DescribeWindow(from, to)}.xlsx");
    }

    [HttpGet]
    public async Task<ActionResult> ExportWrInspectionReportCsvAsync(
        [FromQuery] int processRunId,
        [FromQuery] bool excludeInternalColumns = false)
    {
        var lines = await BuildWrInspectionReportCsvLinesAsync(processRunId);
        var bytes = WrInspectionReportReportBuilder.BuildCsv(lines, excludeInternalColumns);
        return File(bytes, "text/csv", $"WR51-ProcessRun-{processRunId}.csv");
    }

    [HttpGet]
    public async Task<ActionResult> ExportWrInspectionReportXlsxAsync(
        [FromQuery] int processRunId,
        [FromQuery] bool excludeInternalColumns = false)
    {
        var lines = await BuildWrInspectionReportCsvLinesAsync(processRunId);
        var bytes = WrInspectionReportReportBuilder.BuildXlsx(lines, excludeInternalColumns);
        return File(
            bytes,
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            $"WR51-ProcessRun-{processRunId}.xlsx");
    }

    [HttpGet]
    public async Task<ActionResult<Dictionary<Guid, List<LicenceFileMapEntry>>>> GetLicenceFileIdMapAsync(
        [FromQuery] int processRunId)
    {
        var result = await GetLicenceFileIdsAsync(processRunId);
        return Ok(result);
    }

    [HttpGet]
    public async Task<ActionResult<Licence?>> LicenceAsync(
        [FromQuery] Guid fileId,
        [FromQuery] int processRunId,
        [FromQuery] bool applyVerifications = false)
    {
        var result = await abstractionLicenceOutputService.GetLicenceAsync(
            fileId,
            processRunId,
            applyVerifications);
        
        return Ok(result);
    }
    
    [HttpGet]
    public async Task<ActionResult<string?>> DocumentTextAsync([FromQuery] Guid fileId)
    {
        return Ok(await documentTextService.GetDocumentTextAsync(fileId));
    }

    [HttpGet]
    public async Task<ActionResult<Licence?>> LicenceByLicenceIdAsync(
        [FromQuery] int licenceId,
        [FromQuery] bool applyVerifications = false)
    {
        var result = await abstractionLicenceOutputService.GetLicenceAsync(
            licenceId,
            applyVerifications);
        
        return Ok(result);
    }

    // This version of the method just here so the generated TS client doesn't mangle some properties
    [HttpGet]
    public async Task<ActionResult<string?>> LicenceByLicenceIdStringAsync(
        [FromQuery] int licenceId,
        [FromQuery] bool applyVerifications = false)
    {
        var result = await abstractionLicenceOutputService.GetLicenceAsync(
            licenceId,
            applyVerifications);
        
        return Ok(JsonSerializer.Serialize(result, JsonHelper.GetSerializerOptions()));
    }
    
    // This version of the method just here so the generated TS client doesn't mangle some properties
    [HttpGet]
    public async Task<ActionResult<string?>> LicenceStringAsync(
        [FromQuery] Guid fileId,
        [FromQuery] int processRunId,
        [FromQuery] bool applyVerifications = false)
    {
        var result = await abstractionLicenceOutputService.GetLicenceAsync(fileId, processRunId, applyVerifications);
        return Ok(JsonSerializer.Serialize(result, JsonHelper.GetSerializerOptions()));
    }

    [HttpGet]
    public async Task<ActionResult<IEnumerable<LinkedLicence>>> IncomingLinkedLicencesAsync(
        [FromQuery] Guid fileId,
        [FromQuery] int processRunId)
    {
        var licence = await abstractionLicenceOutputService.GetLicenceAsync(fileId, processRunId);
        var linkedLicences = licence?.LinkedLicences;

        if (linkedLicences == null)
        {
            return NotFound();
        }

        var filtered = linkedLicences
            .Where(ll => ll.ContainedIn?.Any(cc => cc.Direction == InformationDirection.Incoming) == true);

        return Ok(filtered);
    }

    [HttpGet]
    public async Task<ActionResult<IEnumerable<LinkedLicence>>> ReferencedAlongsideLinkedLicencesAsync(
        [FromQuery] Guid fileId,
        [FromQuery] int processRunId)
    {
        var licence = await abstractionLicenceOutputService.GetLicenceAsync(fileId, processRunId);
        var linkedLicences = licence?.LinkedLicences;

        if (linkedLicences == null)
        {
            return NotFound();
        }

        var filtered = linkedLicences
            .Where(ll => ll.ContainedIn?.Any(cc => cc.Direction == InformationDirection.ReferencedAlongside) == true);

        return Ok(filtered);
    }
    
    [HttpGet]
    public async Task<ActionResult<IEnumerable<LinkedLicence>>> OutgoingLinkedLicencesAsync(
        [FromQuery] Guid fileId,
        [FromQuery] int processRunId)
    {
        var licence = await abstractionLicenceOutputService.GetLicenceAsync(fileId, processRunId);
        var linkedLicences = licence?.LinkedLicences;

        if (linkedLicences == null)
        {
            return NotFound();
        }

        // Only return the outgoing links even if there are also incoming links for the same licence
        var filtered = linkedLicences
            .Where(ll => ll.ContainedIn?.Any(cc => cc.Direction == InformationDirection.Outgoing) == true)
            .ToList();

        foreach (var lic in filtered)
        {
            lic.ContainedIn = lic.ContainedIn!
                .Where(c => c.Direction == InformationDirection.Outgoing)
                .ToArray();
        }

        return Ok(filtered);
    }

    [HttpGet]
    public async Task<ActionResult<IEnumerable<LicenceSet>>> LicenceSetsAsync([FromQuery] Guid fileId)
    {
        var results = await abstractionLicenceOutputService.GetLicenceSetsAsync(fileId);
        return Ok(results);
    }

    // This version of the method just here so the generated TS client doesn't mangle some properties
    [HttpGet]
    public async Task<ActionResult<string?>> LicenceSetsStringAsync([FromQuery] Guid fileId)
    {
        var results = await abstractionLicenceOutputService.GetLicenceSetsAsync(fileId);
        return Ok(JsonSerializer.Serialize(results, JsonHelper.GetSerializerOptions()));
    }
    
    [HttpGet]
    public async Task<ActionResult<IEnumerable<LicenceSet>>> LicenceSetsByLicenceIdAsync([FromQuery] int licenceId)
    {
        var results = await abstractionLicenceOutputService.GetLicenceSetsAsync(licenceId);
        return Ok(results);
    }

    // This version of the method just here so the generated TS client doesn't mangle some properties
    [HttpGet]
    public async Task<ActionResult<string?>> LicenceSetsByLicenceIdStringAsync([FromQuery] int licenceId)
    {
        var results = await abstractionLicenceOutputService.GetLicenceSetsAsync(licenceId);
        return Ok(JsonSerializer.Serialize(results, JsonHelper.GetSerializerOptions()));
    }

    [HttpGet]
    public async Task<ActionResult<IEnumerable<LicenceSectionVerification>>> LicenceSectionVerifications(
        [FromQuery] Guid licenceFileId,
        [FromQuery] string sourceLicenceNumber)
    {
        var results = await abstractionLicenceOutputService.GetLicenceSectionVerificationsAsync(
            licenceFileId, sourceLicenceNumber);
        return Ok(results);
    }

    [HttpGet]
    public async Task<ActionResult<IEnumerable<LicenceSectionVerification>>> GetAllVerificationsAsync(
        [FromQuery] int maxProcessRunId = int.MaxValue)
    {
        var results =
            await abstractionLicenceOutputService.GetAllVerificationsAsync(maxProcessRunId);

        return Ok(results);
    }

    [HttpPost]
    public ActionResult<string[]> AggregateIds([FromBody] Aggregate[] aggregates)
        => Ok(aggregates.Select(a => a.Id).ToArray());

    [HttpPost]
    public async Task<ActionResult<int>> CreateLicenceSectionVerification(
        [FromBody] LicenceSectionVerification verification)
    {
        var result = await abstractionLicenceOutputService.SaveLicenceSectionVerificationAsync(verification);

        if (result != 0)
        {
            FireAndForgetDataRefresh(verification, true);
        }

        return Ok(result);
    }
    
    [HttpPost]
    public async Task<ActionResult<int>> UiCreateLicenceSectionVerification(
        [FromBody] LicenceSectionVerification verification)
    {
        try
        {
            var result = await abstractionLicenceOutputService.SaveLicenceSectionVerificationAsync(verification);

            if (result == 0)
            {
                return Ok(result);
            }
            
            await RefreshCurrentLicenceListData(verification);
            FireAndForgetDataRefresh(verification, false);

            return Ok(result);
        }
        catch (Exception e)
        {
            Console.WriteLine(e);
            throw;
        }
    }

    [HttpPost]
    public async Task<ActionResult<int>> DeleteLicenceSectionVerification(
        [FromBody] LicenceSectionVerification verification)
    {
        var result = await abstractionLicenceOutputService.DeleteLicenceSectionVerificationAsync(
            verification.LicenceSectionVerificationId);

        if (result != 0)
        {
            FireAndForgetDataRefresh(verification, true);
        }

        return Ok(result);
    }

    [HttpPost]
    public async Task<ActionResult<int>> DeleteLicenceSectionVerifications(
        [FromBody] LicenceSectionVerification[] verifications)
    {
        if (verifications.Length == 0)
        {
            return BadRequest("No verifications supplied.");
        }

        var result = await abstractionLicenceOutputService.DeleteLicenceSectionVerificationsAsync(
            verifications.Select(v => v.LicenceSectionVerificationId));

        if (result != 0)
        {
            // Entries share a licence file and item ID, so refreshing from the earliest process run covers them all
            FireAndForgetDataRefresh(verifications.MinBy(v => v.ProcessRunId)!, true);
        }

        return Ok(result);
    }

    private void FireAndForgetDataRefresh(LicenceSectionVerification verification, bool includeCurrentProcessRunId)
    {
        _ = Task.Run((Func<Task?>)(async () =>
        {
            try
            {
                await RefreshAffectedLicenceListData(verification, includeCurrentProcessRunId);
            }
            catch
            {
                // intentionally swallowed
            }
        }));
    }

    private async Task RefreshAffectedLicenceListData(LicenceSectionVerification verification,  bool includeCurrentProcessRunId)
    {
        var processRuns = await outputService.GetAllProcessRunsAsync();

        var currentProcessId = processRuns.OrderByDescending(x => x.ProcessRunId).FirstOrDefault()?.ProcessRunId;
        var processRunIds = new List<int>();
        
        if (includeCurrentProcessRunId)
        {
            processRunIds.Add(verification.ProcessRunId);
        }

        if (currentProcessId is > 0 &&
            currentProcessId > verification.ProcessRunId)
        {
            foreach (var processRun in processRuns
                         .Where(x => x.ProcessRunId > verification.ProcessRunId)
                         .OrderBy(x => x.ProcessRunId))
            {
                processRunIds.Add(processRun.ProcessRunId);

                if (processRun.ProcessRunId == currentProcessId)
                {
                    break;
                }
            }
        }

        if (processRunIds.Count == 0)
        {
            return;
        }
        
        var mainLicence = verification.SourceLicenceNumber;

        if (!string.IsNullOrWhiteSpace(mainLicence))
        {
            var licenceList = new List<string> { mainLicence };

            if (!string.IsNullOrWhiteSpace(verification.LicenceSectionItemId))
            {
                licenceList.Add(verification.LicenceSectionItemId);
            }

            foreach (var processRunId in processRunIds)
            {
                await uiProcessRunService.UpdateProcessRunByLicenceNumbersAsync(processRunId,
                    licenceList.ToArray());
            }
        }
    }
    
    private async Task RefreshCurrentLicenceListData(LicenceSectionVerification verification)
    {
        var mainLicence = verification.SourceLicenceNumber;

        if (!string.IsNullOrWhiteSpace(mainLicence))
        {
            var licenceList = new List<string> { mainLicence };

            if (!string.IsNullOrWhiteSpace(verification.LicenceSectionItemId))
            {
                licenceList.Add(verification.LicenceSectionItemId);
            }
            
            await uiProcessRunService.UpdateProcessRunByLicenceNumbersAsync(verification.ProcessRunId,
                licenceList.ToArray());
        }
    }

    private async Task<List<WrInspectionReportCsvLine>> BuildWrInspectionReportCsvLinesAsync(int processRunId)
    {
        var simpleResults = await outputService.GetSimpleMatchResults(processRunId);

        return await BuildCsvLinesAsync(
            simpleResults.Count,
            simpleResults.Select(Func<Task<MatchesResult?>> (result) =>
                () => outputService.GetMatchesResultAsync(result.FileId, processRunId)));
    }

    /// <summary>
    /// The flattened export keeps a document's first meter and drops the rest - 45% of meters in a
    /// sampled run.
    /// </summary>
    [HttpGet]
    public async Task<ActionResult> ExportWrInspectionReportLatestMetersCsvAsync(
        [FromQuery] DateOnly? from = null,
        [FromQuery] DateOnly? to = null,
        [FromQuery] string? template = null,
        [FromQuery] int? processRunId = null)
    {
        var forms = await BuildLatestFormsAsync(from, to, template, processRunId);
        var lines = forms.SelectMany(WrInspectionReportMeterCsvLine.FromForm).ToList();

        return File(
            WrInspectionReportReportBuilder.BuildCsv(lines),
            "text/csv",
            $"WR51-Latest-Meters-{DescribeWindow(from, to)}.csv");
    }

    [HttpGet]
    public async Task<ActionResult> ExportWrInspectionReportLatestActionsCsvAsync(
        [FromQuery] DateOnly? from = null,
        [FromQuery] DateOnly? to = null,
        [FromQuery] string? template = null,
        [FromQuery] int? processRunId = null)
    {
        var forms = await BuildLatestFormsAsync(from, to, template, processRunId);
        var lines = forms.SelectMany(WrInspectionReportActionCsvLine.FromForm).ToList();

        return File(
            WrInspectionReportReportBuilder.BuildCsv(lines),
            "text/csv",
            $"WR51-Latest-Actions-{DescribeWindow(from, to)}.csv");
    }

    private static string DescribeWindow(DateOnly? from, DateOnly? to) =>
        (from, to) switch
        {
            ({ } start, { } end) => $"{start:yyyyMMdd}-{end:yyyyMMdd}",
            ({ } start, null) => $"from-{start:yyyyMMdd}",
            (null, { } end) => $"to-{end:yyyyMMdd}",
            _ => "all"
        };

    private async Task<List<WrInspectionReportCsvLine>> BuildLatestWrInspectionReportCsvLinesAsync(
        DateOnly? from,
        DateOnly? to,
        string? template,
        int? processRunId)
    {
        var summaries = await wrInspectionReportSummaryReadService.GetPerFileAsync(
            from, to, template, 0, int.MaxValue, processRunId);

        return await BuildCsvLinesAsync(
            summaries.Count,
            summaries.Select(Func<Task<MatchesResult?>> (summary) =>
                () => outputService.GetMatchesResultAsync(summary.MatchesResultId)));
    }

    private async Task<List<WrInspectionReport>> BuildLatestFormsAsync(
        DateOnly? from,
        DateOnly? to,
        string? template,
        int? processRunId)
    {
        var summaries = await wrInspectionReportSummaryReadService.GetPerFileAsync(
            from, to, template, 0, int.MaxValue, processRunId);

        using var semaphore = new SemaphoreSlim(10);

        var tasks = summaries.Select(async summary =>
        {
            await semaphore.WaitAsync();

            try
            {
                var matchesResult = await outputService.GetMatchesResultAsync(summary.MatchesResultId);

                return matchesResult == null
                    ? null
                    : WrInspectionReportSchemaConverter.ToForm(
                        matchesResult,
                        null,
                        WrInspectionReportSummaryBuilder.GetKnownTemplate(matchesResult));
            }
            finally
            {
                semaphore.Release();
            }
        });

        var forms = await Task.WhenAll(tasks);

        return forms.Where(form => form != null).Cast<WrInspectionReport>().ToList();
    }

    /// <summary>
    /// A document whose matches result has gone is dropped rather than failing the whole export.
    /// </summary>
    private async Task<List<WrInspectionReportCsvLine>> BuildCsvLinesAsync(
        int count,
        IEnumerable<Func<Task<MatchesResult?>>> readers)
    {
        using var semaphore = new SemaphoreSlim(10);

        var tasks = readers.Select(async read =>
        {
            await semaphore.WaitAsync();

            try
            {
                var matchesResult = await read();
                if (matchesResult == null)
                {
                    return null;
                }

                var form = WrInspectionReportSchemaConverter.ToForm(matchesResult, null, WrInspectionReportSummaryBuilder.GetKnownTemplate(matchesResult));
                var line = WrInspectionReportCsvLine.FromForm(form);

                // The file's own S3 address, not a link back through this API: durable, where a
                // presigned URL lapses after an hour and a BFF link dies with API reachability.
                // Needs the reader's own AWS credentials, which this export's pipeline consumer has.
                if (matchesResult.Filename == null)
                {
                    line.Metadata__FileUrl = null;
                }
                else
                {
                    var fileUrl = fileService.GetHttpsUrl(matchesResult.Filename, StorageFolder.Ingress);

                    line.Metadata__FileUrl = fileUrl.StartsWith("http", StringComparison.OrdinalIgnoreCase)
                        ? fileUrl
                        : $"{Request.Scheme}://{Request.Host}{fileUrl}";
                }

                return line;
            }
            finally
            {
                semaphore.Release();
            }
        });

        var lines = await Task.WhenAll(tasks);
        return lines.Where(line => line != null).Cast<WrInspectionReportCsvLine>().ToList();
    }


    private async Task<Dictionary<Guid, List<LicenceFileMapEntry>>> GetLicenceFileIdsAsync(int processRunId)
    {
        var cacheKey = $"licence-file-ids:{processRunId}";

        return await memoryCache.GetOrCreateAsync(
            cacheKey,
            async cacheEntry =>
            {
                cacheEntry.AbsoluteExpirationRelativeToNow =
                    TimeSpan.FromMinutes(10);

                return await abstractionLicenceOutputService.GetLicenceFileIdsAsync(processRunId);
            }) ?? [];
    }
}