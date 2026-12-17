using System.Text.RegularExpressions;
using WALE.ProcessFile.Core.Models;
using WRADI.Core.AbstractionLicence.Enums;
using WRADI.Core.AbstractionLicence.Helpers;
using WRADI.Core.AbstractionLicence.Models;
using WRADI.DocumentType.AbstractionLicence.Configuration;
using WRADI.DocumentType.AbstractionLicence.Enums;

namespace WRADI.DocumentType.AbstractionLicence.Helpers;

public static class LimitPeriodHelper
{
    public static PeriodOfAbstraction[] GetPeriods(
        List<LabelGroupResult> matches,
        NaldAbstractionData? naldDataLine,
        ref Dictionary<string, object?> noneSchemaData)
    {
        noneSchemaData.Add("NaldPeriodsData", naldDataLine?.Periods ?? []);

        var periodResults = matches.FirstOrDefault(result => result.LabelGroupName == "PeriodsOfAbstraction");
        var returnList = new List<PeriodOfAbstraction>();

        if (periodResults == null)
        {
            return returnList.ToArray();
        }

        if (periodResults.MatchedLabelName == "DuringTheMonthsXToYOnlyText")
        {
            if (periodResults.SubResults.Count != 2)
            {
                return returnList.ToArray();
            }

            returnList.Add(new PeriodOfAbstraction
            {
                PeriodType = AbstractionPeriodType.SetPeriod,
                Description = periodResults.Text?.FirstOrDefault()?.Text,
                Inclusive = true,
                StartDate = periodResults.SubResults[0].Text?.FirstOrDefault()?.Text,
                EndDate = periodResults.SubResults[1].Text?.FirstOrDefault()?.Text,
                NaldPeriodStart = GetNaldPeriodStartDate(naldDataLine,
                    periodResults.Text?.FirstOrDefault()?.Text),
                NaldPeriodEnd = GetNaldPeriodEndDate(naldDataLine,
                    periodResults.Text?.FirstOrDefault()?.Text)
            });
        }

        foreach (var pointResult in periodResults.SubResults)
        {
            var periodPeriodNumber = pointResult.SubResults
                .FirstOrDefault(x => x.MatchedLabelName == "PeriodPeriodNumber");

            var textWithoutNumber = pointResult.SubResults
                .FirstOrDefault(x => x.MatchedLabelName == "PeriodTextWithoutPurposeAndPoint")?
                .Text?
                .Select(t => t.Text)
                .ToList();

            if (textWithoutNumber == null && periodPeriodNumber == null)
            {
                continue;
            }

            var tKey = "Up to and Including ";

            var allTextWithoutNumber = textWithoutNumber?
                .Where(t => !t.StartsWith(tKey, StringComparison.OrdinalIgnoreCase))
                .ToArray();

            if (allTextWithoutNumber == null)
            {
                continue;
            }

            var upToAndIncludeLine = textWithoutNumber?
                .FirstOrDefault(t => t.StartsWith(tKey, StringComparison.OrdinalIgnoreCase));
            TimeCutoff? timeCutoff = null;

            if (upToAndIncludeLine != null)
            {
                var date = upToAndIncludeLine.Replace(tKey, string.Empty);

                timeCutoff = new TimeCutoff
                {
                    CutoffType = CutoffType.Upto,
                    Date = date
                };
            }

            var text = textWithoutNumber != null
                ? string.Join('\n', textWithoutNumber)
                : null;

            var number = periodPeriodNumber?.Text?.FirstOrDefault()?.Text;

            var inclusive = text?.Contains("inclusive",
                StringComparison.OrdinalIgnoreCase) ?? false;

            var allYear = text == "All year";

            // TODO next bit should be done in config
            var dateParts = text?
                .Replace("From", string.Empty)
                .Replace("inclusive", string.Empty)
                .Split(" to ");

            var startDate = dateParts?[0].Trim();
            var endDate = dateParts?.Length >= 2 ? dateParts[1].Trim() : null;

            returnList.Add(new PeriodOfAbstraction
            {
                Id = number,
                PeriodType = allYear ? AbstractionPeriodType.PerYear : AbstractionPeriodType.SetPeriod,
                Description = text,
                Inclusive = inclusive,
                StartDate = startDate,
                EndDate = endDate,
                TimeCutoff = timeCutoff,
                PointIds = null, // TODO set purpose ids and point ids
                PurposeIds = null, // TODO set purpose ids and point ids
                NaldPeriodStart = GetNaldPeriodStartDate(naldDataLine,
                    periodResults.Text?.FirstOrDefault()?.Text),
                NaldPeriodEnd = GetNaldPeriodEndDate(naldDataLine,
                    periodResults.Text?.FirstOrDefault()?.Text)
            });
        }

        return returnList.ToArray();
    }

