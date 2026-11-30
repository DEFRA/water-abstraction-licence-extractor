namespace WALE.ProcessFile.Core.Models;

// Carries a deliberate skip across the API boundary so the caller can rethrow the original
// TooManyPages/TooManyImages exception rather than see an unhandled 500.
public class FilletSkippedResponse
{
    public const string TooManyPages = nameof(TooManyPages);

    public const string TooManyImages = nameof(TooManyImages);

    public string? Reason { get; set; }

    public int NumberOfPages { get; set; }

    public int NumberOfImages { get; set; }
}
