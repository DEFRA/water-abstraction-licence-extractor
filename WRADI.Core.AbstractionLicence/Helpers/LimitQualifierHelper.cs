using System.Text.RegularExpressions;
using WALE.ProcessFile.Core.Models;

namespace WRADI.DocumentType.AbstractionLicence.Helpers;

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

    // A clause introduces its limits with "The aggregate quantity ... shall not exceed" and never
    // ends with it, so that sentence trailing a clause's own values heads the clause below.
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
                if (!lines[line].Text.TrimStart()
                        .StartsWith("The aggregate quantity", StringComparison.OrdinalIgnoreCase))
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

        return runs.Any(run => Regex.IsMatch(
            run.Groups[1].Value,
            $@"(?<![\w.]){Regex.Escape(identifier)}(?![\d])"));
    }

    public static string? LeadingClauseNumber(string? documentIdentifier)
    {
        var match = Regex.Match(documentIdentifier ?? string.Empty, @"^(\d+)\.");

        return match.Success ? match.Groups[1].Value : null;
    }
}