    // One phrase, one reading. These two used to match the same text independently, so
    // "Up to and including 31 March" satisfied both: a period running from "Up" to
    // "and including 31 March", and a correct Upto cutoff.
    private enum PeriodShape
    {
        None,
        Range,
        UpperBound,
        LowerBound
    }

    private readonly record struct PeriodPhrase(PeriodShape Shape, string? Start, string? End);

    // Licences appear in mixed case and in full caps, and String.Split takes no comparison.
    private static string[] SplitOn(string text, string separator)
    {
        return Regex.Split(text, Regex.Escape(separator), RegexOptions.IgnoreCase)
            .Select(part => part.Trim())
            .ToArray();
    }

    private static string? AfterFirst(string text, string marker)
    {
        var at = text.IndexOf(marker, StringComparison.OrdinalIgnoreCase);

        return at < 0 ? null : OnlyTheDate(text[(at + marker.Length)..]);
    }

    // The date ends where the clause does, or the value runs on into the rest of the
    // sentence: "31 July, abstraction shall not exceed 60,000". Not every continuation has a
    // comma to cut at - "31 March 2028 for the purpose of trickle irrigation".
    private static string OnlyTheDate(string text)
    {
        var comma = text.IndexOf(',');
        var purpose = text.IndexOf(" for the purpose", StringComparison.OrdinalIgnoreCase);

        var ends = new[] { comma, purpose }.Where(at => at >= 0).ToList();

        return (ends.Count == 0 ? text : text[..ends.Min()]).Trim(' ', ',', '.', ':', ';');
    }

    private static readonly string[] MonthNames =
    [
        "january", "february", "march", "april", "may", "june",
        "july", "august", "september", "october", "november", "december"
    ];

    // One end of a range is often left open - "to the end of the season", "and such date as the
    // Agency may specify". The bound that does read is still worth keeping, as the boundary it is.
    private static PeriodPhrase Range(string? start, string? end)
    {
        var from = start == null ? null : BareDate(start);
        var to = end == null ? null : BareDate(end);

        if (from != null && to != null)
        {
            return new PeriodPhrase(PeriodShape.Range, from, to);
        }

        if (from != null)
        {
            return new PeriodPhrase(PeriodShape.LowerBound, from, null);
        }

        return to != null
            ? new PeriodPhrase(PeriodShape.UpperBound, null, to)
            : new PeriodPhrase(PeriodShape.None, null, null);
    }

