using System.Text.Json.Serialization;
using WRADI.Core.AbstractionLicence.Enums;

namespace WRADI.Core.AbstractionLicence.Models;

public class AggregateDifference
{
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public AggregateDifferenceName Name { get; set; }

    public AggregateDifferenceDetailLine[] Details { get; set; } = [];
    
    public static AggregateDifference Create(
        AggregateDifferenceName name,
        string message,
        params Aggregate[] aggregates)
    {
        return new AggregateDifference
        {
            Name = name,
            Details = [AggregateDifferenceDetailLine.Create(message, aggregates)],
        };
    }
}