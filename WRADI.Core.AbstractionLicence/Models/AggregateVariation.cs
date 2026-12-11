namespace WRADI.Core.AbstractionLicence.Models;

public class AggregateVariation : Aggregate
{
    public AggregateDifferenceReason[] VariationReasons { get; set; } = [];

    public int? PercentageSimilarity { get; set; }
    
    public static AggregateVariation FromAggregate(
        Aggregate aggregate,
        AggregateDifferenceReason[] differenceReasons,
        int? percentageSimilarity)
    {
        var returnItem = new AggregateVariation();
        CloneProperties(aggregate, returnItem);
        returnItem.VariationReasons = differenceReasons;
        returnItem.PercentageSimilarity = percentageSimilarity;

        // Don't set it to true if it is 100 as we don't know enough
        if (percentageSimilarity != 100)
        {
            returnItem.IsAsIssued = false;
        }
        
        return returnItem;
    }
    
    public new AggregateVariation Clone()
    {
        var returnItem = new AggregateVariation();
        CloneProperties(this, returnItem);
        returnItem.VariationReasons = VariationReasons;
        returnItem.PercentageSimilarity = PercentageSimilarity;
        
        return returnItem;
    }
}