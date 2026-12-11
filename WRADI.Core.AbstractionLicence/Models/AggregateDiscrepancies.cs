namespace WRADI.Core.AbstractionLicence.Models;

public class AggregateDiscrepancies
{
    public bool HasDiscrepancies { get; set; }

    public AggregateDifference[] DiscrepancyReasons { get; set; } = [];
}