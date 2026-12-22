using System.Text.RegularExpressions;

namespace WRADI.DocumentType.AbstractionLicence.Helpers;

public static class PointDescriptionHelper
{
    private static readonly Regex GridReferencePattern =
        new(@"[A-Z]{2} ?\d{4,5} ?\d{4,5}", RegexOptions.Compiled);

    // Two points under one condition number, which the limits then name rather than number.
    // "Between X and Y marked 'A' and 'B'" is one transfer, and says nothing of respectively.
    public static List<(string Name, string GridRef)> PointsNamedRespectively(string description)
    {
        var text = description.Replace("\"", "'");

        if (!text.Contains(" respectively ", StringComparison.OrdinalIgnoreCase))
        {
            return [];
        }

        var afterMarked = text.Split("marked '");

        if (afterMarked.Length < 2)
        {
            return [];
        }

        var names = afterMarked[1]
            .Split("' and '")
            .Select(part => part.Split('\'')[0].Trim())
            .Where(part => part.Length > 0)
            .ToList();

        var gridRefs = GridReferencePattern.Matches(text)
            .Select(match => match.Value.Trim())
            .ToList();

        return names.Count >= 2 && names.Count == gridRefs.Count
            ? names.Zip(gridRefs).ToList()
            : [];
    }
}
