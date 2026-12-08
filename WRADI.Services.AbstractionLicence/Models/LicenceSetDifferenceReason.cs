using System.Text.Json.Serialization;
using WRADI.Core.AbstractionLicence.Enums;

namespace WRADI.DocumentType.AbstractionLicence.Models;

public class LicenceSetDifferenceReason
{
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public LicenceSetDifferenceReasonName Name { get; set; }

    public string[] Detail { get; set; } = [];
}