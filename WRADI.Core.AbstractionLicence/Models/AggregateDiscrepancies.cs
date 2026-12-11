namespace WRADI.Core.AbstractionLicence.Models;

public class AggregateDiscrepancies
{
    public bool HasDiscrepancies { get; set; }

    public AggregateDifference[] Reasons { get; set; } = [];
}