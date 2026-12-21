using WALE.ProcessFile.Core.Interfaces;
using WALE.ProcessFile.Core.Models;

namespace WALE.ProcessFile.Core.Configuration;

public class LookupConfiguration(
    List<(string LabelGroupName, List<LabelToMatch> Labels)> labels,
    HashSet<string> validLowercaseFirstNames,
    IFileService fileService,
    ICacheService cacheService,
    IOutputService outputService,
    ILicenceNumberServiceCore licenceNumberService,
    ITableExtractorService structuredTableExtractorService,
    ITableExtractorService unstructuredTableExtractorService,
    IDmsLookupService dmsLookupService,
    int regionId,
    DateTime requestedAt,
    int currentLockRetryCount = 0,
    int maxPagesToProcessWhenOcrNeeded = 20,
    int skipFileIfMoreThenPages = LookupConfiguration.DefaultSkipFileIfMoreThenPages,
    int skipFileIfMoreThenImages = LookupConfiguration.DefaultSkipFileIfMoreThenImages,
    int lineHeight = 9,
    int minimumRowsForDigital = 100,
    object? naldLinkedLicenceHelper = null,
    bool useLockExclusivity = true,
    bool lockInProcess = false,
    bool savePurposeMapping = false,
    int horizontalGapBetweenColumns = 19,
    bool inferMissingColumns = false)
{
    // Settable (not just init) so a caller can run a cheap classification pass with one label
    // set, then re-run extraction with a different one chosen from the result - see
    // WRADI.Services.WrInspectionReport's extraction orchestrator for the first consumer of
    // this. Every existing caller that never reassigns it keeps its original behaviour exactly.
    public List<(string LabelGroupName, List<LabelToMatch> Labels)> Labels { get; set; } = labels;
    
    public readonly HashSet<string> ValidLowercaseFirstNames = validLowercaseFirstNames;
    
    public IFileService FileService { get; set; } = fileService;
    
    public ICacheService CacheService { get; set; } = cacheService;
    
    public IOutputService OutputService { get; set; } = outputService;

    public ILicenceNumberServiceCore LicenceNumberService { get; set; } = licenceNumberService;

    public ITableExtractorService StructuredTableExtractorService { get; set; } =
        structuredTableExtractorService;
    
    public ITableExtractorService UnstructuredTableExtractorService { get; set; } =
        unstructuredTableExtractorService;

    public IDmsLookupService DmsLookupService { get; set; } = dmsLookupService;

    public int RegionId { get; set; } = regionId;

    public readonly int MaxPagesToProcessWhenOcrNeeded = maxPagesToProcessWhenOcrNeeded;
    
    public const int DefaultSkipFileIfMoreThenPages = 30;

    public const int DefaultSkipFileIfMoreThenImages = 50;

    public readonly int SkipFileWhenMoreThenPages = skipFileIfMoreThenPages;

    public readonly int SkipFileWhenMoreThenImages = skipFileIfMoreThenImages;
    
    public object? NaldLinkedLicenceHelper { get; set; } = naldLinkedLicenceHelper;

    public DateTime RequestedAt { get; set; } = requestedAt;

    public int CurrentLockRetryCount { get; set; } = currentLockRetryCount;
    
    public bool UseLockExclusivity { get; set; } = useLockExclusivity;
    
    public bool LockInProcess { get; set; } = lockInProcess;
    
    public int LineHeight { get; set; } = lineHeight;

    public int MinimumRowsForDigital { get; set; } = minimumRowsForDigital;
    
    public bool SavePurposeMapping { get; set; } = savePurposeMapping;

    public int HorizontalGapBetweenColumns { get; set; } = horizontalGapBetweenColumns;

    public bool InferMissingColumns { get; set; } = inferMissingColumns;

    public LookupConfiguration Clone()
    {
        return new LookupConfiguration(
            Labels,
            ValidLowercaseFirstNames,
            FileService,
            CacheService,
            OutputService,
            LicenceNumberService,
            StructuredTableExtractorService,
            UnstructuredTableExtractorService,
            DmsLookupService,
            RegionId,
            RequestedAt,
            CurrentLockRetryCount,
            MaxPagesToProcessWhenOcrNeeded,
            SkipFileWhenMoreThenPages,
            SkipFileWhenMoreThenImages,
            LineHeight,
            MinimumRowsForDigital,
            NaldLinkedLicenceHelper,
            UseLockExclusivity,
            LockInProcess,
            SavePurposeMapping,
            HorizontalGapBetweenColumns,
            InferMissingColumns);
    }
}