    /// Shaun Ricketts' rule, on 2/26/34/031: a cutoff heading applies to every document identifier
    /// below it. A clause cannot reach its own heading - the heading is matched under whichever
    /// clause it sits beside, never the ones further down the block it governs.
    ///
    /// A clause's own first line wins over the heading, because some carry the cutoff in their own
    /// wording: "For the purpose of spray irrigation until 31 March 2027:".
    public static Dictionary<LabelGroupResult, LabelGroupResult> CutoffMatchByClause(
        List<LabelGroupResult> clauses)
    {
        var spans = clauses
            .Select(clause => new
            {
                Clause = clause,
                Identifier = LimitQualifierHelper.ClauseIdentifier(clause),
                Start = clause.Text is { Count: > 0 } start
                    ? (start[0].PageNumber, start[0].LineNumber)
                    : ((int, int)?)null,
                End = clause.Text is { Count: > 0 } end
                    ? (end[^1].PageNumber, end[^1].LineNumber)
                    : ((int, int)?)null
            })
            .OrderBy(span => span.Start?.Item1).ThenBy(span => span.Start?.Item2)
            .ToList();

        var ownWording = new Dictionary<LabelGroupResult, LabelGroupResult>();
        var headings = new List<((int Page, int Line) Position, LabelGroupResult Match)>();

        foreach (var span in spans)
        {
            foreach (var match in span.Clause.SubResults
                         .Where(subResult => subResult.MatchedLabelName == "DateOnly"))
            {
                var position = (match.LabelStartPageNumber, match.LabelStartLineNumber);

                if (span.Start == null || span.End == null)
                {
                    ownWording.TryAdd(span.Clause, match);
                    continue;
                }

                // A parent clause's span runs over its sub-clauses and their headings: 6.1.1 of
                // 7/34/11/0G03/80 spans both halves of its own condition.
                if (position == span.Start.Value)
                {
                    ownWording.TryAdd(span.Clause, match);
                    continue;
                }

                if (IsCutoffHeading(match))
                {
                    headings.Add((position, match));
                }
            }
        }

        var chosen = new Dictionary<LabelGroupResult, LabelGroupResult>(ownWording);

        foreach (var span in spans)
        {
            if (chosen.ContainsKey(span.Clause) || span.Start == null)
            {
                continue;
            }

            var governing = headings
                .Where(heading => !AggregateHelper.IsBefore(
                    span.Start.Value.Item1, span.Start.Value.Item2, heading.Position))
                .Where(heading => Governs(
                    GovernedIdentifier(heading.Position, spans
                        .Select(other => (other.Start, other.Identifier))),
                    span.Identifier))
                .OrderBy(heading => heading.Position.Page).ThenBy(heading => heading.Position.Line)
                .LastOrDefault();

            if (governing.Match != null)
            {
                chosen[span.Clause] = governing.Match;
            }
        }

        return chosen;
    }

    /// A date reading on past its own clause is still a date, but is not clean enough to copy
    /// onto the other clauses in the block.
    private static bool IsCutoffHeading(LabelGroupResult match) =>
        GetTimeCutoff(match) is { Date.Length: > 0 and <= 25 };

    private static string? GovernedIdentifier(
        (int Page, int Line) heading,
        IEnumerable<((int, int)? Start, string? Identifier)> spans) =>
        spans
            .Where(span => span.Start != null
                           && !AggregateHelper.IsBefore(
                               span.Start.Value.Item1, span.Start.Value.Item2, heading))
            .Select(span => span.Identifier)
            .FirstOrDefault(identifier => !string.IsNullOrWhiteSpace(identifier));

    /// Both forms occur: 7/34/11/0G03/80 heads 6.1.1 and 6.1.2 separately and 6.2 is a different
    /// abstraction point that neither heading reaches, while 2/27/28/177 carries the cutoff as the
    /// text of 6.1 itself, whose limits are 6.1.1 to 6.1.3.
    private static bool Governs(string? scope, string? identifier)
    {
        if (string.IsNullOrWhiteSpace(scope) || string.IsNullOrWhiteSpace(identifier))
        {
            return false;
        }

        return Siblings(scope) == Siblings(identifier)
               || identifier.StartsWith(scope + ".", StringComparison.Ordinal);
    }

    private static string? Siblings(string identifier)
    {
        var lastDot = identifier.LastIndexOf('.');

        return lastDot <= 0 ? identifier : identifier[..lastDot];
    }

    private static PeriodPhrase Bound(PeriodShape shape, string value) =>
        BareDate(value) is { } date
            ? shape == PeriodShape.UpperBound
                ? new PeriodPhrase(shape, null, date)
                : new PeriodPhrase(shape, date, null)
            : new PeriodPhrase(PeriodShape.None, null, null);

    /// Searching for a month anywhere in the value instead would read "such date as the Agency may
    /// specify" as May, and testing only for a digit lets "within 28 calendar days of 31 March"
    /// through. A date opens the value, give or take an article.
    private static string? BareDate(string value)
    {
        var date = OnlyTheDate(value);

        if (date.StartsWith("the ", StringComparison.OrdinalIgnoreCase))
        {
            date = date[4..].TrimStart();
        }

        return date.Length > 0
               && (char.IsDigit(date[0])
                   || MonthNames.Any(month =>
                       date.StartsWith(month, StringComparison.OrdinalIgnoreCase)))
            ? date
            : null;
    }

