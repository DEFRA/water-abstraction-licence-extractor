using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using WALE.ProcessFile.Core.Configuration;
using WALE.ProcessFile.Core.Constants;
using WALE.ProcessFile.Core.Enums;
using WALE.ProcessFile.Core.Exceptions;
using WALE.ProcessFile.Core.Helpers;
using WALE.ProcessFile.Core.Interfaces;
using WALE.ProcessFile.Core.Models;
using WALE.ProcessFile.Core.Models.Dms;
using WALE.ProcessFile.Services.AwsS3;
using WALE.ProcessFile.Services.AzureComputerVision;
using WALE.ProcessFile.Services.Cache;
using WALE.ProcessFile.Services.Docnet;
using WALE.ProcessFile.Services.Helpers;
using WALE.ProcessFile.Services.Output;
using WALE.ProcessFile.Services.PdfPig;
using WALE.ProcessFile.Services.Services;
using WALE.ProcessFile.Services.Tesseract;
using WRADI.Core.AbstractionLicence.Interfaces;
using WRADI.Core.AbstractionLicence.Models;
using WRADI.DocumentType.AbstractionLicence.Configuration;
using WRADI.DocumentType.AbstractionLicence.Converters;
using WRADI.DocumentType.AbstractionLicence.Formats;
using WRADI.DocumentType.AbstractionLicence.Helpers;
using WRADI.DocumentType.AbstractionLicence.Interfaces;
using WRADI.DocumentType.AbstractionLicence.Services;
using WRADI.ProcessFile.Cmd.AbstractionLicence;
using WRADI.Services.Cache.AbstractionLicence;
using WRADI.Services.Output.AbstractionLicence;


var configuration = new ConfigurationBuilder()
    .AddUserSecrets<Program>(
        optional: true)
    .AddEnvironmentVariables()
    .Build();

await ProgramAsync(configuration);
return;

