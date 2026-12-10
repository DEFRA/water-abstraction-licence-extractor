namespace WRADI.Core.AbstractionLicence.Models;

public class AggregateView : Aggregate
{
    public AggregateDifferenceReason[] DifferenceReasons { get; set; } = [];

    public int? PercentageSimilarity { get; set; }
    
    public static AggregateView FromAggregate(
        Aggregate aggregate,
        AggregateDifferenceReason[] differenceReasons,
        int? percentageSimilarity)
    {
        var returnItem = new AggregateView();
        CloneProperties(aggregate, returnItem);
        returnItem.DifferenceReasons = differenceReasons;
        returnItem.PercentageSimilarity = percentageSimilarity;

        // Don't set it to true if it is 100 as we don't know enough
        if (percentageSimilarity != 100)
        {
            returnItem.IsAsIssued = false;
        }
        
        return returnItem;
    }
    
    public new AggregateView Clone()
    {
        var returnItem = new AggregateView();
        CloneProperties(this, returnItem);
        returnItem.DifferenceReasons = DifferenceReasons;
        returnItem.PercentageSimilarity = PercentageSimilarity;
        
        return returnItem;
    }
}