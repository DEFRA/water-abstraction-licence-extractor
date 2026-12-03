using WALE.Tools._1stHalf;
using WALE.Tools._2ndHalf;
using WALE.Tools._2ndHalf.ImportNaldData;
using WALE.ProcessFile.Core.Constants;
using WALE.Tools.Config;

string workflow;
//workflow = "FilesAvailableForLicenceIdentificationExtract";
//workflow = "ImportNaldData";
//workflow = "ImportDmsData AbstractionLicence";
//workflow = "RemoveRedundantFilesFromS3";
//workflow = "ClearCacheMultiple";
workflow = "GenerateLicenceReaderExtract";
//workflow = "ImportOverrideData";
//workflow = "CopyS3Files";
//workflow = "ForceLowercaseS3Files";
//workflow = "GenerateLinkedLicencesCsv";
//workflow = "PurposeMapper";
//workflow = "GenerateS3Thumbnails";

// Also selectable from the command line: "<workflow> [argument]".
if (args.Length > 0)
{
    workflow = args[0];
}
else if (workflow.Contains(' '))
{
    args = workflow.Split(' ');
    workflow = args[0];
}

// The second argument is whatever the chosen workflow wants, so it is only read as a run id
// when it parses as one - ImportDmsData takes an extract type in the same slot.
var processRunId = args.Length > 1 && int.TryParse(args[1], out var processRunIdArgument)
    ? processRunIdArgument
    : 3453;//112;//1707;
var localPdfFolder = KeyConfig.PdfFolder5; //KeyConfig.PdfFolderForDuplicates; //KeyConfig.PdfFolder5;
var duplicateResultsFilePath = Path.Combine(KeyConfig.PdfFolderForDuplicates, "Download_Info_20260218-2.xlsx"); // File comes from JP
var folderPathUsername = "xxx";

