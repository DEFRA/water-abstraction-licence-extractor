namespace WALE.Api.Areas.Extractor.Controllers.Models;

public class ReplaceLicenceSetsRequest
{
    public string? licenceSet { get; set; }

    public string[] replacedLicenceSetIds { get; set; } = [];

    public int processRunId { get; set; }
}
