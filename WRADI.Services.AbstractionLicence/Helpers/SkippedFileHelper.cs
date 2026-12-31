using WALE.ProcessFile.Core.Enums;
using WALE.ProcessFile.Core.Exceptions;
using WALE.ProcessFile.Core.Models;
using WALE.ProcessFile.Core.Models.Dms;
using WRADI.Core.AbstractionLicence.Helpers;
using WRADI.Core.AbstractionLicence.Models;
using WRADI.DocumentType.AbstractionLicence.Interfaces;

namespace WRADI.DocumentType.AbstractionLicence.Helpers;

/// Files with too many pages or images are not read, but their licence is still recorded.
public static class SkippedFileHelper
{
    public static string GetReason(Exception exception) => exception switch
    {
        TooManyPagesException ex => $"Skipped: {ex.NumberOfPages} pages",
        TooManyImagesException ex => $"Skipped: {ex.NumberOfImages} images on one page of {ex.NumberOfPages}",
        _ => throw new ArgumentException("Not an exception that skips a file", nameof(exception))
    };

    /// A file skipped while following a link from another licence is already recorded as skipped
    /// by the time its own turn comes, so comes back as a saved result with nothing in it.
    public static bool WasSkipped(MatchesResult? matchesResult) =>
        matchesResult is { Status: ScrapeStatus.NotScraped, Matches: null };

    /// Everything here is from NALD and DMS, as nothing was read from the document.
    public static async Task<Licence> ToLicenceAsync(
        string? filename,
        DmsFileData dmsFileData,
        string? naldLicenceNumber,
        int regionCode,
        int matchesResultId,
        int processRunId,
        INaldDataLookupService naldDataLookupService)
    {
        var naldData = await naldDataLookupService.GetNaldAbstractionDataLineAsync(
            naldLicenceNumber,
            regionCode);

        var (naldStatus, licenceType) = NaldHelper.GetLicenceStatusAndType(naldData);

        return new Licence
        {
            Status = ScrapeStatus.NotScraped,
            ProcessRunId = processRunId,
            MatchesResultId = matchesResultId,
            Filename = filename,
            LicenceNumber = new ValueWithConfidence<string> { Value = naldLicenceNumber },
            DmsFileId = dmsFileData.FileId,
            DmsPath = dmsFileData.DmsPath,
            DmsPermitNumber = dmsFileData.PermitNumber,
            RegionId = naldData?.FgacRegionCode ?? regionCode,
            NaldStatus = naldStatus,
            NaldHasAggregateCondition = naldData?.HasAggCondition ?? false,
            LicenceType = licenceType,
            LicenceVersion = new LicenceVersion
            {
                NaldIssueNumber = naldData?.IssueNo,
                NaldIncrementNumber = naldData?.IncrNo,
                NaldUpdateReason = naldData?.AabvType,
                NaldStatus = naldData?.Status,
                NaldRevocationDate = naldData?.RevocationDate,
                NaldOrigEffectiveDate = naldData?.OrigEffDate,
                NaldOrigSignatureDate = naldData?.OrigSigDate,
                NaldSignatureDate = naldData?.LicSigDate,
                NaldEffectiveStartDate = naldData?.EffStDate,
                NaldEffectiveEndDate = naldData?.EffEndDate,
                NaldExpiryDate = naldData?.ExpiryDate
            }
        };
    }
}
