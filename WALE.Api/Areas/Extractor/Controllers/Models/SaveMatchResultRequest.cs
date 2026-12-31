using System.Text.Json;

namespace WALE.Api.Areas.Extractor.Controllers.Models;

public class SaveMatchResultRequest
{
    public Guid fileId { get; set; }
    
    /// A MatchesResult, kept as it was sent so that it is stored without being deserialised
    public JsonElement matches { get; set; }
        
    public int processRunId { get; set; }
    
    public bool isUpdate { get; set; }
}