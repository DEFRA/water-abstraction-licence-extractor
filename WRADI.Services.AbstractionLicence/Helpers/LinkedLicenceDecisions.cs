using WALE.ProcessFile.Core.Constants;
using WALE.ProcessFile.Core.Enums;
using WALE.ProcessFile.Core.Helpers;
using WALE.ProcessFile.Core.Models;
using WALE.ProcessFile.Core.Models.Dms;
using WRADI.Core.AbstractionLicence.Models;

namespace WRADI.DocumentType.AbstractionLicence.Helpers;

public static class LinkedLicenceDecisions
{
    /// An empty list drops the link.
    public static List<string> StrippedFormsToTry(string? linkedLicenceNumber, int regionId) =>
        FormattingHelper.StripForComparisonMultipleOptions(linkedLicenceNumber, regionId);

    public static bool IsAlreadyHeld(
        IReadOnlyCollection<string> strippedForms,
        IEnumerable<Licence> licencesFoundSoFar) =>
        licencesFoundSoFar.Any(licence => strippedForms.Contains(
            FormattingHelper.StripForComparison(
                licence.LicenceNumber?.Value,
                licence.RegionId ?? GeneralConstants.UnsetRegionCode)));

    /// The order is the decision: no DMS row at all is NotFound even when the filename and id
    /// are empty too.
    public static ScrapeStatus? MissingDocumentStatus(DmsFileData? dmsFileData)
    {
        if (dmsFileData == null)
        {
            return ScrapeStatus.NotFound;
        }

        if (string.IsNullOrEmpty(dmsFileData.DestinationFileName))
        {
            return ScrapeStatus.PathMissing;
        }

        return dmsFileData.FileId == Guid.Empty ? ScrapeStatus.FileIdMissing : null;
    }

    /// A linked licence is looked up in its own region, not the one that referenced it.
    public static int RegionForLookup(NaldAbstractionData? naldDataLine, int primaryRegionId) =>
        naldDataLine?.FgacRegionCode ?? primaryRegionId;
}
