namespace WRADI.Core.AbstractionLicence.Models.ProcessRunLicenceDisplay.DTOs;

public sealed class VerificationSectionRow
{
    public long LicenceListItemId { get; init; }

    public long VerificationSectionId { get; init; }

    public string LicenceSectionName { get; init; } =
        string.Empty;

    public long? VerificationItemId { get; init; }

    public string? LicenceSectionItemId { get; init; }

    public string? DisplayValue { get; init; }

    public bool IsFlagged { get; init; }

    public string? FlagReason { get; init; }

    public string[] VerificationTypes { get; init; } = [];
    
    public string[] VerificationTypesWithNotes { get; init; } = [];

    public string? CurrentVerificationType { get; set; }
}