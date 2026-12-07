namespace WRADI.Core.AbstractionLicence.Models;

public class AggregateVariation : Aggregate
{
    public AggregateDifferenceReason[] VariationReasons { get; set; } = [];

    public int? PercentageSimilarity { get; set; }
    
    // Id of the aggregate this is a variation of. Not set by the scraper - carried in verification JSON so
    // the verification merge can keep the variation inside its parent (e.g. after an Id-changing edit).
    public string? ParentAggregateId { get; set; }

    public static readonly string DifferentOrder = "Different source licence / different order";
    
    public static AggregateVariation FromAggregate(
        Aggregate aggregate,
        AggregateDifferenceReason[] differenceReasons,
        int? percentageSimilarity)
    {
        var returnItem = new AggregateVariation();
        CloneProperties(aggregate, returnItem);
        returnItem.VariationReasons = differenceReasons;
        returnItem.PercentageSimilarity = percentageSimilarity;
        returnItem.ParentAggregateId = (aggregate as AggregateVariation)?.ParentAggregateId;
        
        return returnItem;
    }
    
    public new AggregateVariation Clone()
    {
        var returnItem = new AggregateVariation();
        CloneProperties(this, returnItem);
        returnItem.VariationReasons = VariationReasons;
        returnItem.PercentageSimilarity = PercentageSimilarity;
        returnItem.ParentAggregateId = ParentAggregateId;
        
        return returnItem;
    }
}