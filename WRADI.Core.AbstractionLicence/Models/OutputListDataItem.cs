using System.Text.Json.Serialization;
using WALE.ProcessFile.Core.Enums;
using WALE.ProcessFile.Core.Helpers;

namespace WRADI.Core.AbstractionLicence.Models;

public class OutputListDataItem
{
    public int? processRunId { get; set; }
    
    public Guid fileId { get; set; }
    
    public int licenceId { get; set; }
    
    public int matchesResultId { get; set; }

    public string? filename { get; set; }
    
    public string? licenceNumber { get; set; }
    
    public string? licenceHolder { get; set; }
    
    public string?[]? purposes { get; set; }
    
    public string?[]? points { get; set; }
    
    public int limitsCount { get; set; }

    public string[]? aggregateIds { get; set; }

    public int aggregatesCount => aggregateIds?.Length ?? 0;

    public Aggregate[]? aggregates { get; set; }

    public bool? naldHasAggregateCondition { get; set; }

    public DefinitionOfYear? definitionOfYear { get; set; }
    
    public bool ocr { get; set; }
    
    public string? issueDate { get; set; }
    
    public string? naldOrigSignatureDate { get; set; }
    
    public string? naldSignatureDate { get; set; }
    
    public bool isIssueDateFlagged { get; set; }
    
    public string? issuer { get; set; }
    
    public int? regionId { get; set; }

    public string? regionName => RegionHelper.GetRegionNameOrNull(regionId);
    
    public bool meansFound { get; set; }
    
    public string? status{ get; set; }

    [JsonConverter(typeof(JsonStringEnumConverter))]
    public ScrapeStatus scrapeStatus { get; set; }
    
    public bool isLicenceNumberFlagged { get; set; }
    
    public string? licenceNumberFlagReason { get; set; }
    
    public string? thumbnailUrl { get; set; }

    public int? queue { get; set; }

    public int? documentCount { get; set; }

    public int? runCount { get; set; }
    
    public LinkedLicence[]? linkedLicences { get; set; }
    
    public OutputListDataItemLicenceSet?[]? licenceSets { get; set; }
    
    public LicenceSectionVerificationSummary[]? licenceSectionVerifications { get; set; }
}