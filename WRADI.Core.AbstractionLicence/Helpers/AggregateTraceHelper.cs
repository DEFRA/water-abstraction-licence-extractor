using System.Text;
using WALE.ProcessFile.Core.Helpers;

namespace WRADI.Core.AbstractionLicence.Helpers;

/// Prints one licence's vocabulary, per-clause binding and promotion inputs in a single run, so
/// the stage a wrong answer started at does not have to be guessed one at a time.
///
/// Set WRADI_TRACE_LICENCE to a licence number, with or without separators, or to "*" for
/// every licence, which answers a question about the corpus rather than one document:
///     WRADI_TRACE_LICENCE=2/27/18/055 dotnet test ...
public static class AggregateTraceHelper
{
    private const string Variable = "WRADI_TRACE_LICENCE";

    private static readonly string? Wanted =
        Strip(Environment.GetEnvironmentVariable(Variable));

    private static readonly bool All = Environment.GetEnvironmentVariable(Variable) == "*";

    public static bool IsEnabledFor(string? licenceNumber) =>
        All || (Wanted is { Length: > 0 } && Strip(licenceNumber) == Wanted);

    public static void Vocabulary(
        string? licenceNumber,
        IEnumerable<(string? Id, string? Name)> points,
        IEnumerable<(string? Id, string? Description)> purposes)
    {
        if (!IsEnabledFor(licenceNumber))
        {
            return;
        }

        Write(licenceNumber, "points  ", points.Select(p => $"{p.Id ?? "-"}~{p.Name ?? "-"}"));
        Write(licenceNumber, "purposes", purposes.Select(p => $"{p.Id ?? "-"}~{p.Description ?? "-"}"));
    }

    /// As the converter sees it, before promotion can change the answer.
    public static void Clause(
        string? licenceNumber,
        string? lines,
        IEnumerable<string?> boundPoints,
        IEnumerable<string?> boundPurposes,
        int allPoints,
        int allPurposes,
        bool textSuggestsAggregate,
        bool isAggregate)
    {
        if (!IsEnabledFor(licenceNumber))
        {
            return;
        }

        var line = new StringBuilder()
            .Append("clause  [").Append(Trim(lines, 200)).Append(']')
            .Append(" pts=[").Append(string.Join(",", boundPoints)).Append(']')
            .Append(" purp=[").Append(string.Join(",", boundPurposes)).Append(']')
            .Append(" of ").Append(allPoints).Append('/').Append(allPurposes)
            .Append(" saysAggregate=").Append(textSuggestsAggregate)
            .Append(" aggregate=").Append(isAggregate);

        Write(licenceNumber, line.ToString());
    }

    public static void Cutoff(
        string? licenceNumber,
        string? documentIdentifier,
        string? span,
        (int Page, int Line)? windowEnd,
        IEnumerable<(int Page, int Line, string? Text, bool InWindow)> dateOnly,
        string? chosen)
    {
        if (!IsEnabledFor(licenceNumber))
        {
            return;
        }

        var candidates = dateOnly
            .Select(d => $"{(d.InWindow ? '+' : '-')}p{d.Page}l{d.Line}~{Trim(d.Text, 60)}")
            .ToList();

        var line = new StringBuilder()
            .Append("cutoff  ").Append(documentIdentifier ?? "-")
            .Append(" span=").Append(span ?? "-")
            .Append(" windowEnd=")
            .Append(windowEnd == null ? "(none)" : $"p{windowEnd.Value.Page}l{windowEnd.Value.Line}")
            .Append(" dateOnly=[").Append(string.Join(" ", candidates)).Append(']')
            .Append(" -> ").Append(chosen ?? "(null)");

        Write(licenceNumber, line.ToString());
    }

    /// A clause naming nothing counts as covering everything, so the lowest named count is the
    /// threshold - one clause binding a point it should not moves the answer for every other.
    public static void Promotion(
        string? licenceNumber,
        int lowestPoints,
        int lowestPurposes,
        string? limitsCondition,
        IEnumerable<(string? Id, int NamedPoints, int NamedPurposes, bool Promoted)> candidates)
    {
        if (!IsEnabledFor(licenceNumber))
        {
            return;
        }

        Write(
            licenceNumber,
            $"promote lowestPoints={lowestPoints} lowestPurposes={lowestPurposes} "
            + $"limitsCondition={limitsCondition ?? "(none - guard inactive)"}");

        foreach (var candidate in candidates)
        {
            Write(
                licenceNumber,
                $"promote   {candidate.Id ?? "-"} named {candidate.NamedPoints} point(s) "
                + $"{candidate.NamedPurposes} purpose(s) -> promoted={candidate.Promoted}");
        }
    }

    /// Several paths seed limitPurposes, so a purpose the matchers never bound can still be on
    /// the clause.
    public static void PurposeSeed(string? licenceNumber, string stage, IEnumerable<string?> purposeIds)
    {
        if (!IsEnabledFor(licenceNumber))
        {
            return;
        }

        Write(licenceNumber, $"seed    {stage} [{string.Join(",", purposeIds)}]");
    }

    /// Several matchers can fire for one purpose and the binding is their union, so a wrong
    /// binding cannot be attributed without naming them.
    public static void PurposeMatch(
        string? licenceNumber,
        string? purposeId,
        params (string Route, bool Hit)[] routes)
    {
        if (!IsEnabledFor(licenceNumber))
        {
            return;
        }

        var hits = routes.Where(route => route.Hit).Select(route => route.Route).ToList();

        if (hits.Count > 0)
        {
            Write(licenceNumber, $"match   {purposeId ?? "-"} via {string.Join(" + ", hits)}");
        }
    }

    /// With the values, because a wrong aggregate is not always a wrong count: a limit belonging to
    /// an individual condition can end up inside the aggregate's own figures.
    public static void Result(
        string? licenceNumber,
        IEnumerable<(string? Id, string? Kind, IEnumerable<string> Limits, string? Period)> aggregates)
    {
        if (!IsEnabledFor(licenceNumber))
        {
            return;
        }

        foreach (var aggregate in aggregates)
        {
            Write(
                licenceNumber,
                $"result  {aggregate.Id ?? "-"} {aggregate.Kind} "
                + $"[{string.Join(", ", aggregate.Limits)}] period={aggregate.Period ?? "-"}");
        }
    }

    private static void Write(string? licenceNumber, string label, IEnumerable<string> values) =>
        Write(licenceNumber, $"{label} {string.Join(" | ", values)}");

    private static void Write(string? licenceNumber, string message) =>
        ConsoleHelper.WriteLine($"TRACE {licenceNumber} {message}");

    private static string Trim(string? value, int length)
    {
        value = (value ?? "?").Replace('\n', ' ').Replace('\r', ' ');

        return value.Length <= length ? value : value[..length];
    }

    private static string? Strip(string? licenceNumber) =>
        licenceNumber is null
            ? null
            : new string(licenceNumber.Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();
}
