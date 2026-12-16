using System.Text.RegularExpressions;
using WALE.ProcessFile.Core.Models;
using WRADI.Core.AbstractionLicence.Models;

namespace WRADI.Core.AbstractionLicence.Helpers;

/// <summary>
/// How a limit clause names its points and purposes, and which clause its text belongs to.
/// </summary>
public static class LimitQualifierHelper
{
    public static string? PointLabelFromDescription(string? description)
    {
        if (string.IsNullOrWhiteSpace(description))
        {
            return null;
        }

        var match = Regex.Match(description, @"\(([^)]{4,})\)");

        return match.Success ? match.Groups[1].Value : null;
    }

    public static readonly string[] LimitUnits = ["cubic metres", "litres", "gallons"];

    public static void MoveTrailingAggregateHeadingToNextClause(List<LabelGroupResult> clauses)
    {
        for (var i = 0; i < clauses.Count - 1; i++)
        {
            var lines = clauses[i].Text;

            if (lines == null || lines.Count < 2)
            {
                continue;
            }

            var headingStart = -1;

            // From 1: the first line carries the clause number and DocumentIdentifier comes from it.
            for (var line = 1; line < lines.Count; line++)
            {
                if (!IsTrailingHeading(lines[line].Text))
                {
                    continue;
                }

                headingStart = line;
                break;
            }

            if (headingStart < 1)
            {
                continue;
            }

            // A heading introduces limits, so a clause that has already given its own values
            // cannot own one: that heading belongs to the clause below.
            var clauseAlreadyGaveItsValues = lines
                .Take(headingStart)
                .Any(line => LimitUnits.Any(unit =>
                    line.Text.Contains(unit, StringComparison.OrdinalIgnoreCase)));

            if (!clauseAlreadyGaveItsValues)
            {
                continue;
            }

            clauses[i].Text = lines.Take(headingStart).ToList();
            clauses[i + 1].Text = lines.Skip(headingStart)
                .Concat(clauses[i + 1].Text ?? [])
                .ToList();
        }
    }

    /// A clause number sits in its own column, so a heading can be typeset above the number it
    /// belongs to and arrive inside the clause before it. A purpose heading must end in a colon:
    /// "for the purpose of" also trails a clause's own values, and moving one takes them with it.
    private static bool IsTrailingHeading(string text)
    {
        text = text.Trim();

        return text.StartsWith("The aggregate quantity", StringComparison.OrdinalIgnoreCase)
            || (text.EndsWith(':')
                && text.StartsWith("For the purpose", StringComparison.OrdinalIgnoreCase));
    }

    // A limit can qualify itself by pointing at another condition - "For the purpose of condition
    // 4.1", "for the points specified in conditions 2.1 and 2.2" - and otherwise reads unqualified.
    public static bool CitedByConditionNumber(string text, string qualifierPattern, string? identifier)
    {
        if (string.IsNullOrWhiteSpace(identifier))
        {
            return false;
        }

        var references = Regex.Matches(
            text,
            $@"\b{qualifierPattern}\b[^.:;]{{0,24}}?\bconditions?\b([^:;]{{0,24}})",
            RegexOptions.IgnoreCase);

        return references.Any(reference => Regex.IsMatch(
            reference.Groups[1].Value,
            $@"(?<![\d.]){Regex.Escape(identifier)}(?![\d])"));
    }

