using System.Text;
using System.Text.Json.Serialization;
using WRADI.Core.AbstractionLicence.Enums;

namespace WRADI.Core.AbstractionLicence.Models;

public class Aggregate : AbstractionLimitGroup
{
    public string Id
    {
        get
        {
            var primaryType = PrimaryType switch
            {
                PrimaryType.LicenceToLicence => "LL",
                PrimaryType.InLicence => "IL",
                PrimaryType.NotSet => "NS",
                _ => throw new ArgumentOutOfRangeException()
            };
            
            var subType = SubType switch
            {
                Enums.SubType.PointToPoint => "PO",
                Enums.SubType.PurposeToPurpose => "PU",
                Enums.SubType.NotSet => "NS",
                _ => string.Empty
            };

            var licenceNumber = SourceLicenceNumber?
                .Replace("/", string.Empty)
                .Replace(" ", string.Empty);

            var linkedLicencesSb = new StringBuilder();

            if (LinkedLicences != null)
            {
                foreach (var linkedLicence in LinkedLicences.OrderBy(ll => ll))
                {
                    var linkedLicenceNumber = linkedLicence
                        .Replace("/", string.Empty)
                        .Replace(" ", string.Empty);

                    linkedLicencesSb.Append($"-{linkedLicenceNumber}");
                }
            }

            var outputSb = new StringBuilder();
            outputSb.Append($"{licenceNumber}-{SourceLicenceVersionId}-{primaryType}{subType}");
            outputSb.Append(linkedLicencesSb);
            
            if (!string.IsNullOrWhiteSpace(DocumentIdentifier))
            {
                outputSb.Append($"-{DocumentIdentifier.Replace(".", "_")}");
            }
            
            outputSb.Append($"-C{(long)GetCombinedLimitValue()}");
            return outputSb.ToString();
        }
    }

    // Only is set when inside a Licence rather than inside a LicenceSet
    public string? LicenceSetId { get; set; }

    public double GetCombinedLimitValue()
    {
        var combinedValue = 0.0;
        
        foreach (var limit in Limits)
        {
            if (limit.Value == null)
            {
                continue;
            }

            combinedValue += limit.Value!.Value;
        }

        return combinedValue;
    }
    
    public string? SourceLicenceNumber { get; set; }
    
    public string? SourceLicenceVersionId { get; set; }
    
    public DateTime? IssueDate { get; set; }
    
    public DateTime? EffectiveDate { get; set; }
    
    public bool? IsExplicitlyAggregate { get; set; }
    
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public PrimaryType PrimaryType { get; set; }
    
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public SubType? SubType { get; set; }
    
    public string? NaldType { get; set; }
    
    public string[]? LinkedLicences { get; set; } = [];

    public bool? IsAsIssued { get; set; }
    
    public AggregateView? IssuedDocumentView { get; set; }
    
    public AggregateView[]? OtherLicenceViews { get; set; }
    
    public AggregateView[]? HistoricalViews { get; set; }

    public AggregateDiscrepancies? Discrepancies { get; set; }
    
    // Placeholder for user-entered aggregate description - not populated in scrape output.
    public string? Description { get; set; }

    // Used for checking unique instances when debugging
    [JsonIgnore]
    public Guid InstanceId { get; set; } = Guid.NewGuid();
    
    public Aggregate Clone()
    {
        var returnItem = new Aggregate();
        CloneProperties(this, returnItem);
        
        return returnItem;
    }

    protected static void CloneProperties(
        Aggregate sourceAggregate,
        Aggregate destinationAggregate)
    {
        destinationAggregate.LicenceSetId = sourceAggregate.LicenceSetId;
        destinationAggregate.SourceLicenceNumber = sourceAggregate.SourceLicenceNumber;
        destinationAggregate.SourceLicenceVersionId = sourceAggregate.SourceLicenceVersionId;
        destinationAggregate.IsExplicitlyAggregate = sourceAggregate.IsExplicitlyAggregate;
        destinationAggregate.IssueDate = sourceAggregate.IssueDate;
        destinationAggregate.EffectiveDate = sourceAggregate.EffectiveDate;
        destinationAggregate.PrimaryType = sourceAggregate.PrimaryType;
        destinationAggregate.SubType = sourceAggregate.SubType;
        destinationAggregate.NaldType = sourceAggregate.NaldType;
        destinationAggregate.LinkedLicences = sourceAggregate.LinkedLicences?.ToArray();
        destinationAggregate.IsAsIssued = sourceAggregate.IsAsIssued;
        destinationAggregate.IssuedDocumentView = sourceAggregate.IssuedDocumentView?.Clone();
        destinationAggregate.OtherLicenceViews = sourceAggregate.OtherLicenceViews?.Select(view => view.Clone()).ToArray();
        destinationAggregate.HistoricalViews = sourceAggregate.HistoricalViews?.Select(view => view.Clone()).ToArray();
        destinationAggregate.Description = sourceAggregate.Description;
        
        AbstractionLimitGroup.CloneProperties(
            sourceAggregate,
            destinationAggregate);
    }

    public new static Aggregate Template => new()
    {
        NaldType = null,
        PrimaryType = PrimaryType.NotSet,
        SubType = Enums.SubType.NotSet,
        TimeCutoff = new TimeCutoff
        {
            Date = null,
            CutoffType = CutoffType.Unknown
        },
        TimePeriod = new TimePeriod
        {
            StartDate = null,
            EndDate = null
        },
        SourceLicenceNumber = null,
        SourceLicenceVersionId = null,
        Limits = [AbstractionLimit.Template],
        DocumentIdentifier = null,
        LinkedLicences = []
    };
}