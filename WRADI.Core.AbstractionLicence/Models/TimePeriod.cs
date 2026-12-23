using System.Text.Json.Serialization;
using WRADI.Core.AbstractionLicence.Enums;

namespace WRADI.Core.AbstractionLicence.Models;

public class TimePeriod
{
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public AbstractionPeriodType? PeriodType { get; set; }
    
    public string? StartDate { get; set; }

    public string? EndDate { get; set; }
    
    public PartialDate? Start { get; set; }

    public PartialDate? End { get; set; }

    public bool? Inclusive { get; set; }

    public bool IsStartDateFlagged => GetDateProblems(StartDate, Start).Count > 0;

    public bool IsEndDateFlagged => GetDateProblems(EndDate, End).Count > 0;

    public string? DateFlagReason
    {
        get
        {
            var parts = GetDateProblems(StartDate, Start)
                .Select(problem => $"Start date '{StartDate}': {problem}")
                .Concat(GetDateProblems(EndDate, End)
                    .Select(problem => $"End date '{EndDate}': {problem}"))
                .ToList();

            return parts.Count == 0 ? null : string.Join("; ", parts);
        }
    }

    public override string ToString()
    {
        var start = DescribeDate(Start, StartDate);
        var end = DescribeDate(End, EndDate);

        if (start == null && end == null)
        {
            return PeriodType?.ToString() ?? "N/A";
        }

        return $"{start ?? "N/A"} to {end ?? "N/A"}";
    }

    private static string? DescribeDate(PartialDate? date, string? text)
    {
        if (!string.IsNullOrWhiteSpace(text) && (date == null || date.GetProblems().Count > 0))
        {
            return text.Trim();
        }

        var formatted = date?.ToString();
        return string.IsNullOrEmpty(formatted) ? null : formatted;
    }

    private static List<string> GetDateProblems(string? text, PartialDate? date)
    {
        if (date != null)
        {
            return date.GetProblems();
        }

        return string.IsNullOrWhiteSpace(text) ? [] : ["could not be read as a date"];
    }
}
