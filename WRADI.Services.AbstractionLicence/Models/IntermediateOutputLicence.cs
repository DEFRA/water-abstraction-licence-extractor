using WALE.ProcessFile.Core.Enums;
using WRADI.Core.AbstractionLicence.Models;

namespace WRADI.DocumentType.AbstractionLicence.Models;

public class IntermediateOutputLicence
{
    public string? Filename;

    public int LicenceId;

    public int MatchesResultId;
    
    public string? LicenceHolder;
    
    public double? LicenceHolderOcrConfidence;
    
    public string? Ocr;
    
    public string?[]? Purposes;
    
    public string?[]? Points;
    
    public string? LicenceNumber;
    
    public double? LicenceNumberOcrConfidence;
    
    public int LimitsCount;
    
    public Aggregate[]? Aggregates;
    
    public bool? NaldHasAggregateCondition;

    public DefinitionOfYear? DefinitionOfYear;
    
    public string? IssueDate;
    
    public string? NaldOrigSignatureDate;
    
    public string? NaldSignatureDate;
    
    public bool IsIssueDateFlagged;
    
    public string? Issuer;
    
    public int? RegionId;
    
    public bool MeansFound;
    
    public string? Status;

    public ScrapeStatus ScrapeStatus;
    
    public LinkedLicence[]? LinkedLicences;
    
    public List<LicenceSet>? LicenceSets;
    
    public LicenceSetReference[] ? LicenceSetReferences;
    
    public Guid? DmsFileId;
}