    private static PeriodPhrase Classify(LabelGroupResult? match)
    {
        var value = match?.Text?.FirstOrDefault()?.Text;

        if (string.IsNullOrWhiteSpace(value))
        {
            return new PeriodPhrase(PeriodShape.None, null, null);
        }

        var work = value
            .Replace("inclusive", string.Empty, StringComparison.OrdinalIgnoreCase)
            .Trim(' ', ',', '.', ':', ';');

        // Tested before the range split, which would otherwise read this as a range starting at "Up".
        if (AfterFirst(work, "Up to and including") is { Length: > 0 } upTo)
        {
            return Bound(PeriodShape.UpperBound, upTo);
        }

        if (AfterFirst(work, "Until ") is { Length: > 0 } until)
        {
            return Bound(PeriodShape.UpperBound, until);
        }

        // "Up to 31 March" without the "and including", a smaller share of the same fault.
        if (work.StartsWith("Up to ", StringComparison.OrdinalIgnoreCase)
            && AfterFirst(work, "Up to ") is { Length: > 0 } upToOnly)
        {
            return Bound(PeriodShape.UpperBound, upToOnly);
        }

        // The one range wording joined by "and" rather than "to".
        if (AfterFirst(work, "Between ") is { Length: > 0 } between)
        {
            var ends = SplitOn(between, " and ");

            if (ends.Length == 2)
            {
                return Range(OnlyTheDate(ends[0]), OnlyTheDate(ends[1]));
            }
        }

        var normalised = work
            .Replace(" and ending on ", " to ", StringComparison.OrdinalIgnoreCase)
            .Replace("beginning on ", string.Empty, StringComparison.OrdinalIgnoreCase);

        var parts = SplitOn(normalised, " to ");

        if (parts.Length >= 2)
        {
            return Range(AfterFirst(parts[0], "From ") ?? OnlyTheDate(parts[0]), OnlyTheDate(parts[1]));
        }

        return AfterFirst(work, "From ") is { Length: > 0 } onlyStart
            ? Bound(PeriodShape.LowerBound, onlyStart)
            : new PeriodPhrase(PeriodShape.None, null, null);
    }

    public static TimePeriod? GetTimePeriod(LabelGroupResult? match)
    {
        var phrase = Classify(match);

        return phrase.Shape != PeriodShape.Range
            ? null
            : new TimePeriod
            {
                StartDate = phrase.Start,
                EndDate = phrase.End,
                PeriodType = AbstractionPeriodType.SetPeriod,
                Inclusive = true
            };
    }

    public static TimeCutoff? GetTimeCutoff(LabelGroupResult? match)
    {
        var phrase = Classify(match);

        return phrase.Shape switch
        {
            PeriodShape.UpperBound => new TimeCutoff { CutoffType = CutoffType.Upto, Date = phrase.End },
            PeriodShape.LowerBound => new TimeCutoff { CutoffType = CutoffType.From, Date = phrase.Start },
            _ => null
        };
    }

    private static readonly string[] OtherDefinitionOfYearSections =
    [
        DocumentSectionNames.Records,
        DocumentSectionNames.FurtherConditions,
        DocumentSectionNames.Additional,
        DocumentSectionNames.ReasonsForConditions,
        DocumentSectionNames.OtherConditions,
        DocumentSectionNames.FurtherProvisions
    ];

    public static DefinitionOfYear? GetDefinitionOfYear(List<LabelGroupResult> matches)
    {
        return GetDefinitionOfYearFromAbstractionLimits(matches)
               ?? GetDefinitionOfYearFromOtherSections(matches);
    }

    private static DefinitionOfYear? GetDefinitionOfYearFromAbstractionLimits(List<LabelGroupResult> matches)
    {
        var abstractionLimitsSection = matches
            .FirstOrDefault(result => result.LabelGroupName == DocumentSectionNames.AbstractionLimits);

        var definition = abstractionLimitsSection?
            .SubResults
            .Where(res => res.MatchedLabelName == "AbstractionLimitPoint")
            .SelectMany(res => res.SubResults)
            .Where(res => res.MatchedLabelName == "AbstractionLimitPointSub")
            .Select(sub => sub.SubResults
                .SingleOrDefault(sr =>
                    sr.MatchedLabelName == AbstractionLicenceLabelConfiguration.YearDefinitionLabelName))
            .FirstOrDefault(d => d != null);

        return definition == null
            ? null
            : ToDefinitionOfYear(definition, DocumentSectionNames.AbstractionLimits);
    }

