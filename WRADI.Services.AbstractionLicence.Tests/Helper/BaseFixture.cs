using System.Collections.Concurrent;
using WRADI.Core.AbstractionLicence.Interfaces;
using WRADI.Core.AbstractionLicence.Models;
using WRADI.DocumentType.AbstractionLicence.Formats;

namespace WRADI.Services.AbstractionLicence.Tests.Helper;

public class BaseFixture
{
    private readonly ConcurrentDictionary<short, List<NaldLicence>> _licencesAlternateFormatValues = [];
    private static readonly SemaphoreSlim SetupLicenceNumbersLock = new(1, 1);
    private static ILicenceNumberService? _licenceNumberService;
    
    public async Task<ILicenceNumberService> GetLicenceNumbersServiceAsync(
        short regionCode,
        IAbstractionLicenceCacheService cacheService)
    {
        if (_licenceNumberService != null)
        {
            return _licenceNumberService;
        }

        await SetupLicenceNumbersLock.WaitAsync();
        
        try
        {
            if (_licenceNumberService != null)
            {
                return _licenceNumberService;
            }
            
            var licenceNumberSuccessorsTask = cacheService.GetNaldLicenceNumberHistoryAsync();
            
            if (!_licencesAlternateFormatValues.TryGetValue(regionCode, out var licences))
            {
                // Only the licences are used here, so don't load every other NALD table with them
                licences = await cacheService.GetNaldImpoundmentAndAbstractionLicencesAsync();

                _licencesAlternateFormatValues.TryAdd(regionCode, licences);
            }

            _licenceNumberService = new AbstractionLicenceNumber(licences, await licenceNumberSuccessorsTask);
            return _licenceNumberService;
            
        }
        finally
        {
            SetupLicenceNumbersLock.Release();
        }
    }
}