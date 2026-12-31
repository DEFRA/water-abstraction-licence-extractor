using System.Diagnostics;
using Microsoft.AspNetCore.SignalR;
using WALE.Api.Areas.BFF.SignalR;
using WALE.Api.Interfaces;
using WALE.ProcessFile.Core.Enums;
using WALE.ProcessFile.Core.Helpers;
using WALE.ProcessFile.Core.Interfaces;
using WALE.ProcessFile.Core.Models;
using WALE.ProcessFile.Services.Formats;
using WRADI.Core.AbstractionLicence.Interfaces;
using WRADI.Core.AbstractionLicence.Models;
using WRADI.DocumentType.AbstractionLicence.Helpers;

namespace WALE.Api.Services;

public class UiProcessRunService( 
    IAbstractionLicenceOutputService abstractionLicenceOutputService,
    ILicenceListItemModelService licenceListItemModelService,
    ILicenceListRepository licenceListRepository,
    IOutputService outputService,
    IHubContext<ProcessHub> hubContext,
    TimeProvider? timeProvider = null)
    : IUiProcessRunService
{
    // An empty name clears back to the generated description rather than storing a blank.
    public Task UpdateProcessRunNameAsync(int processRunId, string? name)
    {
        return outputService.UpdateProcessRunNameAsync(
            processRunId,
            string.IsNullOrWhiteSpace(name) ? null : name.Trim());
    }

    public async Task<string> UpdateLicenceListProcessRunAsync(int processRunId)
    {
        try
        {
            var query = new ProcessRunQuery
            {
                Skip = 0,
                Take = int.MaxValue
            };
            var stopwatch = new Stopwatch();
            stopwatch.Start();
            var processRunRawDataList = await GetProcessRunRawDataList(
                processRunId,
                query,
                includeNotScraped: true);
            ConsoleHelper.WriteLine($"UpdateLicenceListProcessRunAsync - started - processRunId-{processRunId} for {processRunRawDataList.Count} licences at {DateTime.UtcNow}");

            await UpdateLicenceListRepo(processRunRawDataList);
        
            stopwatch.Stop();
            ConsoleHelper.WriteLine($"UpdateLicenceListProcessRunAsync - completed - in {stopwatch.Elapsed.TotalSeconds} seconds - processRunId-{processRunId} for {processRunRawDataList.Count} licences at {DateTime.UtcNow}");

            await NotifyCompletedAsync(processRunId, stopwatch.Elapsed.TotalSeconds);
            return $"Updated Process Run: {processRunId} for {processRunRawDataList.Count} licences";
        }
        catch (Exception e)
        {
            ConsoleHelper.WriteLine($"UpdateLicenceListProcessRunAsync - ERROR - started - processRunId-{processRunId} with {e.Message}");

            await NotifyFailedAsync(processRunId);
            throw;
        }
     
    }

    public async Task<string> UpdateProcessRunByLicenceNumbersAsync(int processRunId, string[] licenceNumbers)
    {
        var stopwatch = new Stopwatch();
        stopwatch.Start();
        ConsoleHelper.WriteLine($"UpdateProcessRunByLicenceNumbersAsync - started - processRunId-{processRunId} for {licenceNumbers.Length} licences at {DateTime.UtcNow}");
       
        var query = new ProcessRunQuery
        {
            Skip = 0,
            Take = int.MaxValue,
            LicenceNumbers = licenceNumbers
        };

        var processRunRawDataList = await GetProcessRunRawDataList(
            processRunId,
            query,
            includeNotScraped: true);
        await UpdateLicenceListRepo(processRunRawDataList);
        
        stopwatch.Stop();
        ConsoleHelper.WriteLine($"UpdateProcessRunByLicenceNumbersAsync - time taken - {stopwatch.Elapsed.Seconds} seconds - Completed - processRunId-{processRunId} for {processRunRawDataList.Count} DB licences found to be updated for trigger licences : {string.Join(",", licenceNumbers)} at {DateTime.UtcNow}");

        return $"Updated Process Run: {processRunId} for {processRunRawDataList.Count} licences";
    }
    
    public async Task<IReadOnlyList<OutputListDataItem>> GetProcessRunRawDataList(
        int processRunId,
        ProcessRunQuery query,
        bool includeNotScraped = false)
    {
        var verificationsBySectionTask =
            abstractionLicenceOutputService.GetVerificationLookupsBySectionNameAsync(processRunId);
        var licenceNumberFlagReasonsTask =
            abstractionLicenceOutputService.GetLicenceNumberFlagReasonsAsync(processRunId);
        
        var licences = await abstractionLicenceOutputService.GetLicencesSearchAsync(
            processRunId,
            query,
            includeNotScraped);
        var licenceSets =
            await abstractionLicenceOutputService.GetLicenceSetsAsync(processRunId, licences);
        
        var verificationsBySection = await verificationsBySectionTask;
        var licenceNumberFlagReasons = await licenceNumberFlagReasonsTask;
        
        var paginationOutputLines = licences
            .Where(licence => licence.Status == ScrapeStatus.Ok
                || (includeNotScraped && licence.Status is ScrapeStatus.NotScraped or ScrapeStatus.NotFound))
            .Select(licence => JsOutputHelper.ToOutputLine(
                licence,
                licenceSets))
            .ToList();
        
        var paginationOutputLinesWithAgg = paginationOutputLines
            .Where(pol => pol.Aggregates?.Length > 0)
            .ToList();
        
        var paginationListData = JsOutputHelper.ToListData(
            paginationOutputLines,
            processRunId,
            verificationsBySection);

        var paginationListDataWithAgg = paginationListData
            .Where(pol => pol.aggregates?.Length > 0)
            .ToList();
        
        foreach (var listDataItem in paginationListData)
        {
            if (!licenceNumberFlagReasons.TryGetValue(listDataItem.licenceId, out var flagReason))
            {
                continue;
            }
            
            listDataItem.isLicenceNumberFlagged = true;
            listDataItem.licenceNumberFlagReason = flagReason;
        }

        return paginationListData;
    }
    
    private async Task UpdateLicenceListRepo(IReadOnlyList<OutputListDataItem> processRunRawDataList)
    {
        var dbItems = licenceListItemModelService
            .ConvertToUpsertLicenceListItems(processRunRawDataList)
            .ToList();

        const int maxRetries = 3;
        var processedCount = 0;
        const int batchSize = 75;
        var totalListCount = processRunRawDataList.Count;

        foreach (var batch in dbItems.Chunk(batchSize))
        {
            var attempt = 0;

            while (true)
            {
                try
                {
                    await licenceListRepository.UpsertLicenceListItemManyAsync(batch);
                    
                    processedCount += batch.Length;

                    ConsoleHelper.WriteLine(
                        $"DataRefresh - Now processed {processedCount} of {totalListCount} data items to process");

                    break;
                }
                catch (Exception exception) when (attempt < maxRetries)
                {
                    ConsoleHelper.WriteLine(
                        $"DataRefresh - ERROR - Exception on update - {exception.Message} on count of {processedCount} data items processed");

                    attempt++;

                    var delay = TimeSpan.FromSeconds(
                        Math.Pow(2, attempt));

                    await Task.Delay(
                        delay,
                        timeProvider ?? TimeProvider.System);
                }
                catch (Exception exception)
                {
                    ConsoleHelper.WriteLine(
                        $"DataRefresh - ERROR - Final Exception on update - {exception.Message} on count of {processedCount} data items processed");

                    // Retries are used up, so fail the refresh instead of looping or reporting it complete
                    throw;
                }
            }
        }
    }
    
    private async Task NotifyCompletedAsync(int processRunId, double secondsTaken)
    {
        await hubContext.Clients.All
            .SendAsync("ProcessCompleted", new
            {
                ProcessRunId = processRunId,
                Status = "Completed",
                Message = $"Licence List Data refresh completed successfully for process run {processRunId} in {secondsTaken:F2} seconds."
            });
    }

    private async Task NotifyFailedAsync(int processRunId)
    {
        await hubContext.Clients.All
            .SendAsync("ProcessFailed", new
            {
                ProcessRunId = processRunId,
                Status = "Failed",
                Message = $"Licence List Data refresh failed for process run {processRunId}."
            });
    }
}