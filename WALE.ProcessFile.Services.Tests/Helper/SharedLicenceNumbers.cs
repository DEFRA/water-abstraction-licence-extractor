using WRADI.Core.AbstractionLicence.Interfaces;
using WRADI.DocumentType.AbstractionLicence.Formats;

namespace WALE.ProcessFile.Services.Tests.Helper;

/// One licence number service for the whole test run. The licence list covers every region and is
/// only read, so loading it again per collection or per test just makes them all wait on Postgres.
public static class SharedLicenceNumbers
{
    private static readonly SemaphoreSlim LoadLock = new(1, 1);
    private static volatile ILicenceNumberService? _licenceNumberService;

    public static async Task<ILicenceNumberService> GetAsync(IAbstractionLicenceCacheService cacheService)
    {
        if (_licenceNumberService != null)
        {
            return _licenceNumberService;
        }

        await LoadLock.WaitAsync();

        try
        {
            // Only the licences are used here, so don't load every other NALD table with them
            return _licenceNumberService ??= new AbstractionLicenceNumber(
                await cacheService.GetNaldImpoundmentAndAbstractionLicencesAsync(),
                []);
        }
        finally
        {
            LoadLock.Release();
        }
    }
}
