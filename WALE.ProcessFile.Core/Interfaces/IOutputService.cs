using WALE.ProcessFile.Core.Enums;
using WALE.ProcessFile.Core.Models;

namespace WALE.ProcessFile.Core.Interfaces;

public interface IOutputService
{
    public string? OutputFolder { get; set; }

    public Task SetupAsync();

    public List<(string ProviderName, string? ImageReference)> GetPageScreenshotReferences(
        int pageNumber,
        string pdfServiceName,
        Guid fileId);

    public Task<byte[]?> GetPageScreenshotThumbnailAsync(
        int pageNumber,
        string pdfServiceName,
        Guid fileId);

    public Task<List<byte[]?>> GetPageScreenshotDataAsync(
        int pageNumber,
        string pdfServiceName,
        Guid fileId);

    public Task<ProcessRun> StartProcessRunAsync(ProcessRun processRun);

    public Task<ProcessRun> MarkProcessRunCompleteIfCompleteAsync(ProcessRun processRun);

    public Task UpdateProcessRunNameAsync(int processRunId, string? name);

    public Task<ProcessRunFile> AddProcessRunFileAsync(ProcessRunFile processRunFile);

    public Task<ProcessRunFile> MarkProcessRunFileCompleteAsync(ProcessRunFile processRunFile);

    public Task<ProcessRunFile> ReportErrorProcessRunFileAsync(ProcessRunFile processRunFile);
    
    public Task SaveMatchesAsync(List<MatchToSave> matches);

    public Task SaveMatchAsync(int matchesResultId, string? labelName, string? labelGroupName, LabelGroupResult data);

    public Task<int> SaveStubMatchesResultAsync(string filename, Guid fileId, int processRunId, bool isUpdate = false);
    
    public Task<int> SaveErrorMatchesResultAsync(
        string filename,
        Guid fileId,
        int processRunId,
        string? error,
        bool isUpdate,
        ScrapeStatus status = ScrapeStatus.Error);
    
    public Task<int> SaveMatchResultAsync(MatchesResult matchesResult, Guid fileId, int processRunId, bool isUpdate);

    /// Also saves each match to its own row, without the matches having to be sent or serialised again.
    public Task<int> SaveMatchResultWithMatchesAsync(MatchesResult matchesResult, Guid fileId, int processRunId, bool isUpdate);

    public Task<int> SavePageScreenshotAsync(
        PdfDocument pdfDocument,
        int pageNumber,
        string noOcrServiceName,
        Guid fileId,
        int processRunId);

    public Task SavePageScreenshotInternalAsync(
        int pageNumber,
        string noOcrServiceName,
        Guid fileId,
        byte[] data,
        int processRunId);

    public Task SaveAllPagesTextAsync(
        List<DocumentLine> documentLines,
        Guid fileId,
        string noOcrServiceName,
        int processRunId);

    Task<List<ProcessRun>> GetProcessRunsAsync();

    Task<List<ProcessRun>> GetAllProcessRunsAsync();

    Task<MatchesResult?> GetMatchesResultAsync(int matchesResultId);

    Task<MatchesResult?> GetMatchesResultAsync(Guid fileId);

    Task<MatchesResult?> GetMatchesResultAsync(Guid fileId, int processRunId);

    Task SaveThumbnailAsync(Guid fileId);
    
    Task SavePageScreenshotThumbnailAsync(
        int pageNumber,
        string serviceName,
        Guid fileId,
        byte[] thumbnail,
        int processRunId);
    
    Task UpdateProcessRunByLicenceNumbersAsync(
        int processRunId,
        string[] licenceNumbers);

    /// Reprojects whatever list view the run's document type feeds. Which projection that is
    /// follows from the run's own DocumentType, so a caller does not need to know.
    Task UpdateProcessRunListProjectionAsync(
        int processRunId);
    
    Task<List<MatchResultSimple>> GetSimpleMatchResults(int processRunId);

    Task<List<MatchResultError>> GetProcessRunNonOkFilesAsync(
        int processRunId,
        string? status,
        string? exception,
        int skip,
        int take);

    Task<int> GetProcessRunNonOkFilesCountAsync(int processRunId, string? status, string? exception);

    Task<List<ProcessRunFailureGroup>> GetProcessRunFailureGroupsAsync(int processRunId);

    Task<List<string>> GetProcessRunFilesWithNoResultAsync(int processRunId);

    Task<ProcessRunFileCounts> GetProcessRunFileCountsAsync(int processRunId);
}