switch (workflow)
{
    case "ImportNaldData": // FREQUENT - Import needed to import NALD data from CSVs (from FME S3) into the DB
        return await ImportNaldData.ImportAsync();
    
    case "ImportDmsData": // FREQUENT - Import needed to import DMS data from XLSX file (local fs) into the DB
        // Second argument is the required extract type: "ImportDmsData WrInspectionReport".
        return await ImportDmsData.ImportAsync(args.Length > 1 ? args[1] : null);

    case "HarvestAggregateVerifications": // Write the aggregate judgements people made in the
        // portal into the accuracy harness's ground truth
        return await HarvestAggregateVerifications.RunAsync(
            args.Length > 1 ? args[1] : $"{KeyConfig.PdfFolder}/truth-abstraction-licence",
            args.Length > 2 ? args[2] : null);

    case "ConvertWordInspectionReportsToPdf": // FREQUENT - Convert the Word-format WR51 reports
        // already in the ingress bucket to PDF, in place, so a run can read them
        return await ConvertWordInspectionReportsToPdf.RunAsync();

    case "RebuildWrInspectionReportSummaries": // FREQUENT - Project a WR51 process run's results into
        // wr_inspection_report_summary, which the date-driven report list reads. Derived data, so
        // re-running is safe, including against a run that is still in progress.
        return await RebuildWrInspectionReportSummaries.RebuildAsync(processRunId);

    case "ImportOverrideData": // FREQUENT - Import needed to import override data from XLSX file (local fs) into the DB
        return await ImportOverrideData.ImportAsync();

    case "GenerateLicenceEstateExport": // Hand another team the extraction output: a run as a zip
        // of one JSON file per licence, or one licence with a third argument:
        // "GenerateLicenceEstateExport 134 2/27/18/158/R01"
        return await GenerateLicenceEstateExport.GenerateAsync(
            processRunId,
            args.Length > 2 ? args[2] : null);

    case "RebuildDocumentText": // AFTER A FORMAT BUMP - Re-derive stored document text so reads
        // and the estate export serve a stored row instead of deriving it per request
        return await RebuildDocumentText.RebuildAsync();
 
    case "GenerateLicenceReaderExtract": // FREQUENT - Foreach file in storage, scrape (and feed into the DB);
        // - DOI (that will be used in Live Licence Identification)
        // - Licence number
        // - Which template does it match
        // - Fetch number of pages
        // Addendum / schedule

        var includeVersionMatch = false;
        return await GenerateLicenceReaderExtract.GenerateLicenceReaderExtractAsync(includeVersionMatch);
    
    case "CopyS3Files": // FREQUENT - Promotion of S3 files between environments (e.g. DEV to TST)
        await CopyS3Files.RunAsync();
        break;
    
    case "DuplicateLicenceIdentificationExtractBySize": // INFREQUENT - Identify duplicates by file size
        return await DuplicateLicenceIdentificationExtract.GenerateDuplicateLicenceIdentificationExtractAsync(
            duplicateResultsFilePath,
            localPdfFolder,
            false);
    
    case "GenerateAggregatesCsvForTesting": // INFREQUENT - A file to give to James and team
        return await GenerateAggregatesCsvForTesting.GenerateCsvForTestingAsync(processRunId);
    
    case "GenerateLinkedLicencesCsv": // NOT ENVISIONED TO BE USED ANY LONGER - Generates a linked licence
        // file for Mitin and Shaun
        await GenerateLinkedLicencesCsv.GenerateCsvAsync(processRunId);
        break;
    
    case "FilesAvailableForLicenceIdentificationExtract": // SUPERSEDED BY API / THIS PRODUCES REPORT
        // Identify all filenames and metadata (s3/local) that we  have stored (feeds into other process). May
        // be useful to find deltas of downloaded files
        
        await InventoryFileGenerator.GenerateWaterPdfsFolderInventoryAsync(folderPathUsername);
        break;
    
    case "DuplicateLicenceIdentificationExtract": // OBSOLETE - Identify duplicates by name
        await DuplicateLicenceIdentificationExtract.GenerateDuplicateLicenceIdentificationExtractAsync(
            duplicateResultsFilePath,
            KeyConfig.PdfFolderForDuplicates,
            true);
        break;
    
    case "RemoveRedundantFilesFromS3": // ONE-OFF - Remove duplicate and files with incorrect names in S3
        await RemoveRedundantFilesFromS3.RunAsync();
        break;
    
    case "ClearCacheMultiple": // ONE-OFF - Clear multiple caches
        await ClearCacheMultiple.RunAsync();
        break;
    
    case "GenerateEALicenceFeaturesCsv": // ONE-OFF - Pull licence features out a file
        await GenerateEaLicenceFeaturesCsv.GenerateCsvAsync(processRunId);
        break;
    
    case "PopulateCachedImageWidthAndHeights": // ONE-OFF - Populate image widths and heights for cached images
        await PopulateCachedImageWidthAndHeights.PopulateWidthAndHeightsAsync();
        break;
    
    case "UpdateCachedImageWidthAndHeightsFilenames": // ONE-OFF - Populate image widths and heights for cached images
        await UpdateCachedImageWidthAndHeightsFilenames.PopulateWidthAndHeightsAsync();
        break;
    
    case "GenerateUnknownSectionLinkedLicencesCsv": // ONE-OFF - A debugging file
        await GenerateUnknownSectionLinkedLicencesCsv.GenerateCsvAsync(processRunId);
        break;
    
    case "OverrideAddIncrements": // ONE OFF - Add increment info to override file
        var overrideRootPath = $"/Users/{folderPathUsername}/Documents/GitHub/water-abstraction-licence-finder/WRADI.LicenceFinder.Cmd.Services/Resources";
        await OverrideAddIncrements.GenerateOverrideFileAsync(overrideRootPath);
        break;
    
    case "TestsForAiPrompts": // POC - An old POC in AI prompts to read files
        await TestsForAiPrompts.TestsForAiPromptsAsync();
        break;
    
    case "ForceLowercaseS3Files": // UNCOMMONLY USED - Fix casing of S3 files
        await ForceLowercaseS3Files.RunAsync();
        break;
    
    case "PurposeMapper": // One-off, or a few times
        await PurposeMapperSinglePurpose.RunAsync(processRunId);
        break;
    
    case "GenerateS3Thumbnails": // One-off
        await GenerateS3Thumbnails.RunAsync(processRunId);
        break;

    case "GenerateS3ThumbnailsWrInspectionReport": // Backfill - WR51 equivalent of the above
        await GenerateS3ThumbnailsWrInspectionReport.RunAsync(processRunId);
        break;

    case "BackfillPageScreenshotThumbnailsToS3": // ONE-OFF - WRADI-377, run this one first (smallest table)
        await BackfillImagesToS3.BackfillPageScreenshotThumbnailsAsync();
        break;

    case "BackfillImageOnPageToS3": // ONE-OFF - WRADI-377, run second
        await BackfillImagesToS3.BackfillImageOnPageAsync();
        break;

    case "BackfillPageScreenshotsToS3": // ONE-OFF - WRADI-377, run last (86k rows)
        await BackfillImagesToS3.BackfillPageScreenshotsAsync();
        break;
}

return 0;