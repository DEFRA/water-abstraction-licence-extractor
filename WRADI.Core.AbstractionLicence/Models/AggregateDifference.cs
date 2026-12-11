using System.Text.Json.Serialization;
using WRADI.Core.AbstractionLicence.Enums;

namespace WRADI.Core.AbstractionLicence.Models;

public class AggregateDifference
{
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public AggregateDifferenceName Name { get; set; }

    public string[] Detail { get; set; } = [];
}