async Task ProgramAsync(IConfiguration configurationItem)
{
    ConsoleHelper.WriteLine($"INFO - WALE.Cmd - Started at {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
    var startDateTimeUtc = DateTime.UtcNow;
    
    var services = ConfigureServices(configurationItem);

    var cacheService = services.CacheService!;
    var abstractionLicenceCacheService = services.AbstractionLicenceCacheService!;
    var outputService = services.OutputService!;
    var abstractionLicenceOutputService = services.AbstractionLicenceOutputService!;

    var pdfDataExtractors = services.PdfDataExtractorServices!;
    var maxConcurrentScrapers = services.MaxConcurrentScrapers;
    var regionCodes = (configuration.GetValue<string?>("RegionCode") ?? string.Empty)
        .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Select(value => int.TryParse(value, out var code)
            ? code
            : throw new ArgumentException($"RegionCode '{value}' is not a region number (1-8)"))
        .ToHashSet();
    var includeNonLiveLicences = configuration.GetValue<bool>("IncludeNonLiveLicences");
    var fileFilter = configuration.GetValue<string?>("FileFilter");
    var fileFilters = (fileFilter ?? string.Empty)
        .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    var maxFiles = configuration.GetValue<int?>("MaxFiles");
    var resumeProcessRunId = configuration.GetValue<int?>("ResumeProcessRunId");

    if (services.RefreshCache)
    {
        await cacheService.ClearCacheAsync();
    }

    await cacheService.SetupAsync();
    await outputService.SetupAsync();

    var firstNamesTask = cacheService.GetFirstNamesAsync();
    var licenceNumberSuccessorsTask = abstractionLicenceCacheService.GetNaldLicenceNumberHistoryAsync();
    
    var abstractionAndImpoundmentLicencesTask =
        SharedHelper.GetNaldImpoundmentAndAbstractionLicencesAsync(abstractionLicenceCacheService);
    
    var (filesToProcess, _) =
        await DmsHelper.GetDmsAndNaldFilesAndMappingAsync(
            services.FileService!,
            services.DmsReportPath!,
            false,
            abstractionLicenceCacheService,
            configuration.GetValue<bool>("CheckWeHaveFileToProcess"),
            includeNonLiveLicences);

    // For debugging uncheck sections of the following
    filesToProcess = filesToProcess
        .Where(x => x.Key.Contains("12504008__a9196f4f-0124-5f68-73d9-cdeaf2406539.pdf", StringComparison.OrdinalIgnoreCase))
        //            || x.Key.Contains("12205074r01__026c84d5-1fd0-49a0-ad1c-80e5a66acb54.pdf", StringComparison.OrdinalIgnoreCase))
       //     || x.Key.Contains("12100052__3ac7b78d-5f02-136b-a52a-15b8148f1c12.pdf", StringComparison.OrdinalIgnoreCase))
        //.Where(x => x.Key.Contains("12301001", StringComparison.OrdinalIgnoreCase))
        .Where(x => regionCodes.Count == 0 || regionCodes.Contains(x.Value.Item2.RegionCode))
        .Where(x => x.Value.Item2.RegionCode == 3)
        .Where(x => fileFilters.Length == 0
            || fileFilters.Any(filter => x.Key.Contains(filter, StringComparison.OrdinalIgnoreCase)))
        .Take(maxFiles ?? int.MaxValue)
        .ToDictionary(
            filePath => filePath.Key,
            filePath => filePath.Value);
    
    // Resuming needs no separate path: CheckExclusiveAccess hands back the stored matches_result
    // for any file already finished in the run, so the files are converted again without being
    // extracted again, and the licence set phase gets the groups it died without.
    var processRunTask = resumeProcessRunId != null
        ? GetProcessRunToResumeAsync(outputService, resumeProcessRunId.Value)
        : outputService.StartProcessRunAsync(
        new ProcessRun
        {
            Description = (services.FileService!.IngressFolderPath == "N/A"
                    ? string.Empty
                    : $"Run using {services.FileService.IngressFolderPath}, ")
                + (regionCodes.Count == 0
                    ? "all regions"
                    : string.Join(" + ", regionCodes.Order().Select(RegionHelper.GetRegionName)))
                + (includeNonLiveLicences ? ", including non-live licences" : string.Empty)
                + (string.IsNullOrWhiteSpace(fileFilter) ? string.Empty : $", files matching '{fileFilter}'")
                + (maxFiles == null ? string.Empty : $", capped at {maxFiles} files"),
            StartDateTimeUtc = startDateTimeUtc,
            NumberOfFiles = filesToProcess.Count
        });

    var firstNamesCsv = await firstNamesTask;
    var processRun = await processRunTask;

    var abstractionAndImpoundmentLicences = await abstractionAndImpoundmentLicencesTask;
    var licenceNumberSuccessors = await licenceNumberSuccessorsTask;

    var licenceNumberService = new AbstractionLicenceNumber(
        abstractionAndImpoundmentLicences,
        licenceNumberSuccessors);
        
    services.LicenceNumberService = licenceNumberService;
    
    var naldLinkedLicenceHelper = await NaldLinkedLicenceHelper.CreateAsync(
        abstractionLicenceCacheService,
        licenceNumberService);

    var licenceSetGroups = new List<IReadOnlyList<LicenceSet>>();
    
    var lookupConfig = new LookupConfiguration(
        AbstractionLicenceLabelConfiguration.GetLabels(),
        firstNamesCsv,
        services.FileService,
        services.CacheService!,
        services.OutputService!,
        services.LicenceNumberService!,
        null,
        null,
        services.DmsLookupService!,
        GeneralConstants.UnsetRegionCode,
        DateTime.Now,
        naldLinkedLicenceHelper: naldLinkedLicenceHelper,
        lockInProcess: true,
        savePurposeMapping: false);
    
    try
    {
        var scrapingTasks = new List<Task<List<LicenceSet>>>();
        var processCount = 1;
        
        var shuffledFilesToProcess = filesToProcess.OrderBy(_ => Guid.NewGuid()).ToList();
        
        // Shuffling helps to get less locks, as files tend to be linked to other files with similar numbers
        foreach (var (filePath, (dmsFileData, naldLicence)) in shuffledFilesToProcess)
        {
            if (services.DelayPerProcessMs > 0)
            {
                await Task.Delay(services.DelayPerProcessMs);
            }

            var loopLookupConfig = lookupConfig.Clone();
            loopLookupConfig.RegionId = naldLicence.RegionCode;
            
            var pdfDataExtractor = pdfDataExtractors.First(extractor => !extractor.InUse);
            pdfDataExtractor.InUse = true;
            
            scrapingTasks.Add(
                ScrapeDocumentAsync(
                    filePath,
                    processCount++,
                    processRun.NumberOfFiles,
                    pdfDataExtractor,
                    processRun,
                    loopLookupConfig,
                    abstractionLicenceCacheService,
                    dmsFileData,
                    naldLicence.LicenceNumber,
                    services.NaldDataLookupService!));

            while (scrapingTasks.Count >= maxConcurrentScrapers)
            {
                await Task.WhenAny(scrapingTasks);
                var toRemoveList = new List<Task<List<LicenceSet>>>();
                
                foreach (var scrapingTask in scrapingTasks)
                {
                    if (!scrapingTask.IsCompleted)
                    {
                        continue;
                    }

                    var scrapeResultLicenceSets = scrapingTask.Result;

                    if (scrapeResultLicenceSets.Count != 0)
                    {
                        licenceSetGroups.Add(scrapeResultLicenceSets);
                    }
                    
                    toRemoveList.Add(scrapingTask);
                }

                foreach (var toRemoveItem in toRemoveList)
                {
                    scrapingTasks.Remove(toRemoveItem);
                }
            }
        }

        foreach (var scrapingTask in scrapingTasks)
        {
            var scrapeResultLicenceSets = await scrapingTask;

            if (scrapeResultLicenceSets.Count == 0)
            {
                continue;
            }

            licenceSetGroups.Add(scrapeResultLicenceSets);
        }

        foreach (var pdfDataExtractor in pdfDataExtractors)
        {
            pdfDataExtractor.Dispose();
        }
    }
    catch (Exception e)
    {
        ConsoleHelper.WriteLine($"ERROR - WALE.Cmd - Error during scraping: {e}");
        throw;
    }

    ConsoleHelper.WriteLine($"INFO - WALE.Cmd - All scraped at {DateTime.Now:yyyy-MM-dd HH:mm:ss}");

    // TODO some logging during the below (as it takes > 1 min with 2000 files, with no output)
    
    var allLicenceSets = await AbstractionLicenceSchemaConverter.AddAdditionalLicenceSetsAsync(
        licenceSetGroups,
        lookupConfig,
        services.NaldDataLookupService!);

    ConsoleHelper.WriteLine($"INFO - WALE.Cmd - Converted into all licence sets at {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
    AbstractionLicenceSchemaConverter.CalculateCombinedAggregates(allLicenceSets);

    ConsoleHelper.WriteLine($"INFO - WALE.Cmd - Calculated combined aggregates at {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
    
    // Recalculate licence set groups
    licenceSetGroups = allLicenceSets
        .GroupBy(ls => ls.LicenceSetId)
        .Select(IReadOnlyList<LicenceSet> (g) => g.ToList())
        .ToList();
    
    var failedGroups = await SharedHelper.UpdateAndSaveLicenceSetsAsync(
        licenceSetGroups,
        allLicenceSets,
        abstractionLicenceOutputService,
        processRun,
        continueOnError: true);

    if (failedGroups > 0)
    {
        ConsoleHelper.WriteLine($"ERROR - WALE.Cmd - {failedGroups} licence set groups did not save; "
            + $"re-run with ResumeProcessRunId={processRun.ProcessRunId} to finish them");
    }

    ConsoleHelper.WriteLine($"INFO - WALE.Cmd - Saved licence sets at {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
    await abstractionLicenceOutputService.FinishProcessRunAsync(processRun);
    
    ConsoleHelper.WriteLine($"INFO - WALE.Cmd - Starting Licence List Data Refresh processing at {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
    
    FireAndForgetDataRefresh(abstractionLicenceOutputService, processRun);
    
    ConsoleHelper.WriteLine($"INFO - WALE.Cmd - Finished Licence List Data Refresh at {DateTime.Now:yyyy-MM-dd HH:mm:ss}");

    ConsoleHelper.WriteLine($"INFO - WALE.Cmd - Finished processing at {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
    ConsoleHelper.WriteLine(
        $"INFO - WALE.Cmd - Finished all in {(processRun.EndDateTimeUtc!.Value - processRun.StartDateTimeUtc!.Value).TotalSeconds} seconds - process run id {processRun.ProcessRunId}");
    
    ConsoleHelper.Flush();
}

async Task<ProcessRun> GetProcessRunToResumeAsync(IOutputService outputService, int processRunId)
{
    var processRuns = await outputService.GetAllProcessRunsAsync();

    var processRun = processRuns.Find(run => run.ProcessRunId == processRunId)
        ?? throw new InvalidOperationException($"Process run {processRunId} was not found to resume");

    ConsoleHelper.WriteLine($"INFO - WALE.Cmd - Resuming process run {processRunId} "
        + $"({processRun.NumberOfFiles} files), extraction will be served from its saved results");

    return processRun;
}

void FireAndForgetDataRefresh(IAbstractionLicenceOutputService abstractionLicenceOutputService, ProcessRun processRun)
{
    _ = Task.Run((Func<Task?>)(async () =>
    {
        try
        {
            await abstractionLicenceOutputService
                .UpdateLicenceListProcessRunAsync(processRun.ProcessRunId);
        }
        catch
        {
            // intentionally swallowed
        }
    }));
}

async Task<List<LicenceSet>> ScrapeDocumentAsync(
    string pdfFilename,
    int fileNumber,
    int totalNumber,
    IPdfDataExtractorService pdfDataExtractor,
    ProcessRun processRun,
    LookupConfiguration lookupConfig,
    IAbstractionLicenceCacheService cacheService,
    DmsFileData dmsDataForFile,
    string naldLicenceNumber,
    INaldDataLookupService naldDataLookupService)
{
    var dtStart = DateTime.Now;
    
    ConsoleHelper.WriteLine($"INFO - WALE.Cmd:{pdfDataExtractor.Id} - Started {pdfFilename} ({fileNumber} of " +
        $"{totalNumber}) at {dtStart:yyyy-MM-dd HH:mm:ss}");

    // The per-file record the single-file service already writes on the SQS path. Without it a
    // run has no list of what it dispatched, so a file that produced no result of any kind can
    // be counted but never named. The insert is ON CONFLICT DO UPDATE, so a retry is safe.
    var processRunFile = await lookupConfig.OutputService.AddProcessRunFileAsync(
        new ProcessRunFile
        {
            ProcessRunId = processRun.ProcessRunId,
            FileName = pdfFilename
        });

    try
    {
        var previouslyParsedFiles = new List<string>
        {
            pdfFilename
        };

        var (stopExecution, alreadySaved, matchesResult) = await pdfDataExtractor.GetMatchesAsync(
            pdfFilename,
            dmsDataForFile,
            lookupConfig,
            previouslyParsedFiles,
            processRun.ProcessRunId);

        if (stopExecution)
        {
            return [];
        }

        if (alreadySaved != true)
        {
            await pdfDataExtractor.SaveMatchResultAsync(
                matchesResult!,
                dmsDataForFile.FileId,
                processRun.ProcessRunId,
                lookupConfig.UseLockExclusivity);
        }

        ConsoleHelper.WriteLine(
            $"INFO - WALE.Cmd:{pdfDataExtractor.Id} - Started ToLicenceSetsAsync {dmsDataForFile.FileId} ({fileNumber} of {totalNumber}) at {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        
        var licenceSets = await AbstractionLicenceSchemaConverter.ToLicenceSetsAsync(
            matchesResult!,
            pdfDataExtractor,
            processRun.ProcessRunId,
            lookupConfig,
            cacheService,
            naldDataLookupService,
            dmsDataForFile,
            naldLicenceNumber);

        var duration = (DateTime.Now - dtStart).TotalMilliseconds;
        ConsoleHelper.WriteLine(
            $"INFO - WALE.Cmd:{pdfDataExtractor.Id} - Finished (save licence sets etc..) {dmsDataForFile.FileId} ({fileNumber} of {totalNumber}) in {duration}ms at {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        
        return licenceSets;
    }
    // NotScraped rather than Error: the file was not attempted, and rather than leaving the
    // claim stub at InProgress, which cannot be told from a file that died mid-flight.
    catch (TooManyPagesException ex)
    {
        var reason = $"Skipped: {ex.NumberOfPages} pages";

        ConsoleHelper.WriteLine(
            $"WARNING - WALE.Cmd:{pdfDataExtractor.Id}  - Skipped ({fileNumber} of {totalNumber}) as too many pages");

        await RecordSkippedAsync(reason);
        return [];
    }
    catch (TooManyImagesException ex)
    {
        var reason = $"Skipped: {ex.NumberOfImages} images on one page of {ex.NumberOfPages}";

        ConsoleHelper.WriteLine(
            $"WARNING - WALE.Cmd:{pdfDataExtractor.Id}  - Skipped ({fileNumber} of {totalNumber}) as too many images");

        await RecordSkippedAsync(reason);
        return [];
    }
    catch (Exception ex)
    {
        ConsoleHelper.WriteLine($"FATAL ERROR - WALE.Cmd:{pdfDataExtractor.Id}  - {pdfFilename} threw fatal error - {ex}");

        processRunFile.ErrorMessage = ex.Message;
        await lookupConfig.OutputService.ReportErrorProcessRunFileAsync(processRunFile);

        // The result is already saved Ok by this point, so without this a post-extraction failure
        // reads as a clean success and a re-run skips the file. Status mapping mirrors
        // PdfDataExtractorService, which keeps a transient row reclaimable.
        try
        {
            await lookupConfig.OutputService.SaveErrorMatchesResultAsync(
                pdfFilename,
                dmsDataForFile.FileId,
                processRun.ProcessRunId,
                ex.ToString(),
                lookupConfig.UseLockExclusivity,
                ex is OcrServiceTransientException
                    ? ScrapeStatus.TransientError
                    : ScrapeStatus.Error);
        }
        catch (Exception saveEx)
        {
            // Reporting must not take down the run; the console line above is then the only record.
            ConsoleHelper.WriteLine(
                $"ERROR - WALE.Cmd:{pdfDataExtractor.Id} - could not record the fatal for {pdfFilename} - {saveEx}");
        }

        return [];
    }
    finally
    {
        pdfDataExtractor.InUse = false;
    }

    async Task RecordSkippedAsync(string reason)
    {
        processRunFile.ErrorMessage = reason;
        await lookupConfig.OutputService.ReportErrorProcessRunFileAsync(processRunFile);

        try
        {
            await lookupConfig.OutputService.SaveErrorMatchesResultAsync(
                pdfFilename,
                dmsDataForFile.FileId,
                processRun.ProcessRunId,
                reason,
                lookupConfig.UseLockExclusivity,
                ScrapeStatus.NotScraped);
        }
        catch (Exception saveEx)
        {
            ConsoleHelper.WriteLine(
                $"WARNING - WALE.Cmd:{pdfDataExtractor.Id} - could not record the skip for {pdfFilename}: {saveEx.Message}");
        }
    }
}

ConfiguredServices ConfigureServices(
    IConfiguration configurationForServices)
{
    var maxConcurrentScrapers =
        configurationForServices.GetRequiredValue<int>(
            "ConcurrentCount");

    var regenerateMappingJson =
        configurationForServices.GetRequiredValue<bool>(
            "REGENERATE_MAPPING_JSON");

    var loadAiJs =
        configurationForServices.GetRequiredValue<bool>(
            "LOAD_AI_JS");

    var refreshCache =
        configurationForServices.GetRequiredValue<bool>(
            "RefreshCache");

    var reportTemplatePath =
        configurationForServices.GetRequiredValue<string>(
            "ReportTemplatePath");

    var outputFolder =
        configurationForServices.GetRequiredValue<string>(
            "OutputFolder");

    var listDataPath =
        configurationForServices.GetRequiredValue<string>(
            "ListDataPath");

    var processRunsDataPath =
        configurationForServices.GetRequiredValue<string>(
            "ProcessRunsDataPath");

    var internalDataPath =
        configurationForServices.GetRequiredValue<string>(
            "InternalDataPath");

    var licenceDataPath =
        configurationForServices.GetRequiredValue<string>(
            "LicenceDataPath");

    var licenceSetsDataPath =
        configurationForServices.GetRequiredValue<string>(
            "LicenceSetsDataPath");

    var thumbnailImageDataPath =
        configurationForServices.GetRequiredValue<string>(
            "ThumbnailImageDataPath");

    var fullImageDataPath =
        configurationForServices.GetRequiredValue<string>(
            "FullImageDataPath");

    var fileMappingPath =
        configurationForServices.GetRequiredValue<string>(
            "FileMappingPath");

    var dotnetPath =
        configurationForServices.GetRequiredValue<string>(
            "DotnetPath");

    var tesseractExeName =
        configurationForServices.GetRequiredValue<string>(
            "TesseractExeName");

    var tesseractExeDirectory =
        configurationForServices.GetRequiredValue<string>(
            "TesseractExeDirectory");

    var tessDataPrefix =
        configurationForServices.GetRequiredValue<string>(
            "TESSDATA_PREFIX");

    var apiBaseUrl =
        configurationForServices.GetRequiredValue<string>(
            "ApiBaseUrl");

    var delayPerProcessMs =
        configurationForServices.GetValue<int?>(
            "DelayPerProcessMs")
        ?? 200;

    var apiRequestsPerSecond =
        configurationForServices.GetValue<int?>(
            "ApiRequestsPerSecond")
        ?? 50;
    
    // One process, so it takes the whole budget; the Lambda path divides it across instances.
    var reservedConcurrency =
        configurationForServices.GetValue<int?>(
            "ReservedConcurrency")
        ?? 1;

    var requestsPerSecond = HttpHelper.PerInstanceRequestsPerSecond(
        apiRequestsPerSecond,
        reservedConcurrency);

    ConsoleHelper.WriteLine($"INFO - {nameof(HttpHelper)} - pacing API calls at "
        + $"{requestsPerSecond}/sec per instance ({apiRequestsPerSecond}/sec "
        + $"shared across {reservedConcurrency})");

    var httpClient = HttpHelper.GetResilientHttpClient(
        apiBaseUrl,
        300,
        requestsPerSecond);

    var fileServiceType =
        configurationForServices.GetValue<string>(
            "FileServiceType")
        ?? "api";

    IFileService fileService;

    switch (fileServiceType.ToLowerInvariant())
    {
        case "api":
            fileService = new ApiFileService(httpClient);
            break;

        case "s3":
        {
            var accessKey =
                configurationForServices.GetRequiredValue<string>(
                    "AwsS3AccessKey");

            var secretKey =
                configurationForServices.GetRequiredValue<string>(
                    "AwsS3SecretKey");

            var regionName =
                configurationForServices.GetRequiredValue<string>(
                    "AwsRegionName");

            var ingressBucketName =
                configurationForServices.GetRequiredValue<string>(
                    "AwsS3BucketName");
            
            var assetsBucketName =
                configurationForServices.GetRequiredValue<string>(
                    "AwsS3AssetsBucketName");            

            fileService = new AwsS3FileService(
                regionName,
                ingressBucketName,
                assetsBucketName,
                assetsBucketName.Replace("assets", "licencefiles"),
                accessKey,
                secretKey,
                null);

            break;
        }

        default:
        {
            var pdfFolderPath =
                configurationForServices.GetRequiredValue<string>(
                    "PdfFolderPath");

            if (!pdfFolderPath.EndsWith('/'))
            {
                pdfFolderPath += "/";
            }

            fileService = new LocalFileService(pdfFolderPath);
            break;
        }
    }

    var cacheService =
        new ApiCacheService(httpClient);

    IAbstractionLicenceCacheService
        abstractionLicenceCacheService =
            new ApiAbstractionLicenceCacheService(
                httpClient);

    var outputService =
        new ApiOutputService(httpClient);

    IAbstractionLicenceOutputService
        abstractionLicenceOutputService =
            new ApiAbstractionLicenceOutputService(
                httpClient);

    var messageQueueService =
        new ApiMessageQueueService(httpClient);

    var pdfPigDocumentService =
        new PdfPigNoOcrPdfDocumentService();

    var docnetAlternativeDocumentService =
        new DocnetNoOcrAlternativePdfDocumentService();

    var pdfDataExtractors =
        new List<IPdfDataExtractorService>();

    var azureAiVisionEndpoint =
        configurationForServices.GetRequiredValue<string>(
            "AzureAIVisionEndpoint");

    var azureAiVisionKey =
        configurationForServices.GetRequiredValue<string>(
            "AzureAIVisionKey");

    for (var idx = 0;
         idx < maxConcurrentScrapers;
         idx++)
    {
        var id = idx + 1;

        var pdfPigNoOcr =
            new PdfPigNoOcrDataExtractorService();

        var tesseractOcrSparse =
            new TesseractOcrDataExtractorService(
                tessDataPrefix,
                WALE.ProcessFile.Core.Enums.PageSegMode
                    .SparseTextOsd,
                cacheService,
                outputService,
                dotnetPath,
                tesseractExeName,
                tesseractExeDirectory,
                id);

        var tesseractOcrDefault =
            new TesseractOcrDataExtractorService(
                tessDataPrefix,
                WALE.ProcessFile.Core.Enums.PageSegMode.Auto,
                cacheService,
                outputService,
                dotnetPath,
                tesseractExeName,
                tesseractExeDirectory,
                id);

        var azureAiServices =
            new AzureAiVisionOcrDataExtractorService(
                azureAiVisionEndpoint,
                azureAiVisionKey,
                cacheService,
                outputService,
                id);

        var pdfDataExtractor =
            new PdfDataExtractorService(
                pdfPigNoOcr,
                [
                    tesseractOcrSparse,
                    tesseractOcrDefault,
                    azureAiServices
                ],
                cacheService,
                outputService,
                pdfPigDocumentService,
                docnetAlternativeDocumentService,
                messageQueueService,
                id);

        pdfDataExtractors.Add(pdfDataExtractor);
    }

    var naldDataLookupService = new NaldDataLookupService(
        abstractionLicenceCacheService,
        abstractionLicenceOutputService,
        new MemoryCache(new MemoryCacheOptions()));
    
    return new ConfiguredServices
    {
        CacheService = cacheService,
        OutputService = outputService,
        AbstractionLicenceCacheService = abstractionLicenceCacheService,
        AbstractionLicenceOutputService = abstractionLicenceOutputService,
        NaldDataLookupService = naldDataLookupService,
        LicenceNumberService = null,
        DmsLookupService = new DmsLookupService(),
        PdfDataExtractorServices = pdfDataExtractors,
        MaxConcurrentScrapers = maxConcurrentScrapers,
        OutputFolder = outputFolder,
        RegenerateMappingJson = regenerateMappingJson,
        FileService = fileService,
        ReportTemplatePath = reportTemplatePath,
        LoadAiJs = loadAiJs,
        ListDataPath = listDataPath,
        ProcessRunsDataPath = processRunsDataPath,
        InternalDataPath = internalDataPath,
        LicenceDataPath = licenceDataPath,
        LicenceSetsDataPath = licenceSetsDataPath,
        ThumbnailImageDataPath = thumbnailImageDataPath,
        FullImageDataPath = fullImageDataPath,
        RefreshCache = refreshCache,
        DmsReportPath = fileMappingPath,
        DelayPerProcessMs = delayPerProcessMs
    };
}