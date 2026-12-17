using System.Globalization;

namespace WRADI.Core.AbstractionLicence.Models;

[VerifiedAsAWhole]
public class PartialDate
{
    public int? Day { get; set; }

    public int? Month { get; set; }

    public int? Year { get; set; }

    // The words the parser could not place. Null when the text read cleanly.
    public string? UnparsedText { get; set; }

    public List<string> GetProblems()
    {
        var problems = new List<string>();

        if (Month == null)
        {
            problems.Add("no month recognised");
        }
        else if (Month is < 1 or > 12)
        {
            problems.Add($"month {Month} is not between 1 and 12");
        }

        if (Day is < 1 or > 31)
        {
            problems.Add($"day {Day} is not between 1 and 31");
        }
        else if (Day != null && Month is >= 1 and <= 12 && Day > DaysInMonth(Month.Value, Year))
        {
            problems.Add(Year == null
                ? $"{MonthName(Month.Value)} has no day {Day}"
                : $"{MonthName(Month.Value)} {Year} has no day {Day}");
        }

        if (!string.IsNullOrWhiteSpace(UnparsedText))
        {
            problems.Add($"unrecognised text '{UnparsedText}'");
        }

        return problems;
    }

    public bool IsSameAs(PartialDate? other)
        => other != null
           && Day == other.Day
           && Month == other.Month
           && Year == other.Year
           && UnparsedText == other.UnparsedText;

    public static bool AreSame(PartialDate? a, PartialDate? b)
        => a == null ? b == null : a.IsSameAs(b);

    private static int DaysInMonth(int month, int? year)
        => year is >= 1 and <= 9999 ? DateTime.DaysInMonth(year.Value, month) : DateTime.DaysInMonth(2000, month);

    private static string MonthName(int month)
        => CultureInfo.InvariantCulture.DateTimeFormat.GetMonthName(month);

    public override string ToString()
    {
        var parts = new List<string>();

        if (Day != null)
        {
            parts.Add(Day.Value.ToString(CultureInfo.InvariantCulture));
        }

        if (Month != null)
        {
            parts.Add(Month is >= 1 and <= 12 ? MonthName(Month.Value) : $"month {Month}");
        }

        if (Year != null)
        {
            parts.Add(Year.Value.ToString(CultureInfo.InvariantCulture));
        }

        return string.Join(' ', parts);
    }
}
