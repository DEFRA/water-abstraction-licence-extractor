using WRADI.Core.AbstractionLicence.Helpers;
using WRADI.Core.AbstractionLicence.Interfaces;
using WRADI.Core.AbstractionLicence.Models;

namespace WRADI.Core.AbstractionLicence.Strategies;

public class DefinitionOfYearVerificationOutputStrategy : IVerificationOutputStrategy
{
    public string SectionName => "Definition of Year";

    public void HandleVerifications(OutputListDataItem listRow, LicenceVerificationLookups verificationLookups,
        Guid fileId, string licenceNumber)
    {
        if (!verificationLookups.BySourceLicence.TryGetValue((fileId, licenceNumber), out var verifications))
        {
            return; // no incoming concept for Definition of Year — ByItemId is never consulted
        }

        var (merged, summaries) = DefinitionOfYearVerificationMergeHelper.Merge(
            listRow.definitionOfYear,
            verifications,
            listRow.processRunId);

        listRow.definitionOfYear = merged;

        if (summaries.Count == 0)
        {
            return;
        }

        var sectionSummaries = listRow.licenceSectionVerifications?.ToList() ?? [];
        sectionSummaries.Add(new LicenceSectionVerificationSummary
        {
            LicenceSectionName = SectionName,
            LicenceSectionItems = summaries.ToArray()
        });
        listRow.licenceSectionVerifications = sectionSummaries.ToArray();
    }
}
