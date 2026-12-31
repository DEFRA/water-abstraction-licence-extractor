using System.Collections.Concurrent;
using WALE.ProcessFile.Core.Helpers;
using WALE.ProcessFile.Core.Interfaces;
using WALE.ProcessFile.Core.Models;
using WALE.ProcessFile.Core.Models.Dms;

namespace WALE.ProcessFile.Services.Services;

/// <param name="loadAllUpFront">
/// Fetches every licence's file data on the first lookup, rather than a request for each licence. Worth it for a
/// process that looks up many, but not for one that handles a file at a time.
/// </param>
public class DmsLookupService(bool loadAllUpFront = false) : IDmsLookupService
{
    private readonly Lock _loadAllLock = new();
    private Task<Dictionary<string, DmsFileData>?>? _allDmsFileData;

    private readonly ConcurrentDictionary<string, DmsFileData?> _dmsFileDataCache = new();
    
    public async Task<DmsFileData?> GetDmsFileDataAsync(
        string? licenceNumber,
        ICacheService cacheService)
    {
        if (string.IsNullOrEmpty(licenceNumber))
        {
            return null;
        }
        
        if (_dmsFileDataCache.TryGetValue(licenceNumber, out var cachedData))
        {
            return cachedData;
        }
        
        if (loadAllUpFront && await GetAllAsync(cacheService) is { } allDmsFileData)
        {
            // Trailing whitespace never reached the API, as it was the end of a URL
            return allDmsFileData.GetValueOrDefault(licenceNumber.TrimEnd());
        }

        var dmsFileData = await cacheService.GetDmsFileDataAsync(licenceNumber);
        _dmsFileDataCache.TryAdd(licenceNumber, dmsFileData);
        
        return dmsFileData;
    }

    private Task<Dictionary<string, DmsFileData>?> GetAllAsync(ICacheService cacheService)
    {
        lock (_loadAllLock)
        {
            return _allDmsFileData ??= LoadAllAsync(cacheService);
        }
    }

    private static async Task<Dictionary<string, DmsFileData>?> LoadAllAsync(ICacheService cacheService)
    {
        try
        {
            return await cacheService.GetAllDmsFileDataAsync();
        }
        catch (Exception exception)
        {
            // Not fatal, as they can still be looked up one at a time
            ConsoleHelper.WriteLine($"WARNING - {nameof(DmsLookupService)} - could not get all DMS file data, "
                + $"looking up each licence instead - {exception.Message}");

            return null;
        }
    }
}