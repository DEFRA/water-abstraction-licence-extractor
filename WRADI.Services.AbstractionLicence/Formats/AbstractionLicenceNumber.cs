using System.Text.RegularExpressions;
using WALE.ProcessFile.Core.Enums;
using WALE.ProcessFile.Core.Helpers;
using WALE.ProcessFile.Core.Interfaces;
using WALE.ProcessFile.Core.Models;
using WALE.ProcessFile.Core.Models.Nald;
using WRADI.Core.AbstractionLicence.Interfaces;
using WRADI.Core.AbstractionLicence.Models;
using WRADI.DocumentType.AbstractionLicence.Models;

namespace WRADI.DocumentType.AbstractionLicence.Formats;

public partial class AbstractionLicenceNumber(
    List<NaldLicence> licences,
    Dictionary<string, NaldLicenceNumberHistory> licenceHistory) : ILicenceNumberService
{
    private readonly Dictionary<string, List<LicenceIndexEntry>> _licenceIndex =
        BuildIndex(licences ?? throw new ArgumentNullException());

    private readonly Dictionary<string, NaldLicenceNumberHistory> _licenceHistory = licenceHistory
        ?? throw new ArgumentNullException();

    public static readonly string NaldLicenceNumberKey = "NaldLicenceNumber";
    public static readonly string NaldLicenceTypeKey = "NaldLicenceType";
    
    private Dictionary<string, List<LicenceIndexEntry>> GetLicenceIndex() => _licenceIndex;

    private static Dictionary<string, List<LicenceIndexEntry>> BuildIndex(List<NaldLicence> licences)
    {
        var index = new Dictionary<string, List<LicenceIndexEntry>>(licences.Count);

        foreach (var licence in licences)
        {
            var normalizedKey = NormalizeLicenceNumber(licence.LicenceNumber);

            var entry = new LicenceIndexEntry
            {
                NaldLicence = licence
            };

            if (!index.TryGetValue(normalizedKey, out var entries))
            {
                entries = [];
                index[normalizedKey] = entries;
            }

            entries.Add(entry);
        }

        return index;
    }

    public static string NormalizeLicenceNumber(string licenceNumber)
    {
        var buffer = licenceNumber.Length <= 256
            ? stackalloc char[licenceNumber.Length]
            : new char[licenceNumber.Length];

        var length = 0;

        foreach (var character in licenceNumber)
        {
            if (char.IsLetterOrDigit(character) && character != '0')
            {
                buffer[length++] = character;
            }
        }

        return new string(buffer[..length]);
    }

    public static List<string> ExtractSegments(string licenceNumber)
    {
        // Identify all separator characters (non-alphanumeric)
        var allSeparators = licenceNumber.Where(c => !char.IsLetterOrDigit(c)).Distinct().ToList();

        // If there are dots AND other separators, split on anything that is not alphanumeric or a dot,
        // otherwise just split on non-alphanumerics - to support correct segmentation of "1.2.3.4" vs. "1/2/3.1/4"
        var regex = allSeparators.Contains('.') && allSeparators.Count > 1
            ? NonAlphanumericOrDotRegex()
            : NonAlphanumericRegex();

        return regex
            .Split(licenceNumber)
            .Where(s => !string.IsNullOrEmpty(s))
            .Select(s => s.TrimStart('0').Replace(".", string.Empty))
            .ToList();
    }

    [GeneratedRegex("[^a-zA-Z0-9.]+")]
    private static partial Regex NonAlphanumericOrDotRegex();

    [GeneratedRegex("[^a-zA-Z0-9]+")]
    private static partial Regex NonAlphanumericRegex();

    // AA/123, AA/123/123, AA/123/123/123, 'AA 123 123 123' or AA.123.123.123 (and some other variations of this)
    public const string YorkshireRegexPatten =
        @"\b[0-9A-Z*&/.]{1,15}/([0-9]{2}|[0-9]/)[0-9A-Z*&/.]{1,15}\b|\b[0-9A-Z*&]{1,15}\.[0-9A-Z*&]{1,15}\.[0-9A-Z*&]{1,15}|(?<=\b)[0-9]{1,15}[ /][0-9ABRSG ]{2,15}[0-9]\b(?! cubic)(?! litre)(?! million)(?! mega)";

    (bool Success, List<DocumentLine> MatchedLines)
        ILicenceNumberServiceCore.AnyIsLicenceNumber(
            IEnumerable<DocumentLine?> lines,
            LabelToMatch label,
            bool isOcr,
            Dictionary<string, object?> additionalInformationStore)
    {
        var matchedLines = new List<DocumentLine>();

        // Flatten and validate columns
        var columnsToProcess = lines
            .Where(l => l != null)
            .SelectMany(l => l!.Columns.Select(c => (Line: l, Column: c)))
            .Where(col => IsValidColumnForProcessing(col.Column, isOcr));

        // Flatten and validate sublines
        var subLinesToProcess = columnsToProcess
            .SelectMany(col => GetSubLines(col.Column.Text).Select(subLine => (col.Line, col.Column, subLine)))
            .Where(subLine => IsValidSubLine(subLine.subLine, subLine.Column.Text));

        var licenceIndex = GetLicenceIndex();

        foreach (var (line, _, subLine) in subLinesToProcess)
        {
            var licenceNumberCandidates = LicenceNumbersRegex().Matches(subLine);

            if (licenceNumberCandidates.Count == 0)
            {
                continue;
            }

            foreach (Match match in licenceNumberCandidates)
            {
                var candidateText = match.Value;
                var normalizedCandidate = NormalizeLicenceNumber(candidateText);

                if (!licenceIndex.TryGetValue(normalizedCandidate, out var entries))
                {
                    const string licenceNumberCandidatesNotInNaldKey = "LicenceNumberCandidatesNotInNald";
                    var notPresentInNaldList = new HashSet<string>();
                    
                    if (additionalInformationStore.TryGetValue(licenceNumberCandidatesNotInNaldKey, out var listObject))
                    {
                        notPresentInNaldList = (HashSet<string>)listObject!;
                    }

                    // Adding to a hashset never throws exception, even if it exists
                    if (notPresentInNaldList.Add(candidateText))
                    {
                        additionalInformationStore[licenceNumberCandidatesNotInNaldKey] = notPresentInNaldList;   
                    }
                    
                    continue;
                }

                var candidateSegments = ExtractSegments(candidateText);
                var matchedEntries = new List<LicenceIndexEntry>();
                
                foreach (var entry in entries)
                {
                    if (!AllChecksMatch(candidateSegments, candidateText, entry))
                    {
                        continue;
                    }
                    
                    matchedEntries.Add(entry);
                }

                if (matchedEntries.Count == 0)
                {
                    continue;
                }

                var bestMatch = matchedEntries
                    .OrderByDescending(entry => entry.NaldLicence.LicenceNumber == candidateText)
                    .First();
                
                var existingColumn = line.Columns.FirstOrDefault();
                var candidateTextColumn = new DocumentLineColumn(DocumentLineColumn.TextToWords(
                    candidateText,
                    existingColumn?.OcrConfidence,
                    existingColumn?.Words.FirstOrDefault()?.Coordinates));
                
                // Passed all checks so add a clone of the line containing the matched NALD licence number
                var matchedLine = line.Clone([candidateTextColumn]);
                matchedLine.AdditionalData ??= new Dictionary<string, object>();
                matchedLine.AdditionalData.Add(NaldLicenceNumberKey, bestMatch.NaldLicence.LicenceNumber);
                matchedLine.AdditionalData.Add(NaldLicenceTypeKey, bestMatch.NaldLicence.Type.ToString());

                matchedLines.Add(matchedLine);

                // Exit early if we're looking for a single instance match
                if (label.MultipleMatchBehaviour is MultipleMatchBehaviour.FindSingleInstanceOfLabelWithASingleValue)
                {
                    return (true, matchedLines);
                }
            }
        }

        var returnMatchedLines = matchedLines
            .GroupBy(matchedLine => new
            {
                matchedLine.Text,
                matchedLine.PageNumber,
                matchedLine.LineNumber
            })
            .Select(grp => grp.First())
            .ToList();
        
        return (matchedLines.Count > 0, returnMatchedLines);
    }

    public (bool HasSuccessor, List<NaldLicenceNumberHistory> History) AnyNewerLicenceNumber(
        string? licenceNumber)
    {
        var item = _licenceHistory.GetValueOrDefault(licenceNumber!.ToLower());
        var hasSuccessor = item?.FollowOnLicenceNumbers.Count > 0;

        var history = new List<NaldLicenceNumberHistory>();

        const int maxHistoryCount = 10;
        var loopIndex = 0;
        
        while (item?.FollowOnLicenceNumbers.Count > 0 && loopIndex++ < maxHistoryCount)
        {
            history.Add(item);
            item = _licenceHistory.GetValueOrDefault(item.FollowOnLicenceNumbers[0].ToLower());
            
            if (history.Any(historyItem =>
                historyItem.LicenceNumber?.Equals(item?.LicenceNumber, StringComparison.OrdinalIgnoreCase) == true))
            {
                ConsoleHelper.WriteLine(
                    $"WARNING - {nameof(AbstractionLicenceNumber)} - {licenceNumber} has a recursive loop in its history (detection f1)");
                
                break;
            }
        }
        
        if (loopIndex >= maxHistoryCount - 1)
        {
            ConsoleHelper.WriteLine(
                $"WARNING - {nameof(AbstractionLicenceNumber)} - {licenceNumber} has a recursive loop in its history (detection f2)");
        }
        
        return (hasSuccessor, history);
    }

    public (bool HasPredecessor, List<NaldLicenceNumberHistory> History) AnyOlderLicenceNumber(string? licenceNumber)
    {
        var item = _licenceHistory.GetValueOrDefault(licenceNumber!.ToLower());
        var hasPredecessor = item?.PrecedingLicenceNumbers.Count > 0;

        var history = new List<NaldLicenceNumberHistory>();
        
        const int maxHistoryCount = 10;
        var loopIndex = 0;

        while (item?.PrecedingLicenceNumbers.Count > 0 && loopIndex++ < maxHistoryCount)
        {
            history.Add(item);
            item = _licenceHistory.GetValueOrDefault(item.PrecedingLicenceNumbers[0].ToLower());

            if (history.Any(historyItem =>
                historyItem.LicenceNumber?.Equals(item?.LicenceNumber, StringComparison.OrdinalIgnoreCase) == true))
            {
                ConsoleHelper.WriteLine(
                    $"WARNING - {nameof(AbstractionLicenceNumber)} - {licenceNumber} has a recursive loop in its history (detection p1)");
            }
        }

        if (loopIndex >= maxHistoryCount - 1)
        {
            ConsoleHelper.WriteLine(
                $"WARNING - {nameof(AbstractionLicenceNumber)} - {licenceNumber} has a recursive loop in its history (detection p2)");            
        }
        
        return (hasPredecessor, history);
    }

    public List<NaldLicence> GetNaldLicences(string licenceNumber)
    {
        var normalized = NormalizeLicenceNumber(licenceNumber);

        var index = GetLicenceIndex();
        if (!index.TryGetValue(normalized, out var entries))
        {
            return [];
        }

        var segments = ExtractSegments(licenceNumber);
        
        return entries
            .Where(entry => AllChecksMatch(segments, licenceNumber, entry))
            .Select(entry => entry.NaldLicence)
            .ToList();
    }

    public List<NaldLicence> ExtractNaldLicences(string? sourceText)
    {
        if (string.IsNullOrEmpty(sourceText) || !sourceText.Any(char.IsDigit))
        {
            return [];
        }

        var subLines = GetSubLines(sourceText)
            .Where(subLine => IsValidSubLine(subLine, sourceText));

        var resultList = new List<NaldLicence>();
        var licenceIndex = GetLicenceIndex();

        foreach (var subLine in subLines)
        {
            var licenceNumberCandidates = LicenceNumbersRegex().Matches(subLine);
            
            if (licenceNumberCandidates.Count == 0)
            {
                continue;
            }

            foreach (Match match in licenceNumberCandidates)
            {
                var candidateText = match.Value;
                var normalizedCandidate = NormalizeLicenceNumber(candidateText);

                if (!licenceIndex.TryGetValue(normalizedCandidate, out var entries))
                {
                    continue;
                }

                var candidateSegments = ExtractSegments(candidateText);

                var matchedEntries = entries
                    .Where(entry => AllChecksMatch(candidateSegments, candidateText, entry))
                    .Select(entry => entry.NaldLicence)
                    .ToList();
                
                if (matchedEntries.Count == 0)
                {
                    continue;
                }
                
                var bestMatch = matchedEntries
                    .OrderByDescending(entry => candidateText.Contains(
                        entry.LicenceNumber,
                        StringComparison.InvariantCultureIgnoreCase))
                    .First();
                
                resultList.Add(bestMatch);
            }
        }

        return resultList
            .DistinctBy(l => new { l.LicenceNumber, l.RegionCode })
            .ToList();
    }

    private static bool AnySourceNumberSectionHasMoreZeroes(string sourceLinkedLicenceNumber, string naldLinkedLicenceNumber)
    {
        sourceLinkedLicenceNumber = sourceLinkedLicenceNumber
            .Replace(" ", "/")
            .Replace(".", "/");
        
        naldLinkedLicenceNumber = naldLinkedLicenceNumber
            .Replace(" ", "/")
            .Replace(".", "/");

        var sourceSegments = sourceLinkedLicenceNumber.Split('/');
        var naldSegments = naldLinkedLicenceNumber.Split('/');

        if (naldSegments.Length == 1)
        {
            return false;
        }
        
        var index = 0;
        
        foreach (var sourceSegment in sourceSegments)
        {
            if (string.IsNullOrWhiteSpace(sourceSegment))
            {
                continue;
            }
            
            var naldSegment = naldSegments.Length > index ? naldSegments[index++] : null;

            var sourceSegmentZeroCount = sourceSegment.Count(c => c == '0');
            var naldSegmentZeroCount = naldSegment?.Count(c => c == '0') ?? 0;

            if (sourceSegmentZeroCount > naldSegmentZeroCount)
            {
                return true;
            }
        }
        
        return false;
    }
    
    private static bool NumberOfSectionsMatch(
        string sourceLinkedLicenceNumber,
        string naldLinkedLicenceNumber,
        out int? sourceLength,
        out int? naldLength,
        out bool separatorDropped)
    {
        sourceLength = null;
        naldLength = null;
        separatorDropped = false;
        
        var sourceSeperator = sourceLinkedLicenceNumber.Contains('/') ? '/' : '.';
        
        if (!sourceLinkedLicenceNumber.Contains(sourceSeperator))
        {
            return true;
        }
        
        var naldSeperator = naldLinkedLicenceNumber.Contains('/') ? '/' : '.';
        
        if (!naldLinkedLicenceNumber.Contains(naldSeperator))
        {
            return true;
        }
        
        var sourceParts =  sourceLinkedLicenceNumber.Split(sourceSeperator);
        sourceLength = sourceParts.Length;
        
        var naldParts = naldLinkedLicenceNumber.Split(naldSeperator);
        naldLength = naldParts.Length;

        if (naldParts.Length == 1)
        {
            return true;
        }
        
        var countsMatch = sourceParts.Count(c => !string.IsNullOrEmpty(c))
            == naldParts.Count(c => !string.IsNullOrEmpty(c));

        if (!countsMatch)
        {
            separatorDropped = IsSameNumberWithASeparatorDropped(sourceParts, naldParts);
            return separatorDropped;
        }

        return true;
    }

    /// 2/27/22/265 condition 6.2 names its co-licence "NE/0270022/043", a slash short of
    /// NE/027/0022/043, and lost the clause over it. Kept this tight on purpose: these guards
    /// are what stop a near-miss binding to the wrong NALD licence.
    private static bool IsSameNumberWithASeparatorDropped(string[] sourceParts, string[] naldParts)
    {
        var source = sourceParts.Where(p => !string.IsNullOrEmpty(p)).ToList();
        var nald = naldParts.Where(p => !string.IsNullOrEmpty(p)).ToList();

        if (source.Count >= nald.Count)
        {
            return false;
        }

        if (!string.Concat(source).Equals(string.Concat(nald), StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var naldIndex = 0;

        foreach (var sourceSection in source)
        {
            var joined = string.Empty;

            while (naldIndex < nald.Count && joined.Length < sourceSection.Length)
            {
                joined += nald[naldIndex];
                naldIndex++;
            }

            if (!joined.Equals(sourceSection, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }

        return naldIndex == nald.Count;
    }

    private static bool AllChecksMatch(List<string> candidateSegments, string candidateText, LicenceIndexEntry entry)
    {
        if (!SegmentsMatch(candidateSegments, entry.Segments))
        {
            return false;
        }

        if (!NumberOfSectionsMatch(
            candidateText,
            entry.NaldLicence.LicenceNumber,
            out var sourceLength,
            out var naldLength,
            out var separatorDropped))
        {
            return false;
        }

        // A merged section holds both sections' zeroes, which this misreads as extra ones - and
        // it has nothing left to catch, the digits having been proved identical in order.
        if (!separatorDropped
            && AnySourceNumberSectionHasMoreZeroes(candidateText, entry.NaldLicence.LicenceNumber))
        {
            return false;
        }

        var bothLong = sourceLength >= 4 && naldLength >= 4;
        
        if (!bothLong && DifferentPrimarySeperator(candidateText, entry.NaldLicence.LicenceNumber))
        {
            return false;
        }

        return true;
    }

    private static bool DifferentPrimarySeperator(string text1, string text2)
    {
        var text1MostCommonSeperator = new List<(char?, double)>
            {
                ('/', text1.Count(c => c == '/')),
                ('.', text1.Count(c => c == '.')),
                (' ', text1.Count(c => c == ' ')),
                (null, 0.5)
            }
            .OrderByDescending(t => t.Item2)
            .First()
            .Item1;
        
        var text2MostCommonSeperator = new List<(char?, double)>
            {
                ('/', text2.Count(c => c == '/')),
                ('.', text2.Count(c => c == '.')),
                (' ', text2.Count(c => c == ' ')),
                (null, 0.5)
            }
            .OrderByDescending(t => t.Item2)
            .First()
            .Item1;
        
        return
            text1MostCommonSeperator != null
            && text2MostCommonSeperator != null
            && text1MostCommonSeperator != text2MostCommonSeperator;
    }
    
    public static bool SegmentsMatch(
        List<string> segments1,
        List<string> segments2)
    {
        var segments1String = string.Join("/", segments1);
        var segments2String = string.Join("/", segments2);

        if (segments1String == segments2String)
        {
            return true;
        }

        var segments1Index = 0;
        var segments2Index = 0;

        while (segments1Index < segments1String.Length
            && segments2Index < segments2String.Length)
        {
            var segment1Char = segments1String[segments1Index];
            var segment2Char = segments2String[segments2Index];

            // If both characters match, advance both iterators
            if (segment1Char == segment2Char)
            {
                segments1Index++;
                segments2Index++;
                
                continue;
            }

            // Handle segment break in s1: s2 can have zeroes or continue with next character
            if (segment1Char == '/')
            {
                if (segment2Char == '0')
                {
                    segments2Index++;
                }
                else
                {
                    segments1Index++;
                }

                continue;
            }

            // Handle segment break in s2: s1 can have zeroes or continue with next character
            if (segment2Char == '/')
            {
                if (segment1Char == '0')
                {
                    segments1Index++;
                }
                else
                {
                    segments2Index++;
                }

                continue;
            }

            // Characters don't match and no special rules apply
            return false;
        }

        // Both strings should be fully consumed
        return segments1Index == segments1String.Length && segments2Index == segments2String.Length;
    }

    private static bool IsValidColumnForProcessing(DocumentLineColumn column, bool isOcr) =>
        !string.IsNullOrEmpty(column.Text)
        && column.Text.Any(char.IsDigit)
        && !DataHelper.IsCorruptedLine(column.Text, isOcr);

    private static bool IsValidSubLine(string subLine, string fullText) =>
        subLine.Length >= 4
        && (subLine.Contains(' ')
            || fullText.Contains('/')
            || fullText.Contains('.'));

    private static string[] GetSubLines(string text)
    {
        const string splitChar = ",";

        text = text
            .Replace(". ", $"{splitChar} ")
            .Replace(" and", splitChar)
            .Replace(" for", splitChar)
            .Replace(" shall", splitChar)
            .Replace(" under", splitChar)
            .Replace(" from", splitChar)
            .Replace(" (", splitChar);

        text = SlashSpaceDigitRegex()
            .Replace(text, "/");

        var subLines = text.Split(splitChar);
        return subLines;
    }

    [GeneratedRegex(YorkshireRegexPatten)]
    public static partial Regex LicenceNumbersRegex();

    [GeneratedRegex(@"/ (?=\d)")]
    private static partial Regex SlashSpaceDigitRegex();
}