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