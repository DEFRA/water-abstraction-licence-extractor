using WRADI.DocumentType.AbstractionLicence.Formats;
using WRADI.Core.AbstractionLicence.Models;

namespace WRADI.DocumentType.AbstractionLicence.Models;

public class LicenceIndexEntry
{
    public required NaldLicence NaldLicence { get; init; }
        
    /// Worked out on first use - every NALD licence is indexed, but few are ever compared
    public List<string> Segments => field ??= AbstractionLicenceNumber.ExtractSegments(NaldLicence.LicenceNumber);
}