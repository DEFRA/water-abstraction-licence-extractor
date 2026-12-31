namespace WALE.ProcessFile.Core.Models;

// Carries a deliberate skip across the API boundary so the caller can rethrow the original
// TooManyPages/TooManyImages exception rather than see an unhandled 500.
public class FilletSkippedResponse
{
    public const string TooManyPages = nameof(TooManyPages);

    public const string TooManyImages = nameof(TooManyImages);

    public const string Truncated = nameof(Truncated);
    
    public const string NotFound = nameof(NotFound);
    
    public const string Unknown = nameof(Unknown);

    public string? Reason { get; set; }

    public int NumberOfPages { get; set; }

    public int NumberOfImages { get; set; }

    public string? Detail { get; set; }
}
