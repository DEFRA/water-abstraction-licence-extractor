using System.Text.Json.Serialization;
using WRADI.Core.AbstractionLicence.Enums;
using WRADI.Core.AbstractionLicence.Models;

namespace WRADI.DocumentType.AbstractionLicence.Models;

public class LicenceSetDifference
{
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public LicenceSetDifferenceReasonName Name { get; set; }

    public LicenceSetDifferenceDetailLine[] Detail { get; set; } = [];
    
    public static LicenceSetDifference Create(
        LicenceSetDifferenceReasonName name,
        string message,
        params LicenceSet[] licenceSets)
    {
        return Create(name, message, licenceSets.Select(ls => ls.LicenceSetId).ToArray());
    }
    
    public static LicenceSetDifference Create(
        LicenceSetDifferenceReasonName name,
        string message,
        params string[] licenceSetIds)
    {
        return new LicenceSetDifference
        {
            Name = name,
            Detail = [LicenceSetDifferenceDetailLine.Create(message, licenceSetIds)],
        };
    }
}