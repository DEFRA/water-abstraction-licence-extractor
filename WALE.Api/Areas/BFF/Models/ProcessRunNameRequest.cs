using System.ComponentModel.DataAnnotations;

namespace WALE.Api.Areas.BFF.Models;

public class ProcessRunNameRequest
{
    // Mirrored by maxLength on the input in ProcessRunListItem.tsx. The column is unbounded
    // text, so nothing below this enforces it.
    public const int MaximumNameLength = 50;

    [MaxLength(MaximumNameLength)]
    public string? Name { get; set; }
}
