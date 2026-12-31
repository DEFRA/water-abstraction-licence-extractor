namespace WALE.ProcessFile.Core.Models;

public class ProcessRun
{
    public int ProcessRunId { get; set; }
    
    public string? Description { get; set; }

    public string? Name { get; set; }
    
    public DateTime? StartDateTimeUtc { get; set; }
    
    public DateTime? EndDateTimeUtc { get; set; }
    
    public int NumberOfFiles { get; set; }
    
    public int SuccessCount { get; set; }

    public string? Status { get; set; }

    public int FilesProcessed { get; set; }

    /// FilesProcessed with a document shared by several licences counted once
    public int DistinctFilesProcessed { get; set; }

    public int FilesErrored { get; set; }

    public int FilesTransientErrored { get; set; }

    public int FilesNonOk { get; set; }

    public int FilesSkipped { get; set; }

    public int FilesUnfinished { get; set; }

    public int LicenceCount { get; set; }

    public int LiveLicenceCount { get; set; }

    /// Read by following a link from another licence, so not one of the files the run was given
    public int LinkedLicenceCount { get; set; }
    
    public string DocumentType { get; set; } = "AbstractionLicence";
}