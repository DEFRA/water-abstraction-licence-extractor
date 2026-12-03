using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using WALE.ProcessFile.Core.Constants;
using WALE.ProcessFile.Core.Helpers;
using WALE.ProcessFile.Core.Interfaces;
using WALE.ProcessFile.Core.Models;
using WRADI.Services.Cache.WrInspectionReport.Interfaces;
using WRADI.Services.ProcessFile.WrInspectionReport;

// A one-shot local batch runner for WR51 - the WrInspectionReport equivalent of
// WRADI.ProcessFile.Cmd.AbstractionLicence. Bypasses SQS entirely: builds a candidate list, creates
// one real ProcessRun, then calls IFileProcessSingleService.RunAsync in-process for each candidate -
// the same class the WrInspectionReport Lambda/Local projects use, just invoked directly instead of
// via a queue message. Replaces the old hand-rolled Tools/WALE.Tools/2ndHalf/RunInspectionReportProcessRun.cs
// tool, which duplicated this logic against a hardcoded local truth-set folder rather than a real
// discovery source.
//
// Two candidate sources are supported:
//   (no args)  - InspectionReportFinderResult, the real SharePoint discovery (today's default).
//                Finder discovery always outnumbers what's actually been uploaded to S3, since a
//                person manually uploads from SharePoint with no automation linking the two.
//   "s3"       - every wr51__-prefixed key already sitting in the shared ingress bucket, so this
//                only ever processes files confirmed to actually exist, at the cost of skipping
//                anything the finder knows about but nobody's uploaded yet.
//
// An extra integer arg (e.g. "s3 51") resumes that ProcessRun instead of starting a new one,
// filtering out candidates that already have a MatchesResult for it.

var configuration = new ConfigurationBuilder()
    .AddUserSecrets<Program>(optional: true)
    .AddEnvironmentVariables()
    .Build();

await ProgramAsync(configuration, args);
return;

