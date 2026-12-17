using System.Text.RegularExpressions;
using WRADI.Core.AbstractionLicence.Models;

namespace WRADI.DocumentType.AbstractionLicence.Helpers;

/// Reads what it can of a date from licence text, and keeps what it could not. It does not
/// judge the result: "31 April" is returned as read, and PartialDate.GetProblems says why it
/// is no date.
public static class PartialDateParser
{
    private static readonly string[] MonthNames =
    [
        "january", "february", "march", "april", "may", "june",
        "july", "august", "september", "october", "november", "december"
    ];

    // Index i is month i + 1. "Sept" is as common on licences as "Sep".
    private static readonly string[][] MonthAbbreviations =
    [
        ["jan"], ["feb"], ["mar"], ["apr"], [], ["jun"],
        ["jul"], ["aug"], ["sep", "sept"], ["oct"], ["nov"], ["dec"]
    ];

    private static readonly Regex DayWord = new(@"^(\d{1,2})(?:st|nd|rd|th)?$",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex YearWord = new(@"^\d{4}$", RegexOptions.Compiled);

    private static readonly Regex Ordinal = new(@"^(?:st|nd|rd|th)$",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly char[] Punctuation = [',', '.', ':', ';'];

    public static PartialDate? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var words = Words(text);
        var date = new PartialDate();
        var unparsed = new List<string>();

        foreach (var word in words)
        {
            if (date.Day == null && DayWord.Match(word) is { Success: true } day)
            {
                date.Day = int.Parse(day.Groups[1].Value);
            }
            else if (date.Month == null && MonthNumber(word) is { } month)
            {
                date.Month = month;
            }
            else if (date.Year == null && YearWord.IsMatch(word))
            {
                date.Year = int.Parse(word);
            }
            else
            {
                unparsed.Add(word);
            }
        }

        date.UnparsedText = unparsed.Count == 0 ? null : string.Join(' ', unparsed);

        return date;
    }

    // "1 st November" is one date: OCR splits the ordinal off, so it is joined back on.
    private static List<string> Words(string text)
    {
        var words = new List<string>();

        foreach (var raw in text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            var word = raw.Trim(Punctuation);

            if (word.Length == 0)
            {
                continue;
            }

            if (Ordinal.IsMatch(word) && words.Count > 0 && words[^1].All(char.IsDigit))
            {
                words[^1] += word;
                continue;
            }

            words.Add(word);
        }

        return words;
    }

    /// The month a whole word names, in full or abbreviated ("Apr", "Apr."); null for any other word.
    public static int? MonthNumber(string word)
    {
        var name = word.TrimEnd('.');

        for (var i = 0; i < MonthNames.Length; i++)
        {
            if (MonthNames[i].Equals(name, StringComparison.OrdinalIgnoreCase)
                || MonthAbbreviations[i].Contains(name, StringComparer.OrdinalIgnoreCase))
            {
                return i + 1;
            }
        }

        return null;
    }
}
