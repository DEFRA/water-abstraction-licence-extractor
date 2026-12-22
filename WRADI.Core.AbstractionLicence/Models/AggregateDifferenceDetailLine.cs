namespace WRADI.Core.AbstractionLicence.Models;

public class AggregateDifferenceDetailLine
{
    public string? Message { get; set; }

    public string[] Arguments { get; set; } = [];
    
    public static AggregateDifferenceDetailLine Create(string message, params Aggregate[] aggregates)
    {
        return new AggregateDifferenceDetailLine
        {
            Message = message,
            Arguments = aggregates.Select(agg => agg.Id).ToArray()
        };
    }
}