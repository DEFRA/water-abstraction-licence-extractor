using WRADI.Core.AbstractionLicence.Helpers;
using WRADI.Core.AbstractionLicence.Interfaces;
using WRADI.Core.AbstractionLicence.Models;

namespace WRADI.Core.AbstractionLicence.Strategies;

public class DefinitionOfYearVerificationLicenceMergeStrategy : IVerificationLicenceMergeStrategy
{
    public string SectionName => "Definition of Year";

    public Licence ApplyVerifications(Licence licence, LicenceVerificationLookups sectionVerificationLookups,
        Guid fileId)
    {
        var licenceNumber = licence.LicenceNumber?.Value ?? string.Empty;
        if (!sectionVerificationLookups.BySourceLicence.TryGetValue((fileId, licenceNumber), out var verifications))
        {
            return licence;
        }

        var (merged, _) = DefinitionOfYearVerificationMergeHelper.Merge(
            licence.DefinitionOfYear,
            verifications,
            licence.ProcessRunId);

        licence.DefinitionOfYear = merged;

        return licence;
    }
}
