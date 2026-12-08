using WALE.ProcessFile.Core.Constants;
using WALE.ProcessFile.Core.Enums;
using WALE.ProcessFile.Core.Helpers;
using WALE.ProcessFile.Core.Models;
using WALE.ProcessFile.Core.Models.Dms;
using WRADI.Core.AbstractionLicence.Enums;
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

    /// A licence number in page one's header is the document's own, not a link to another.
    public static bool IsInTheDocumentHeader(LabelGroupResult result) =>
        result is { LabelStartPageNumber: 1, LabelStartLineNumber: <= HeaderLines };

    private const int HeaderLines = 3;

    /// The positional branch is for Additional and ReasonsForConditions, which are sometimes
    /// the same text in a document.
    public static bool IsAlreadyRepresented(
        IEnumerable<ContainedInInformation> alreadyKept,
        ContainedInInformation candidate)
    {
        if (candidate.History != null)
        {
            return false;
        }

        return alreadyKept.Any(kept =>
            kept.History == null
            && kept.Direction == candidate.Direction
            && (kept.SectionName == candidate.SectionName
                || (candidate.Source != InformationSource.Nald
                    && kept.LineNumber == candidate.LineNumber
                    && kept.PageNumber == candidate.PageNumber)));
    }

    public static bool AlreadyLinksIn(Licence licence, string? incomingLicenceNumber) =>
        licence.LinkedLicences.Any(linked =>
            linked.LicenceNumber == incomingLicenceNumber
            && linked.ContainedIn?.Any(
                containedIn => containedIn.Direction == InformationDirection.Incoming) == true);

}
