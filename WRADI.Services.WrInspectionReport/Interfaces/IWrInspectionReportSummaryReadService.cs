using WRADI.DocumentType.WrInspectionReport.Models;

namespace WRADI.DocumentType.WrInspectionReport.Interfaces;

public interface IWrInspectionReportSummaryReadService
{
    /// Without a processRunId, the latest projection per file across all runs, which the list
    /// view shows and where two rows can be the output of different extraction code; with one,
    /// that run alone. A null date bound is unbounded; rows with no date are returned only when
    /// both are null.
    Task<List<WrInspectionReportSummary>> GetPerFileAsync(
        DateOnly? from,
        DateOnly? to,
        string? template,
        int skip,
        int take,
        int? processRunId = null);

    /// Everything one run projected, which is what a run-scoped list shows.
    Task<List<WrInspectionReportSummary>> GetForProcessRunAsync(int processRunId);

    Task<int> CountForProcessRunAsync(int processRunId);

    Task<string?> GetFormAsync(Guid fileId, int processRunId);
}
