namespace WALE.ProcessFile.Core.Models;

public class MetadataCollection
{
    public Dictionary<string, object>? PagesMetadata { get; init; }
    
    public Dictionary<int, string>? AllDocumentLines { get; init; }
    
    public ImageMetadata? ImageMetadata { get; init; }
    
    public long? SizeBytes { get; set; }

    /// Null where whatever supplied this doesn't include them, so they have to be asked for separately.
    public List<ImageDetails>? Images { get; init; }
}