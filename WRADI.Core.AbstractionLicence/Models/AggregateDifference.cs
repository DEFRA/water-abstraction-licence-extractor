using System.Text.Json.Serialization;
using WRADI.Core.AbstractionLicence.Enums;

namespace WRADI.Core.AbstractionLicence.Models;

public class AggregateDifference
{
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public AggregateDifferenceName Name { get; set; }

    public AggregateDifferenceDetailLine[] Details { get; set; } = [];

    private bool IsDateRelated => Name is AggregateDifferenceName.IsNewer
        or AggregateDifferenceName.IsNewerButOtherwiseIdentical
        or AggregateDifferenceName.IsOlder
        or AggregateDifferenceName.IsOlderButOtherwiseIdentical
        or AggregateDifferenceName.EffectiveDatesAreDifferent;

    /// <summary>
    /// Date related differences are the most important, so go first. Otherwise the order is unchanged.
    /// </summary>
    public static AggregateDifference[] InOrderOfImportance(IEnumerable<AggregateDifference> differences) =>
        differences
            .OrderBy(difference => difference.IsDateRelated ? 0 : 1)
            .ToArray();
    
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