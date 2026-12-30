using System.Text.RegularExpressions;

namespace WRADI.Core.AbstractionLicence.Helpers;

/// A purpose's text runs to whatever is typeset beside or below it. Clauses are matched against
/// the description, so foreign text binds the wrong clauses and the extra binding promotes them;
/// it is also stored and shown in the portal, so a verifier is asked to confirm it.
public static partial class PurposeDescriptionHelper
{
    private static readonly Regex[] LeadingHeadings = [PeriodHeadingRegex(), PointHeadingRegex()];

    private static readonly Regex[] TrailingText = [LicenceSerialNumberRegex(), PageNumberRegex(), SectionHeadingRegex()];

    /// Anchored at the start, and a date is required: a purpose legitimately opens with "From the
    /// reaches of the river", so "From" alone is not a heading.
    [GeneratedRegex(@"^(?:from|up to and including|until)\b[^.]*?\b(?:19|20)\d{2}\b\s*:?\s*", RegexOptions.IgnoreCase)]
    private static partial Regex PeriodHeadingRegex();

    /// The lookahead is case-sensitive on purpose: under IgnoreCase it matches the
    /// lower-case word after the condition numbers and ends the prefix early.
    [GeneratedRegex(@"^(?:for|from)\s+(?:the\s+)?(?:points?\s+of\s+abstraction|abstraction\s+points?)"
        + @"(?:\s+specified\s+in\s+conditions?)?\s+'?[\dA-Z][\d.\s,'A-Za-z]*?\s*:?\s*(?=(?-i:[A-Z]))", RegexOptions.IgnoreCase)]
    private static partial Regex PointHeadingRegex();

    [GeneratedRegex(@"\s*licence serial no\b.*$", RegexOptions.IgnoreCase)]
    private static partial Regex LicenceSerialNumberRegex();

    [GeneratedRegex(@"\s*page\s+\d+\s+of\s+\d+\b.*$", RegexOptions.IgnoreCase)]
    private static partial Regex PageNumberRegex();

    /// A lettered or numbered section heading, upper case in the templates seen so far.
    [GeneratedRegex(@"\s+(?:[A-Z]\.\s+)?(?:PERIOD\(|PERIODS? DURING|MEANS OF|SCHEDULE OF|PURPOSES? OF"
        + @"|POINTS? OF|SOURCE OF|MAXIMUM QUANTITY|LAND ON WHICH).*$")]
    private static partial Regex SectionHeadingRegex();

    public static string WithoutForeignText(string? description)
    {
        var text = (description ?? string.Empty).Trim();

        foreach (var heading in LeadingHeadings)
        {
            text = heading.Replace(text, string.Empty, 1);
        }

        foreach (var trailing in TrailingText)
        {
            text = trailing.Replace(text, string.Empty, 1);
        }

        text = text.Trim();

        // A description that is foreign text throughout is a different fault, so keep it.
        return text.Length == 0 ? (description ?? string.Empty).Trim() : text;
    }
}
