using System.Text.Json.Serialization;
using WALE.ProcessFile.Core.Enums;

namespace WALE.ProcessFile.Core.Models;

public class MatchResultSimple
{
    public string? Filename { get; set; }

    public int MatchesResultId { get; set; }

    public Guid FileId { get; set; }

    [JsonConverter(typeof(JsonStringEnumConverter))]
    public ScrapeStatus Status { get; set; }
}