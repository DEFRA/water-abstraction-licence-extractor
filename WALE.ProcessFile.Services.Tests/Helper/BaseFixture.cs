using WALE.ProcessFile.Core.Helpers;
using WRADI.Core.AbstractionLicence.Interfaces;

namespace WALE.ProcessFile.Services.Tests.Helper;

public class BaseFixture : IDisposable
{
    private readonly SemaphoreSlim _firstNamesLock = new(1, 1);

    public Task<ILicenceNumberService> GetLicenceNumbersServiceAsync(
        short regionCode,
        IAbstractionLicenceCacheService cacheService)
    {
        return SharedLicenceNumbers.GetAsync(cacheService);
    }
    
    public async Task<HashSet<string>> FirstNamesCsvTask()
    {
        await _firstNamesLock.WaitAsync();
        
        try
        {
            return await CompanyNameHelper.GetFirstNamesCsvFromFileAsync();
        }
        finally
        {
            _firstNamesLock.Release();
        }
    }
    
    public void Dispose()
    {
        // Cleanup resources
    }
}