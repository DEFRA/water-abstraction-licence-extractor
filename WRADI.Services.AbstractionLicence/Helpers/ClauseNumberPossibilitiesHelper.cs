using WALE.ProcessFile.Core.Models;

namespace WRADI.DocumentType.AbstractionLicence.Helpers;

public static class ClauseNumberPossibilitiesHelper
{
    public const int MaximumLimitClause = 20;
    public const int MaximumLimitSubClause = 5;

    public static List<TextToMatch> ForPoints()
    {
        var candidates = new List<string>();

        for (var point = 1; point <= MaximumLimitClause; point++)
        {
            candidates.Add($"2.{point}");
            candidates.Add($"2. {point}");

            for (var sub = 1; sub <= MaximumLimitSubClause; sub++)
            {
                candidates.Add($"2.{point}.{sub}");
            }
        }

        return Ordered(candidates, plainFormsFirst: true)
            .Select(c => new TextToMatch(c))
            .ToList();
    }

    // Known gap: purposes order on length alone. Fixing it moves purpose matching for every
    // licence, so it wants its own measurement.
    public static List<TextToMatch> ForPurposes(int from)
    {
        var candidates = new List<string>();

        for (var purpose = from; purpose <= MaximumLimitClause; purpose++)
        {
            candidates.Add($"4.{purpose}");
            candidates.Add($"4. {purpose}");
        }

        return Ordered(candidates, plainFormsFirst: false)
            .Select(c => new TextToMatch(c))
            .ToList();
    }

    public static List<TextToMatch> ForDocumentIdentifier(int prefix)
    {
        var candidates = new List<string>();

        for (var clause = 1; clause <= MaximumLimitClause; clause++)
        {
            candidates.Add($"{prefix}.{clause}");

            for (var sub = 1; sub <= MaximumLimitSubClause; sub++)
            {
                candidates.Add($"{prefix}.{clause}.{sub}");
            }
        }

        return Ordered(candidates, plainFormsFirst: false)
            .Select(c => new TextToMatch(c) { LineMustStartWith = true })
            .Concat(Enumerable.Range(1, 9)
                .Select(n => new TextToMatch($"{n}. ") { LineMustStartWith = true }))
            .ToList();
    }

    // Longest first, or "4.10" is taken for "4.1" - but then "2. 2" outranks "2.2" and matches a
    // section's own number against the start of the next clause, hence plainFormsFirst.
    private static IEnumerable<string> Ordered(List<string> candidates, bool plainFormsFirst)
    {
        return candidates
            .OrderBy(c => plainFormsFirst && c.Contains(". ", StringComparison.Ordinal) ? 1 : 0)
            .ThenByDescending(c => c.Length)
            .ThenByDescending(c => c, StringComparer.Ordinal);
    }
}
