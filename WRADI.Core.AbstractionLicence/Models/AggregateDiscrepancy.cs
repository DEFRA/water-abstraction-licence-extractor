namespace WRADI.Core.AbstractionLicence.Models;

public class AggregateDiscrepancy
{
    public bool HasDiscrepancy { get; set; }

    public AggregateDifferenceReason[] DiscrepancyReasons { get; set; } = [];
}