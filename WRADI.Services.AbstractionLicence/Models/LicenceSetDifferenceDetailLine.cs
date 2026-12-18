using WRADI.Core.AbstractionLicence.Models;

namespace WRADI.DocumentType.AbstractionLicence.Models;

public class LicenceSetDifferenceDetailLine
{
    public string? Message { get; set; }

    public string[] Arguments { get; set; } = [];
    
    public static LicenceSetDifferenceDetailLine Create(string message, params LicenceSet[] licenceSets)
    {
        return new LicenceSetDifferenceDetailLine
        {
            Message = message,
            Arguments = licenceSets.Select(ls => ls.LicenceSetId).ToArray()
        };
    }
}