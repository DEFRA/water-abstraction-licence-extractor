using System.Text.Json.Serialization;
using WRADI.Core.AbstractionLicence.Enums;

namespace WRADI.Core.AbstractionLicence.Models;

public class AggregateDifferenceReason
{
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public AggregateDifferenceReasonName Name { get; set; }

    public string[] Detail { get; set; } = [];
}