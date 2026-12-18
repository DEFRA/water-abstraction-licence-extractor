using System.Globalization;
using CsvHelper.Configuration;
using WRADI.Core.AbstractionLicence.Models;

namespace WALE.Api.Areas.BFF.Models;

public sealed class LicenceSectionVerificationCsvMap : ClassMap<LicenceSectionVerification>
{
    public LicenceSectionVerificationCsvMap()
    {
        AutoMap(new CultureInfo("en-GB"));

        Map(m => m.ImportedDateTimeUtc).Optional();
        Map(m => m.ImportedFromProcessRunId).Optional();

        // Import notes describe a single import, so they are never exported or read back in.
        Map(m => m.ImportNotes).Ignore();
    }
}
