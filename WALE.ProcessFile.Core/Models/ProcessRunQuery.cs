namespace WALE.ProcessFile.Core.Models;

public class ProcessRunQuery
{
    public string? SearchTerm { get; init; } = string.Empty;

    public string SearchTermClean =>
        (SearchTerm?.Equals("N/A", StringComparison.OrdinalIgnoreCase) == true
            ? string.Empty : SearchTerm)
            ?? string.Empty;

    public int Skip { get; set; } = 0;

    public int Take { get; set; } = int.MaxValue;

    public string? Issuer { get; init; }

    public int? RegionId { get; init; }

    public bool? LimitsEmpty { get; init; }

    public string? AggregatesFilter { get; init; }

    public string? AggregatePrimaryTypeFilter { get; init; }

    public bool? OcrScan { get; init; }
    
    public bool? PurposesEmpty { get; init; }
    
    public bool? PointsEmpty { get; init; }

    public int? IssueYear { get; init; }

    public bool? MeansFound { get; init; }

    public bool? IsLicenceNumberFlagged { get; init; }

    public bool? IsIssueDateFlagged { get; init; }

    public string? ShortLicenceSetId { get; init; }

    public string? LinkedLicencesType { get; init; }
    
    public string? VerificationType { get; init; }
    public string? SortField { get; init; }
    public bool SortAscending { get; init; }
    
    public string[]? LicenceNumbers { get; init; }

    public string[]? VerificationSections { get; init; }

    /// For every status. Leaving ScrapeStatus empty leaves out NotFound.
    public const string AllScrapeStatuses = "All";

    /// Ok, NotScraped, NotFound or All. The first two when empty. Only the run-scoped licence list applies it.
    public string? ScrapeStatus { get; init; }

    /// Memberwise so a subclass survives the copy with its own fields - LicenceEstateQuery is one.
    public ProcessRunQuery Clone() => (ProcessRunQuery)MemberwiseClone();
}
