using WALE.ProcessFile.Core.Enums;

namespace WRADI.Core.AbstractionLicence.Models.ProcessRunLicenceDisplay.DTOs;

public sealed class UpsertLicenceListItem
{
    public int ProcessRunId { get; init; }

    public Guid FileId { get; init; }
    
    public int LicenceId { get; init; }
    
    public int MatchesResultId { get; set; }

    public string Filename { get; init; } = string.Empty;

    public string? LicenceNumber { get; init; }

    public string? LicenceHolder { get; init; }

    public string[] Purposes { get; init; } = [];

    public string[] Points { get; init; } = [];

    public int LimitsCount { get; init; }

    public int AggregatesCount { get; init; }

    public string[] AggregateIds { get; init; } = [];
    
    public string[] Aggregates { get; init; } = [];

    public bool HasInLicenceAggregate { get; init; }

    public bool HasLicenceToLicenceAggregate { get; init; }

    public bool NaldAggregate { get; init; }

    public bool Ocr { get; init; }

    public DateOnly? IssueDate { get; init; }

    public DateOnly? NaldOrigSignatureDate { get; init; }

    public DateOnly? NaldSignatureDate { get; init; }

    public bool IsIssueDateFlagged { get; init; }

    public string? Issuer { get; init; }

    public int? RegionId { get; init; }

    public bool MeansFound { get; init; }

    public string? Status { get; init; }

    public ScrapeStatus ScrapeStatus { get; init; }

    public bool IsLicenceNumberFlagged { get; init; }

    public string? LicenceNumberFlagReason { get; init; }

    public UpsertLinkedLicenceItem[] LinkedLicences { get; init; } = [];

    public UpsertLicenceSetItem[] LicenceSets { get; init; } = [];

    public LicenceSectionVerificationSummary[] LicenceSectionVerifications { get; init; } = [];

    public string? SourceData { get; init; }
}