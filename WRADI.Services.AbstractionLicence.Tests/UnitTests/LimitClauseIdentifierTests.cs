using WALE.ProcessFile.Core.Models;
using WRADI.DocumentType.AbstractionLicence.Configuration;

namespace WRADI.Services.AbstractionLicence.Tests.UnitTests;

public class LimitClauseIdentifierTests
{
    private static IEnumerable<LabelToMatch> Flatten(IEnumerable<LabelToMatch> labels)
    {
        foreach (var label in labels)
        {
            yield return label;

            if (label.SubLabels == null) continue;

            foreach (var sub in Flatten(label.SubLabels)) yield return sub;
        }
    }

    private static List<IReadOnlyList<TextToMatch>> IdentifierPossibilities() =>
        AbstractionLicenceLabelConfiguration.GetLabels()
            .SelectMany(g => Flatten(g.Labels))
            .Where(l => l.Name == "DocumentIdentifier" && l.Possibilities is { Count: > 0 })
            .Select(l => l.Possibilities!)
            .ToList();

    private static IReadOnlyList<TextToMatch> SixPrefixed() =>
        IdentifierPossibilities().First(p => p.Any(t => t.Text == "6.1"));

    [Fact]
    public void TheListIsGeneratedForAtLeastOneLimitLabel() =>
        Assert.NotEmpty(IdentifierPossibilities());

    [Fact]
    public void ClauseNumbersReachTwelve() =>
        Assert.Contains(SixPrefixed(), t => t.Text == "6.12");

    [Fact]
    public void SubClausesAreGenerated() =>
        Assert.Contains(SixPrefixed(), t => t.Text == "6.3.2");

    [Fact]
    public void LongerClauseNumbersComeFirst_SoSixTwelveIsNotSwallowedBySixOne()
    {
        var texts = SixPrefixed().Select(t => t.Text).ToList();

        Assert.True(texts.IndexOf("6.12") < texts.IndexOf("6.1"));
        Assert.True(texts.IndexOf("6.3.2") < texts.IndexOf("6.3"));
    }

    [Fact]
    public void TheBareSingleDigitFallbackComesAfterEveryPrefixedClause()
    {
        var texts = SixPrefixed().Select(t => t.Text).ToList();

        var lastNumberedClause = texts.FindLastIndex(
            t => t.StartsWith("6.") && t.Length > 2 && char.IsDigit(t[2]));

        Assert.True(texts.IndexOf("1. ") > lastNumberedClause);
    }

    [Fact]
    public void EveryCandidateMustStartItsLine() =>
        Assert.All(SixPrefixed(), t => Assert.True(t.LineMustStartWith));
}
