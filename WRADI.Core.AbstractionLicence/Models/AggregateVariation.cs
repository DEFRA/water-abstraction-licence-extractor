namespace WRADI.Core.AbstractionLicence.Models;

public class AggregateVariation : Aggregate
{
    public AggregateDifferenceReason? VariationReason { get; set; }

    public static AggregateVariation FromAggregate(
        Aggregate aggregate,
        AggregateDifferenceReason differenceReason)
    {
        var returnItem = new AggregateVariation();
        CloneProperties(aggregate, returnItem);
        returnItem.VariationReason = differenceReason;
        
        return returnItem;
    }
}