async Task ProgramAsync(IConfiguration configurationItem, string[] programArgs)
{
    ConsoleHelper.WriteLine($"INFO - WRADI.ProcessFile.Cmd.WrInspectionReport - Started at {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
    var startDateTimeUtc = DateTime.UtcNow;

    var useS3Source = programArgs.Any(a => string.Equals(a, "s3", StringComparison.OrdinalIgnoreCase));
    var resumeProcessRunId = programArgs
        .Select(a => int.TryParse(a, out var id) ? (int?)id : null)
        .FirstOrDefault(id => id.HasValue);

    var serviceProvider = new ServiceCollection()
        .AddWrInspectionReportFileProcessServices(configurationItem)
        .BuildServiceProvider();

    var cacheService = serviceProvider.GetRequiredService<ICacheService>();
    var outputService = serviceProvider.GetRequiredService<IOutputService>();
    var fileProcessSingleService = serviceProvider.GetRequiredService<IFileProcessSingleService>();

    await cacheService.SetupAsync();
    await outputService.SetupAsync();

    var candidates = useS3Source
        ? await GetCandidatesFromS3Async(serviceProvider)
        : await GetCandidatesFromFinderAsync(serviceProvider);

    var fileFilter = configurationItem.GetValue<string?>("FileFilter");

    if (!string.IsNullOrWhiteSpace(fileFilter))
    {
        candidates = candidates
            .Where(candidate => candidate.FilePath.StartsWith(fileFilter, StringComparison.OrdinalIgnoreCase))
            .ToList();

        ConsoleHelper.WriteLine(
            $"INFO - WRADI.ProcessFile.Cmd.WrInspectionReport - FileFilter '{fileFilter}' left "
            + $"{candidates.Count} candidate(s)");
    }

    var settingsForDescription = serviceProvider.GetRequiredService<FileProcessAppSettings>();

    var description = (useS3Source
            ? "Local batch run from S3 wr51_ prefix"
            : "Local batch run from inspection_report_finder_result")
        + (string.IsNullOrWhiteSpace(fileFilter) ? string.Empty : $", files matching '{fileFilter}'")
        + (!useS3Source && WrInspectionReportCandidateSelector.HasUploadWindow(
            settingsForDescription.UploadedFrom, settingsForDescription.UploadedTo)
            ? ", uploaded " + WrInspectionReportCandidateSelector.DescribeUploadWindow(
                settingsForDescription.UploadedFrom, settingsForDescription.UploadedTo)
            : string.Empty);

    if (candidates.Count == 0)
    {
        ConsoleHelper.WriteLine("INFO - WRADI.ProcessFile.Cmd.WrInspectionReport - No inspection report files to process");
        return;
    }

    ProcessRun processRun;

    if (resumeProcessRunId.HasValue)
    {
        var existingRun = (await outputService.GetAllProcessRunsAsync())
            .FirstOrDefault(pr => pr.ProcessRunId == resumeProcessRunId.Value);

        if (existingRun == null)
        {
            ConsoleHelper.WriteLine(
                $"ERROR - WRADI.ProcessFile.Cmd.WrInspectionReport - ProcessRunId {resumeProcessRunId.Value} not found, cannot resume");
            return;
        }

        processRun = existingRun;

        ConsoleHelper.WriteLine(
            $"INFO - WRADI.ProcessFile.Cmd.WrInspectionReport - Resuming ProcessRun {processRun.ProcessRunId}, checking {candidates.Count} candidates for ones already done...");

        var remainingCandidates = new List<(string FilePath, string PermitNumber, Guid FileId, string? DmsPath)>();

        foreach (var candidate in candidates)
        {
            var existingResult = await outputService.GetMatchesResultAsync(candidate.FileId, processRun.ProcessRunId);

            // "Done" means a real result, not just a row - an Error row (e.g. from a bug since
            // fixed) should be retried, not treated as complete.
            if (existingResult == null || string.Equals(existingResult.Status, "Error", StringComparison.OrdinalIgnoreCase))
            {
                remainingCandidates.Add(candidate);
            }
        }

        candidates = remainingCandidates;

        ConsoleHelper.WriteLine(
            $"INFO - WRADI.ProcessFile.Cmd.WrInspectionReport - {candidates.Count} candidates remaining to process");

        if (candidates.Count == 0)
        {
            ConsoleHelper.WriteLine("INFO - WRADI.ProcessFile.Cmd.WrInspectionReport - Nothing left to do, ProcessRun already complete");
            return;
        }
    }
    else
    {
        processRun = await outputService.StartProcessRunAsync(
            new ProcessRun
            {
                Description = description,
                StartDateTimeUtc = startDateTimeUtc,
                NumberOfFiles = candidates.Count,
                Status = "Batch",
                DocumentType = "WrInspectionReport"
            });

        ConsoleHelper.WriteLine(
            $"INFO - WRADI.ProcessFile.Cmd.WrInspectionReport - Created ProcessRun "
            + $"{processRun.ProcessRunId} for {candidates.Count} files, uploaded "
            + WrInspectionReportCandidateSelector.DescribeUploadWindow(
                settingsForDescription.UploadedFrom, settingsForDescription.UploadedTo));
    }

    var fileNumber = 0;

    foreach (var candidate in candidates)
    {
        fileNumber++;

        ConsoleHelper.WriteLine(
            $"INFO - WRADI.ProcessFile.Cmd.WrInspectionReport - [{fileNumber}/{candidates.Count}] {candidate.FilePath}");

        try
        {
            await fileProcessSingleService.RunAsync(
                new FileProcessSingleRequest
                {
                    FilePath = candidate.FilePath,
                    DestinationFileName = candidate.FilePath,
                    DmsPath = candidate.DmsPath,
                    FileId = candidate.FileId,
                    PermitNumber = candidate.PermitNumber,
                    RegionId = GeneralConstants.UnsetRegionCode,
                    ProcessRunId = processRun.ProcessRunId,
                    RequestedAt = DateTime.UtcNow
                },
                CancellationToken.None);
        }
        catch (Exception ex)
        {
            ConsoleHelper.WriteLine(
                $"ERROR - WRADI.ProcessFile.Cmd.WrInspectionReport - {candidate.FilePath} threw: {ex}");
        }
    }

    // Awaited here rather than left to FileProcessSingleService, which fires the same projection
    // detached when it sees the run complete. That works in a Lambda, which lives on afterwards,
    // but this is a console app: it returns from Main and the detached task dies with it, leaving
    // the run's list rows empty. Projecting is idempotent, so doing it again costs nothing.
    try
    {
        await outputService.UpdateProcessRunListProjectionAsync(processRun.ProcessRunId);

        ConsoleHelper.WriteLine(
            $"INFO - WRADI.ProcessFile.Cmd.WrInspectionReport - Projected the list for ProcessRun {processRun.ProcessRunId}");
    }
    catch (Exception ex)
    {
        ConsoleHelper.WriteLine(
            $"WARNING - WRADI.ProcessFile.Cmd.WrInspectionReport - could not project the list for "
            + $"ProcessRun {processRun.ProcessRunId}, run the RebuildWrInspectionReportSummaries tool: {ex.Message}");
    }

    ConsoleHelper.WriteLine(
        $"INFO - WRADI.ProcessFile.Cmd.WrInspectionReport - Finished at {DateTime.Now:yyyy-MM-dd HH:mm:ss}. ProcessRunId: {processRun.ProcessRunId}");
}

async Task<List<(string FilePath, string PermitNumber, Guid FileId, string? DmsPath)>> GetCandidatesFromFinderAsync(
    IServiceProvider serviceProvider)
{
    var inspectionReportFinderCacheService = serviceProvider.GetRequiredService<IInspectionReportFinderCacheService>();

    var settings = serviceProvider.GetRequiredService<FileProcessAppSettings>();

    var fileService = serviceProvider.GetRequiredService<IFileService>();

    var ingressFileNames = WrInspectionReportCandidateSelector.ToIngressFileNameSet(
        await fileService.GetAllFilesAsync());

    var selection = WrInspectionReportCandidateSelector.Select(
        await inspectionReportFinderCacheService.GetInspectionReportFinderResultsAsync(0, int.MaxValue),
        ingressFileNames);

    if (selection.NotInIngress > 0)
    {
        ConsoleHelper.WriteLine($"{selection.NotInIngress} candidates skipped because the ingress bucket "
            + "has no object for them yet - not collected, or a Word document not yet converted");
    }

    var candidates = selection.Sendable.ToList();

    if (WrInspectionReportCandidateSelector.HasUploadWindow(settings.UploadedFrom, settings.UploadedTo))
    {
        var window = WrInspectionReportCandidateSelector.DescribeUploadWindow(
            settings.UploadedFrom, settings.UploadedTo);

        var withinWindow = candidates
            .Where(candidate => WrInspectionReportCandidateSelector.IsWithinUploadWindow(
                candidate, settings.UploadedFrom, settings.UploadedTo))
            .ToList();

        ConsoleHelper.WriteLine($"INFO - WRADI.ProcessFile.Cmd.WrInspectionReport - "
            + $"{withinWindow.Count} of {candidates.Count} candidates uploaded {window}");

        var undated = WrInspectionReportCandidateSelector.CountWithoutUsableUploadDate(candidates);

        if (undated > 0)
        {
            ConsoleHelper.WriteLine($"WARNING - WRADI.ProcessFile.Cmd.WrInspectionReport - "
                + $"{undated} candidates excluded for having no usable upload date");
        }

        candidates = withinWindow;
    }

    return candidates
        .Select(candidate =>
        {
            // Prefixed, as WrInspectionReportIngressFile describes. Without it this source asked
            // for keys that do not exist, leaving the "s3" source below the only one that worked.
            var destinationFileName = WrInspectionReportIngressFile.BuildFileName(
                candidate.PermitNumber!,
                candidate.FileId!);

            return (
                FilePath: destinationFileName,
                PermitNumber: candidate.PermitNumber!,
                FileId: Guid.Parse(candidate.FileId!),
                DmsPath: (string?)candidate.FileUrl);
        })
        .ToList();
}

async Task<List<(string FilePath, string PermitNumber, Guid FileId, string? DmsPath)>> GetCandidatesFromS3Async(
    IServiceProvider serviceProvider)
{
    const string wr51Prefix = WrInspectionReportIngressFile.Prefix;

    var fileService = serviceProvider.GetRequiredService<IFileService>();
    var allFiles = await fileService.GetAllFilesAsync();

    // A Word report is not processable - filleting rejects it - and the bucket holds the Word
    // file beside the PDF ConvertWordInspectionReportsToPdf made from it, so taking both
    // processes the document twice and records a failure for the copy that cannot be read.
    return allFiles
        .Where(f => f.StartsWith(wr51Prefix, StringComparison.OrdinalIgnoreCase)
                    && f.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
        .Select(f =>
        {
            var remainder = f[wr51Prefix.Length..];
            return (
                FilePath: f,
                PermitNumber: FileHelper.ExtractPermitNumber(remainder),
                FileId: FileHelper.ExtractFileId(remainder));
        })
        .Where(c => !string.IsNullOrEmpty(c.PermitNumber) && c.FileId.HasValue)
        .Select(c => (
            FilePath: c.FilePath,
            PermitNumber: c.PermitNumber!,
            FileId: c.FileId!.Value,
            DmsPath: (string?)null))
        .ToList();
}
