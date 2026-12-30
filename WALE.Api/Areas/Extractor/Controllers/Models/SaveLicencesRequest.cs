namespace WALE.Api.Areas.Extractor.Controllers.Models;

public class SaveLicencesRequest
{
    public List<string> licences { get; set; } = [];

    public int processRunId { get; set; }
}