    private static DefinitionOfYear? GetDefinitionOfYearFromOtherSections(List<LabelGroupResult> matches)
    {
        foreach (var sectionName in OtherDefinitionOfYearSections)
        {
            var section = matches.FirstOrDefault(result => result.LabelGroupName == sectionName);

            var definition = section?.SubResults
                .SelectMany(r => r.SubResults)
                .Where(r => r.MatchedLabelName == AbstractionLicenceLabelConfiguration.YearMeansLabelName)
                .SelectMany(r => r.SubResults)
                .FirstOrDefault(r =>
                    r.MatchedLabelName == AbstractionLicenceLabelConfiguration.YearDefinitionLabelName);

            if (definition != null)
            {
                return ToDefinitionOfYear(definition, sectionName);
            }
        }

        return null;
    }

    private static string JoinLines(LabelGroupResult result)
        => string.Join(" ", result.Text?.Select(line => line.Text) ?? []);

    private static DefinitionOfYear ToDefinitionOfYear(LabelGroupResult definition, string sectionName)
    {
        var dates = definition.SubResults;
        var text = JoinLines(definition);
        var inclusive = text.Contains("beginning on") || text.Contains("ending on");

        return new DefinitionOfYear
        {
            PeriodType = AbstractionPeriodType.SetPeriod,
            Inclusive = inclusive,
            StartDate = dates.FirstOrDefault()?.Text?.FirstOrDefault()?.Text,
            EndDate = dates.LastOrDefault()?.Text?.FirstOrDefault()?.Text,
            ContainedIn =
            [
                new ContainedInInformation
                {
                    Source = InformationSource.Document,
                    SectionName = sectionName,
                    LineNumber = definition.LabelStartLineNumber,
                    PageNumber = definition.LabelStartPageNumber
                }
            ]
        };
    }

    public static string? GetNaldPeriodStartDate(NaldAbstractionData? naldDataLine, string? description)
    {
        if (naldDataLine == null)
        {
        }

        if (naldDataLine?.Periods.Count is null or 0)
        {
            return null;
        }

        var periods = naldDataLine.Periods;
        var period = periods.Count == 1
            ? periods[0]
            : periods.First(p => p.PeriodStartDay != null);

        return $"{period.PeriodStartDay}/{period.PeriodStartMonth}";
    }

    public static string? GetNaldPeriodEndDate(NaldAbstractionData? naldDataLine, string? description)
    {
        if (naldDataLine?.Periods.Count is null or 0)
        {
            return null;
        }

        var periods = naldDataLine.Periods;
        var period = periods.Count == 1
            ? periods[0]
            : periods.First(p => p.PeriodEndDay != null);

        return $"{period.PeriodEndDay}/{period.PeriodEndMonth}";
    }

    public static LimitPeriodType ToLimitPeriodType(string? text)
    {
        return text?.ToLower() switch
        {
            "per second" => LimitPeriodType.PerSecond,
            "per minute" => LimitPeriodType.PerMinute,
            "per hour" => LimitPeriodType.PerHour,
            "per day" => LimitPeriodType.PerDay,
            "per week" => LimitPeriodType.PerWeek,
            "per month" => LimitPeriodType.PerMonth,
            "per annum" => LimitPeriodType.PerYear,
            "per year" => LimitPeriodType.PerYear,
            "aggregate annual abstraction" => LimitPeriodType.PerYear,
            "in total" => LimitPeriodType.InTotal,
            "total annual quantity" => LimitPeriodType.InTotal,
            "consecutive five year" => LimitPeriodType.Per5Years,
            "five consecutive years" => LimitPeriodType.Per5Years,
            "over any 5-year period" => LimitPeriodType.Per5Years,
            _ => throw new NotSupportedException($"Unknown limit period type '{text}'")
        };
    }
}