    // "6.1 Abstraction Point A and B" heads 6.1.1 and 6.1.2: the qualifier is on the heading and
    // the values on the sub-clauses, so neither binds a point alone.
    public static Dictionary<LabelGroupResult, string> HeadingQualifierTextByClause(
        List<LabelGroupResult> clauses)
    {
        var identified = clauses
            .Select(clause => (Clause: clause, Identifier: ClauseIdentifier(clause)))
            .Where(x => !string.IsNullOrWhiteSpace(x.Identifier))
            .ToList();

        var qualifiers = new Dictionary<LabelGroupResult, string>();

        foreach (var (clause, identifier) in identified)
        {
            var heading = identified.FirstOrDefault(other =>
                other.Identifier != identifier
                && identifier!.StartsWith(other.Identifier + ".", StringComparison.Ordinal));

            // Only the heading's own line: its Text runs on into the sub-clauses below it, so the
            // whole block would drag their values in and no longer read as a heading at all.
            var headingLine = heading.Clause?.Text?.FirstOrDefault()?.Text;

            if (string.IsNullOrWhiteSpace(headingLine)
                || LimitUnits.Any(unit => headingLine.Contains(unit, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            qualifiers[clause] = headingLine;
        }

        return qualifiers;
    }

    public static string? ClauseIdentifier(LabelGroupResult clause) =>
        clause.SubResults
            .FirstOrDefault(sr => sr.MatchedLabelName == "DocumentIdentifier")?
            .Text?
            .FirstOrDefault()?
            .Text;

    // "For Purpose 4.1" names a purpose by condition number with no "condition" keyword to anchor
    // on. The run stops at a colon so the limit values below cannot bind a purpose.
    public static bool CitedDirectly(string text, string qualifierPattern, string? identifier)
    {
        if (string.IsNullOrWhiteSpace(identifier))
        {
            return false;
        }

        var runs = Regex.Matches(text, $@"\b{qualifierPattern}\b([^:;]{{0,40}})", RegexOptions.IgnoreCase);

        // "for all purposes shall not exceed 4.2 litres per second" puts a flow rate within reach
        // of the keyword, and 4.2 is also a purpose number: a figure carrying a unit is a quantity.
        return runs.Any(run => Regex.IsMatch(
            run.Groups[1].Value,
            $@"(?<![\w.]){Regex.Escape(identifier)}(?![\d])(?!\s*(?:litres?|cubic|metres?|meters?|gallons?|million|thousand|m\u00b3|l/s)\b)",
            RegexOptions.IgnoreCase));
    }

    public static string? LeadingClauseNumber(string? documentIdentifier)
    {
        var match = Regex.Match(documentIdentifier ?? string.Empty, @"^(\d+)\.");

        return match.Success ? match.Groups[1].Value : null;
    }

    /// "For the purpose of agriculture other than spray irrigation" names one purpose, but
    /// "Spray irrigation" is a whole word inside it, so both bind and the clause reads as
    /// covering two purposes - which promotes it to an aggregate.
    public static List<Purpose> WithoutPurposesOnlyMatchedInsideAnother(
        List<Purpose> purposes,
        string clauseText)
    {
        if (purposes.Count < 2)
        {
            return purposes;
        }

        var spans = purposes.ToDictionary(
            purpose => purpose,
            purpose => WholeWordSpans(clauseText, purpose.Description));

        return purposes
            .Where(purpose =>
            {
                var own = spans[purpose];

                return own.Count == 0 || !own.All(span => purposes.Any(other =>
                    !ReferenceEquals(other, purpose)
                    && spans[other].Any(outer => outer.Start <= span.Start
                                                 && outer.Start + outer.Length >= span.Start + span.Length
                                                 && outer.Length > span.Length)));
            })
            .ToList();
    }

    private static List<(int Start, int Length)> WholeWordSpans(string text, string? term) =>
        string.IsNullOrWhiteSpace(term)
            ? []
            : Regex.Matches(text, $@"(?<![\w-]){Regex.Escape(term)}(?![\w-])", RegexOptions.IgnoreCase)
                .Select(match => (match.Index, match.Length))
                .ToList();


    /// And by its head - "For the purpose of power production" against the licence's "Power
    /// production: hydro-electric power generation".
    public static PurposeOfAbstraction? UniquelyNamedByLeadingPhrase(
        IReadOnlyList<PurposeOfAbstraction> purposes,
        string clauseText)
    {
        PurposeOfAbstraction? found = null;

        foreach (var purpose in purposes)
        {
            var words = (purpose.Description ?? string.Empty)
                .Split(' ', StringSplitOptions.RemoveEmptyEntries);

            for (var take = words.Length - 1; take >= 2; take--)
            {
                var head = string.Join(' ', words[..take]).TrimEnd(':', ',', ';', '-');

                // A purpose is named in words, so a head carrying a figure is a date or a
                // quantity rather than a name.
                if (head.Length == 0
                    || head.Any(char.IsDigit)
                    || !Regex.IsMatch(clauseText, $@"(?<![\w-]){Regex.Escape(head)}(?![\w-])",
                        RegexOptions.IgnoreCase))
                {
                    continue;
                }

                var alsoStartsOthers = purposes.Any(other =>
                    !ReferenceEquals(other, purpose)
                    && (other.Description ?? string.Empty).StartsWith(head, StringComparison.OrdinalIgnoreCase));

                if (alsoStartsOthers || found != null)
                {
                    return null;
                }

                found = purpose;
                break;
            }
        }

        return found;
    }

    /// A clause can cite the same point twice over - "Abstraction Points 'A' and 'B' specified in
    /// conditions 2.1 and 2.2" - and each route binds it separately. The number identifies a point
    /// only where the licence has one point carrying it: several points can share a number, and
    /// there only the name settles it.
    public static bool AlreadyBoundToClause(
        IReadOnlyList<Point>? boundPoints,
        IReadOnlyList<PointOfAbstraction> allPoints,
        PointOfAbstraction documentPoint)
    {
        if (boundPoints == null || boundPoints.Count == 0)
        {
            return false;
        }

        if (boundPoints.Any(bound => bound.Id == documentPoint.Name))
        {
            return true;
        }

        return allPoints.Count(point => point.Id == documentPoint.Id) == 1
               && boundPoints.Any(bound => bound.Id == documentPoint.Id);
    }

    /// A clause names a purpose by its tail - "For the purpose of wheel washing" against the
    /// licence's "Industrial wheel washing". Only an unambiguous tail binds: "irrigation" ends
    /// both "Spray irrigation" and "Trickle irrigation", so it names neither.
    public static PurposeOfAbstraction? UniquelyNamedByTrailingPhrase(
        IReadOnlyList<PurposeOfAbstraction> purposes,
        string clauseText)
    {
        PurposeOfAbstraction? found = null;

        foreach (var purpose in purposes)
        {
            var words = (purpose.Description ?? string.Empty)
                .Split(' ', StringSplitOptions.RemoveEmptyEntries);

            // Longest tail first, and never the whole description - that is the existing match.
            for (var take = words.Length - 1; take >= 2; take--)
            {
                var tail = string.Join(' ', words[^take..]);

                // A description that absorbed the page footer ends with the licence serial, and
                // every clause carries that footer, so the tail bound text naming no purpose.
                if (tail.Any(char.IsDigit)
                    || !Regex.IsMatch(clauseText, $@"(?<![\w-]){Regex.Escape(tail)}(?![\w-])",
                        RegexOptions.IgnoreCase))
                {
                    continue;
                }

                var alsoEndsOthers = purposes.Any(other =>
                    !ReferenceEquals(other, purpose)
                    && (other.Description ?? string.Empty).EndsWith(tail, StringComparison.OrdinalIgnoreCase));

                if (alsoEndsOthers || found != null)
                {
                    return null;
                }

                found = purpose;
                break;
            }
        }

        return found;
    }

}
