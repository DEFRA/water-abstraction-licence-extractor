using WALE.ProcessFile.Core.Configuration;
using WALE.ProcessFile.Core.Constants;
using WALE.ProcessFile.Core.Enums;
using WALE.ProcessFile.Core.Helpers;
using WALE.ProcessFile.Core.Interfaces;
using WALE.ProcessFile.Core.Models;
using WALE.ProcessFile.Services.Formats;
using WALE.ProcessFile.Services.Methods;
using WALE.ProcessFile.Services.Models;
using WALE.ProcessFile.Services.Services;

namespace WALE.ProcessFile.Services.Helpers;

public static class FindLabelGroupMatchesHelper
{
    public static readonly string BeforeLabel = "BeforeLabel";
    
    public static async Task<IReadOnlyList<LabelGroupResult>> FindLabelGroupMatchesInTablesAsync(
        IReadOnlyList<DocumentTable> tables,
        IReadOnlyList<LabelToMatch> labels,
        bool isOcr,
        string? serviceName,
        string labelGroupName,
        IReadOnlyList<LabelGroupResult> siblingMatches,
        List<string> previouslyParsedPaths,
        int regionCode,
        int processRunId,
        LookupConfiguration lookupConfiguration,
        PdfDataExtractorService pdfDataExtractorService,
        IDocumentLineService? documentLineService,
        Dictionary<string, object?> additionalInformationStore,
        IReadOnlyDictionary<string, (double Left, double Top)>? labelPositionIndex = null)
    {
        var returnList = new List<LabelGroupResult>();
        
        foreach (var table in tables)
        {
            foreach (var cell in table.Cells)
            {
                var cellContent = cell.Content!;
                var cellLines = cellContent
                    .Replace("\r\n", "\n")
                    .Replace("\r", "\n")
                    .Split('\n');

                var psuedoLines = new List<DocumentLineWrapped>();
                var cellLineIndex = 0;
                
                foreach (var cellLine in cellLines)
                {
                    // Every word shares the cell's rectangle: cell content is text and carries no
                    // per-word geometry, so the region is cell-sized rather than word-tight.
                    var cellCoordinates = cell.ToCoordinates();

                    var words = cellLine
                        .Trim()
                        .Split(' ')
                        .Select(w => new DocumentLineWord(
                            w,
                            null,
                            cellCoordinates ?? DocumentLineWordCoordinates.NotKnown(),
                            null))
                        .ToList();

                    var psuedoLine = new DocumentLine
                    {
                        PageNumber = table.PageNumber,
                        Columns = [new DocumentLineColumn(words)]
                    };
                    
                    psuedoLines.Add(new DocumentLineWrapped
                    {
                        Line = psuedoLine,
                        Index = cellLineIndex++
                    });
                }

                foreach (var psuedoLineWrapped in psuedoLines)
                {
                    foreach (var label in labels.Where(whereLabel => !whereLabel.Completed))
                    {
                        var (continueOut,
                                _,
                                _,
                                returnResults,
                                labelGroupResults)
                            = await FindLabelGroupMatchesInLineAsync(
                                label,
                                psuedoLineWrapped.Line,
                                psuedoLineWrapped.Line,
                                psuedoLineWrapped,
                                psuedoLines,
                                returnList,
                                psuedoLines.Count,
                                psuedoLines.Count,
                                isOcr,
                                serviceName,
                                labelGroupName,
                                lookupConfiguration,
                                siblingMatches,
                                null,
                                null,
                                pdfDataExtractorService,
                                processRunId,
                                regionCode,
                                documentLineService,
                                previouslyParsedPaths,
                                additionalInformationStore,
                                labelPositionIndex);

                        returnList = labelGroupResults;
                        
                        if (continueOut)
                        {
                            continue;
                        }
                        
                        if (returnResults != null)
                        {
                            return returnResults;
                        }
                    }
                }
            }
        }
        
        return returnList;
    }

    public static async Task<IReadOnlyList<LabelGroupResult>> FindLabelGroupMatchesInLinesAsync(
        IReadOnlyList<DocumentLineWrapped> lines,
        IReadOnlyList<LabelToMatch> labels,
        bool isOcr,
        string? serviceName,
        string labelGroupName,
        IReadOnlyList<LabelGroupResult> siblingMatches,
        List<string> previouslyParsedPaths,
        int regionCode,
        int processRunId,
        LookupConfiguration lookupConfiguration,
        PdfDataExtractorService pdfDataExtractorService,
        IDocumentLineService? documentLineService,
        Dictionary<string, object?> additionalInformationStore,
        IReadOnlyDictionary<string, (double Left, double Top)>? labelPositionIndex = null)
    {
        var returnList = new List<LabelGroupResult>();

        var lineCount = -1;
        var totalLineCount = lines.Count;

        foreach (var line in lines)
        {
            var fullLine = line.Line;

            // TODO we should change this to just accept one label
            foreach (var label in labels.Where(whereLabel => !whereLabel.Completed))
            {
                var partialLine = fullLine;
                DocumentLine? previousPartialLine = null;

                IReadOnlyList<DocumentLine>? previousLines = null;
                IReadOnlyList<DocumentLine>? nextLines = null;

                lineCount += 1;

                if (!LineNeedsMatching(label, line, lines, lineCount, totalLineCount))
                {
                    continue;
                }

                while (partialLine?.Columns.Any(c => c.HasText()) == true)
                {
                    if (previousPartialLine != null && previousPartialLine.Text == partialLine.Text)
                    {
                        throw new Exception("Infinite loop detected - coding error");
                    }

                    previousPartialLine = partialLine;

                    var (continueOut,
                            nullOutPartialLine,
                            setPartialLine,
                            returnResults,
                            labelGroupResults)
                        = await FindLabelGroupMatchesInLineAsync(
                            label,
                            fullLine,
                            partialLine,
                            line,
                            lines,
                            returnList,
                            lineCount,
                            totalLineCount,
                            isOcr,
                            serviceName,
                            labelGroupName,
                            lookupConfiguration,
                            siblingMatches,
                            previousLines,
                            nextLines,
                            pdfDataExtractorService,
                            processRunId,
                            regionCode,
                            documentLineService,
                            previouslyParsedPaths,
                            additionalInformationStore,
                            labelPositionIndex);

                    // Matching can change the words on any of the lines, i.e. to take out text the label excludes
                    DocumentLineWrapped.DropTextCache(lines);

                    returnList = labelGroupResults;

                    if (setPartialLine != null)
                    {
                        partialLine = setPartialLine;
                    }
                    
                    if (nullOutPartialLine)
                    {
                        partialLine = null;
                    }
                    
                    if (continueOut)
                    {
                        continue;
                    }

                    if (returnResults != null)
                    {
                        return returnResults;
                    }
                }
            }
        }
        
        var atLeastOneResultFound = returnList.Count > 1;
            
        var allAreSingleLabelMultipleLines = returnList.All(match =>
                match.MatchedLabel?.MultipleMatchBehaviour is
                    MultipleMatchBehaviour.FindSingleInstanceOfLabelWithASingleValueButMultipleLines);

        if (atLeastOneResultFound && allAreSingleLabelMultipleLines)
        {
            var textList = new List<DocumentLine>();

            foreach (var returnListLoop in returnList)
            {
                textList.AddRange(returnListLoop.Text!);
            }

            var returnItem = returnList.First();
                
            return
            [
                new()
                {
                    MatchedLabel = returnItem.MatchedLabel!.Clone(),
                    LabelGroupName = returnItem.LabelGroupName,
                    MatchedPosition = returnItem.MatchedPosition,
                    LabelStartPageNumber = returnItem.LabelStartPageNumber,
                    LabelStartLineNumber = returnItem.LabelStartLineNumber,
                    LabelEndPageNumber = returnItem.LabelEndPageNumber,
                    LabelEndLineNumber = returnItem.LabelEndLineNumber,                    
                    ServiceName = returnItem.ServiceName,
                    Text = textList
                }
            ];
        }
        
        return returnList;
    }

    /// False when FindLabelGroupMatchesInLineAsync would find nothing, as the label isn't on the line. That is nearly
    /// every line for every label, and much cheaper to work out here
    private static bool LineNeedsMatching(
        LabelToMatch label,
        DocumentLineWrapped line,
        IReadOnlyList<DocumentLineWrapped> lines,
        int lineCount,
        int totalLineCount)
    {
        var matchesOnMoreThanLabelText = label.TextToMatch is not { Count: > 0 }
            || label.TextToMatch.Count != label.Text!.Count // Some are SingleLinePerItem
            || label.Format is LinkedLicence.Constant or LinkedLicenceDontInline.Constant;

        return matchesOnMoreThanLabelText
            || LabelMatchingHelper.LineMightContainLabel(
                line.Text,
                label.NextLinesToFetch > 0 ? line.TextWithNextLine(lines) : line.Text,
                label.TextToMatch!,
                label.Position,
                lineCount,
                totalLineCount);
    }

    private static async Task<(
            bool ContinueOut,
            bool NullOutPartialLine,
            DocumentLine? SetPartialLine,
            List<LabelGroupResult>? ReturnResults,
            List<LabelGroupResult> ReturnList)>
        FindLabelGroupMatchesInLineAsync(
            LabelToMatch label,
            DocumentLine? fullLine,
            DocumentLine? partialLine,
            DocumentLineWrapped line,
            IReadOnlyList<DocumentLineWrapped> lines,
            List<LabelGroupResult> returnList,
            int lineCount,
            int totalLineCount,
            bool isOcr,
            string? serviceName,
            string labelGroupName,
            LookupConfiguration lookupConfiguration,
            IReadOnlyList<LabelGroupResult> siblingMatches,
            IReadOnlyList<DocumentLine>? previousLines,
            IReadOnlyList<DocumentLine>? nextLines,
            PdfDataExtractorService pdfDataExtractorService,
            int processRunId,
            int regionCode,
            IDocumentLineService? documentLineService,
            List<string> previouslyParsedPaths,
            Dictionary<string, object?> additionalInformationStore,
            IReadOnlyDictionary<string, (double Left, double Top)>? labelPositionIndex = null)
    {
        var setPartialLine = false;
        
        if (partialLine == null)
        {
            return (false, false, setPartialLine ? partialLine : null, null, returnList);
        }
        
        var textBeforeAtAndAfterLabel = new List<TextAndLabelAndPosition>();
        var continuePartialLoop = false;
        var matchedLabel = label;

        switch (label.Format)
        {
            case LinkedLicenceDontInline.Constant:
                return (true, true, setPartialLine ? partialLine : null, null, returnList);
            case LinkedLicence.Constant:
            {
                var linkedLicences = await ProcessLinkedLicenceAsync(
                    partialLine,
                    siblingMatches,
                    label,
                    previouslyParsedPaths,
                    regionCode,
                    processRunId,
                    lookupConfiguration,
                    pdfDataExtractorService);

                returnList.AddRange(linkedLicences);
                return (true, true, setPartialLine ? partialLine : null, null, returnList);
            }
        }
        
        if (FormattingHelper.IsLineEmpty(partialLine)
            && label.TextToMatch?.Any(text =>
                text.Text.Equals("[START_OF_BLOCK]", StringComparison.OrdinalIgnoreCase)) != true
            && !(label.Position == LabelPosition.SplitAtLabel && lineCount == totalLineCount - 1))
        {
            return (true, true, setPartialLine ? partialLine : null, null, returnList);
        }
        
        TextToMatch? matchedStartText = null;

        var labelStartPageNumber = partialLine.PageNumber;
        var labelStartLineNumber = partialLine.LineNumber;
        var labelStartCharIndex = 0;
        var labelEndPageNumber = partialLine.PageNumber;
        var labelEndLineNumber = partialLine.LineNumber;
        var labelEndCharIndex = 0;

        var labelTextLookingForSingleLine = label.Text?
            .Where(t => t.SingleLinePerItem)
            .ToList();
        
        var lookingForSingleLine = labelTextLookingForSingleLine?.Count >= 1;
        var rulePassed = false;
        
        if (lookingForSingleLine)
        {
            previousLines ??= line.PreviousLines(lines, label);
            nextLines ??= line.NextLines(lines, label);
            
            var nextLine = nextLines.FirstOrDefault();
            
            var thisLineStartsWithCapital = char.IsUpper(partialLine.Text[0]);
            var thisIsLastLine = nextLine == null;
            var nextLineStartsWithCapital = !thisIsLastLine
                && nextLines.Count >= 1
                && !string.IsNullOrEmpty(nextLine?.Text)
                && char.IsUpper(nextLine.Text[0]);

            const int maxNoneWrappedLineLength = 60;
            
            var lineIsNotWrapping = partialLine.Text.Length <= maxNoneWrappedLineLength;
            var previousLineIsNotWrapping = previousLines.Count == 0 || previousLines[0].Text.Length <= maxNoneWrappedLineLength;
            
            var matchesRule = thisLineStartsWithCapital
                && lineIsNotWrapping
                && previousLineIsNotWrapping
                && (nextLineStartsWithCapital || thisIsLastLine);

            if (matchesRule)
            {
                rulePassed = true;
                label.Text = [label.Text!.First(lt => lt.SingleLinePerItem)];
                matchedStartText = label.Text.Single();
                
                // Clear out the next lines, as we are doing it in isolation
                nextLines = [];
            }
            else
            {
                var anyNotLookingForSingleLine = label.TextToMatch?.Count >= 1;

                if (!anyNotLookingForSingleLine)
                {
                    return (true, true, setPartialLine ? partialLine : null, null, returnList);
                }
            }
        }
        
        if (rulePassed)
        {
            // Skip through to the next step
        }
        else if (label.TextToMatch?.Any() == true)
        {
            nextLines ??= line.NextLines(lines, label);
            var nextLine = nextLines.FirstOrDefault();

            if (!LabelMatchingHelper.LineContainsLabel(
                partialLine,
                nextLine,
                fullLine!,
                label.TextToMatch,
                label.Position,
                lineCount,
                totalLineCount,
                out matchedStartText,
                out labelStartPageNumber,
                out labelStartLineNumber,
                out labelStartCharIndex,
                out labelEndPageNumber,
                out labelEndLineNumber,
                out labelEndCharIndex))
            {
                return (true, true, setPartialLine ? partialLine : null, null, returnList);
            }
        }
        else if (label.Possibilities?.Any() == true && label.Format == "Text")
        {
            var matchedPossibilities =
                BaseMethod.RestrictToPossibilities(label.Possibilities, [partialLine]); 
            
            if (matchedPossibilities.Count == 0)
            {
                return (true, true, setPartialLine ? partialLine : null, null, returnList);
            }

            matchedStartText = new TextToMatch(matchedPossibilities[0].Text);
        }
        
        if (LabelMatchingHelper.ShouldSkipLineAsForbidden(partialLine.Text, label))
        {
            return (true, true, setPartialLine ? partialLine : null, null, returnList);
        }

        if (label.MatchAllText)
        {
            previousLines ??= line.PreviousLines(lines, label);
            nextLines ??= line.NextLines(lines, label);

            if (NotMatchedAll(partialLine, fullLine!, label, lineCount, previousLines, nextLines))
            {
                return (true, true, setPartialLine ? partialLine : null, null, returnList);
            }
        }
        else
        {
            matchedLabel = label.Clone();

            if (matchedStartText != null)
            {
                matchedLabel.Text = [matchedStartText];
            }
        }
        
        var over2Lines = labelEndPageNumber > labelStartPageNumber
            || (labelEndPageNumber == labelStartPageNumber && labelEndLineNumber > labelStartLineNumber);
        
        DocumentLine? nextLine2 = null;
        
        if (over2Lines)
        {
            nextLines ??= line.NextLines(lines, label);
            nextLine2 = nextLines.FirstOrDefault();
        }
        
        textBeforeAtAndAfterLabel.AddRange(
            GetLineBeforeAtAndAfterText(
                partialLine,
                nextLine2,
                matchedLabel));
        
        var lookupExpressions = GetRelevantLookupExpressions(matchedLabel)
            .ToList();
        
        var labelGroupResult = new LabelGroupResult
        {
            IsOcr = isOcr,
            LabelStartPageNumber = labelStartPageNumber,
            LabelStartLineNumber = labelStartLineNumber,
            LabelStartCharPosition = labelStartCharIndex,
            LabelEndPageNumber = labelEndPageNumber,
            LabelEndLineNumber = labelEndLineNumber,
            LabelEndCharPosition = labelEndCharIndex,                        
            ServiceName = serviceName
        };
        
        previousLines ??= line.PreviousLines(lines, label);
        nextLines ??= line.NextLines(lines, label);

        var lineForPosition = fullLine;
        var lineForRequest = partialLine;

        if (label.LimitTo is LimitTo.SameColumn or LimitTo.SpecifiedColumn)
        {
            var clonedPartialLine = partialLine.Clone();
            var matchedText = matchedLabel.Text?.FirstOrDefault()?.Text;

            // Restricted to this field's own section, so a field in a different section cannot
            // coincidentally bound it. Skipped where the section end is not found, rather than
            // falling back to a document-wide search.
            double? nextFieldBoundaryX = null;

            if (label.BoundSameLineWalkByOtherLabelPositions
                && labelPositionIndex != null
                && labelPositionIndex.TryGetValue(labelGroupName, out var ownFieldPosition))
            {
                var sectionEndTop = FindSectionEndTop(lines, matchedLabel.TextEnd);

                if (sectionEndTop.HasValue)
                {
                    nextFieldBoundaryX = labelPositionIndex
                        .Where(kv => kv.Key != labelGroupName
                            && kv.Value.Left > ownFieldPosition.Left
                            && kv.Value.Top > sectionEndTop.Value)
                        .Select(kv => (double?)kv.Value.Left)
                        .DefaultIfEmpty(null)
                        .Min();
                }
            }

            var (newColumns, columnIndex) = WalkSameLineColumns(
                clonedPartialLine.Columns,
                matchedText,
                matchedLabel.TextEnd,
                nextFieldBoundaryX);

            clonedPartialLine.Columns = newColumns;
            lineForPosition = clonedPartialLine;
            lineForRequest = clonedPartialLine;

            textBeforeAtAndAfterLabel = clonedPartialLine.Columns.Count == 0
                ? []
                : [
                    new TextAndLabelAndPosition
                    {
                        ColumnsText = clonedPartialLine.Columns.Select(c => c.Text).ToList(),
                        Label = matchedLabel
                    }
                ];

            if (label.LimitTo == LimitTo.SpecifiedColumn)
            {
                columnIndex = label.LimitToColumnIndex;
            }

            var firstLineColumnLeftPosition = newColumns
                .FirstOrDefault()?.Words.FirstOrDefault()?.Coordinates.Left;

            var newNextLines = new List<DocumentLine>();

            foreach (var nextLine in nextLines)
            {
                if (ShouldExcludeNextLine(nextLine, label.LimitToExcludeNextLineIfFirstColumnStartsWith))
                {
                    continue;
                }

                var columnToKeep = FindNextLineColumnByPosition(
                    nextLine,
                    label.LimitTo,
                    columnIndex,
                    firstLineColumnLeftPosition,
                    label.LimitToExcludeColumnStartingWith);

                if (columnToKeep == null)
                {
                    continue;
                }

                newNextLines.Add(nextLine.Clone([columnToKeep]));
            }

            nextLines = newNextLines;
        }

        var request = new FunctionInputModel
        {
            actsLikeSingleWord = matchedLabel.Format == ActsLikeSingleWord.Constant,
            textBeforeAtAndAfterLabel = textBeforeAtAndAfterLabel,
            isCompanyType = matchedLabel.Format == CompanyName.Constant,
            isDateLookup = matchedLabel.Format == Date.Constant,
            isDateOrPurposeLookup = matchedLabel.Format == DateOrPurpose.Constant,
            isLicenceNumberLookup = matchedLabel.Format == LicenceNumber.Constant,
            isNumberLookup = matchedLabel.Format == Number.Constant,
            isOcr = isOcr,
            label = matchedLabel,
            labelGroupName = labelGroupName,
            labelGroupResult = labelGroupResult,
            pdfDataExtractorService = pdfDataExtractorService,
            previouslyParsedPaths = previouslyParsedPaths,
            previousLines = previousLines,
            nextLines = nextLines,
            serviceName = serviceName,
            siblingMatches = siblingMatches,
            outputService = lookupConfiguration.OutputService,
            cacheService = lookupConfiguration.CacheService,
            licenceNumberService = lookupConfiguration.LicenceNumberService,
            dmsLookupService = lookupConfiguration.DmsLookupService,
            isSingleWord = matchedLabel.Format == SingleWord.Constant,
            isUnitsLookup = matchedLabel.Format == Units.Constant,
            line = lineForRequest,
            lineForPosition = lineForPosition,
            lineNumber = partialLine.LineNumber,
            processRunId = processRunId,
            regionCode = regionCode,
            lookupConfiguration = lookupConfiguration,
            documentLineService = documentLineService,
            additionalInformationStore = additionalInformationStore
        };
        
        var singleValueWanted = matchedLabel.MultipleMatchBehaviour is
            MultipleMatchBehaviour.FindSingleInstanceOfLabelWithASingleValue
            or MultipleMatchBehaviour.FindMultipleInstancesOfLabelWithASingleValuePerLabel;
        
        foreach (var expression in lookupExpressions)
        {
            var dtStart = DateTime.Now;
            
            var result = await ProcessExpressionResultAsync(
                expression.Value,
                request,
                partialLine!,
                singleValueWanted);

            if ((DateTime.Now - dtStart).TotalMilliseconds > 100)
            {
                ConsoleHelper.WriteLine(
                    $"INFO - {nameof(FindLabelGroupMatchesHelper)} - ProcessExpressionResultAsync " +
                    $"({request.label.Name}, {expression.Key}) took {(DateTime.Now - dtStart).TotalMilliseconds}ms");
            }
            
            var itsAFailedSplitAndWeHaveSucessfullySplitAlready =
                label.Position == LabelPosition.SplitAtLabel
                && result.Results.Count == 1
                && returnList.Count > 1;

            if (itsAFailedSplitAndWeHaveSucessfullySplitAlready)
            {
                break;
            }
            
            if (request.label.FindMultipleOnSingleLine
                && request.textBeforeAtAndAfterLabel.Count >= 1
                && request.label.Position is not LabelPosition.SplitAtLabel
                and not LabelPosition.TextToFindIsBetweenLabels
                and not LabelPosition.RelatedCategoryPosition)
            {
                var clonedRequest = request.Clone();
                
                var matchBefore = clonedRequest.textBeforeAtAndAfterLabel?.FirstOrDefault(x =>
                    x.Label?.Position == LabelPosition.LabelIsAfterTextToFind);

                if (matchBefore != null)
                {
                    clonedRequest.textBeforeAtAndAfterLabel?.Remove(matchBefore);
                }
                
                var additionalResults = await ProcessExpressionResultAsync(
                    AfterTextContainsAnotherMatch.FunctionAsync,
                    clonedRequest,
                    partialLine!,
                    singleValueWanted);
                
                result.Results.AddRange(additionalResults.Results);
                result.Results = FilterDownResults(result.Results, request.label, request.siblingMatches);
            }
            
            if (result.Continue)
            {
                continue;
            }
            
            if (result.Return)
            {
                return (false, false, setPartialLine ? partialLine : null, result.Results, returnList);
            }
            
            if (result.ContinuePartialLoop)
            {
                if (result.NewPartialLine == null)
                {
                    partialLine = null;
                }
                
                continuePartialLoop = true;
            }
            
            returnList.AddRange(result.Results);
            
            if (result.Break)
            {
                break;
            }

            returnList = FilterDownResults(returnList, request.label, request.siblingMatches);
            
            if (result.NewPartialLine != null)
            {
                partialLine = result.NewPartialLine;
                setPartialLine = true;
            }
        }

        if (continuePartialLoop)
        {
            return (
                true,
                partialLine == null,
                setPartialLine ? partialLine : null,
                null,
                returnList);
        }
        
        return (
            true,
            true,
            setPartialLine ? partialLine : null,
            null,
            returnList);
    }

    /// The Y of the first line starting with one of the field's own TextEnd markers, skipping the
    /// "[END_OF_BLOCK]" sentinel. Reuses the field's section boundary rather than a Y-distance
    /// tolerance: the next field in this grid and one in the next section down have sat as little
    /// as ~20 units apart.
    private static double? FindSectionEndTop(
        IReadOnlyList<DocumentLineWrapped> lines,
        IReadOnlyList<TextToMatch>? textEnd)
    {
        var realEndMarkers = (textEnd ?? [])
            .Where(textToMatch => !string.IsNullOrEmpty(textToMatch.Text)
                && textToMatch.Text != "[END_OF_BLOCK]")
            .Select(textToMatch => textToMatch.Text)
            .ToList();

        if (realEndMarkers.Count == 0)
        {
            return null;
        }

        foreach (var wrappedLine in lines)
        {
            var line = wrappedLine.Line;

            if (line == null)
            {
                continue;
            }

            var lineText = line.Text;

            if (realEndMarkers.Any(marker => lineText.StartsWith(marker, StringComparison.OrdinalIgnoreCase)))
            {
                return line.Top;
            }
        }

        return null;
    }

    /// The value may sit in an adjacent column rather than on a following line, as in a grid row
    /// "Source of supply: [tick] Quantities: [tick]", so the walk continues along the same line
    /// until a column starts with one of the label's end markers or the columns run out. Returns
    /// the columns to keep plus the 0-based index of the label's own.
    ///
    /// nextFieldBoundaryX also stops the walk, for intruding content that is not itself a label.
    internal static (List<DocumentLineColumn> Columns, int ColumnIndex) WalkSameLineColumns(
        IReadOnlyList<DocumentLineColumn> columns,
        string? matchedText,
        IReadOnlyList<TextToMatch>? textEnd,
        double? nextFieldBoundaryX = null)
    {
        var newColumns = new List<DocumentLineColumn>();
        var columnIndex = 0;

        foreach (var column in columns)
        {
            if (newColumns.Count == 0)
            {
                var columnText = column.Text;

                if (string.IsNullOrEmpty(matchedText) || !columnText.Contains(matchedText))
                {
                    columnIndex += 1;
                    continue;
                }

                // A loose match lands matchedText mid-column, as on wr51__SO0420031002 where
                // "Meter make: <value> Serial number: N/A" is one undifferentiated column, so
                // without trimming everything before it becomes the value. A no-op where the
                // column already starts with matchedText.
                var columnToAdd = column;

                if (!columnText.StartsWith(matchedText))
                {
                    var indexOfMatch = columnText.IndexOf(matchedText, StringComparison.Ordinal);

                    if (indexOfMatch > 0)
                    {
                        var textFromMatch = columnText[indexOfMatch..];
                        var trimmedWords = DocumentLineColumn.FilterWordsFromText(column.Words, textFromMatch);

                        if (trimmedWords.Count > 0)
                        {
                            columnToAdd = new DocumentLineColumn(trimmedWords);
                        }
                    }
                }

                newColumns.Add(columnToAdd);
                continue;
            }

            var isNextFieldStart = textEnd?.Any(end =>
                !string.IsNullOrEmpty(end.Text)
                && column.Text.StartsWith(end.Text, StringComparison.OrdinalIgnoreCase)) == true;

            var candidateLeft = column.Words.FirstOrDefault()?.Coordinates.Left;
            var isPastKnownFieldBoundary = nextFieldBoundaryX.HasValue
                && candidateLeft.HasValue
                && candidateLeft.Value >= nextFieldBoundaryX.Value;

            if (isNextFieldStart || isPastKnownFieldBoundary)
            {
                break;
            }

            newColumns.Add(column);
        }

        return (newColumns, columnIndex);
    }

    /// Rejects a next-line candidate before any column is picked, where its leading column is
    /// another field's own label. The case it exists for: on several templates the row below
    /// Calibration/Conformance/FlowVerification/MeterVerification's shared label row is
    /// "Maintenance:"'s own, with no value row in between at all.
    ///
    /// Only the row's first column is checked - rejecting on a later one would discard a
    /// legitimate answer sitting further along the row.
    internal static bool ShouldExcludeNextLine(DocumentLine nextLine, IReadOnlyList<string>? excludeIfFirstColumnStartsWith)
    {
        if (excludeIfFirstColumnStartsWith?.Any() != true)
        {
            return false;
        }

        var firstColumnText = nextLine.Columns.FirstOrDefault()?.Text;

        return firstColumnText != null
            && excludeIfFirstColumnStartsWith.Any(excluded =>
                firstColumnText.StartsWith(excluded, StringComparison.OrdinalIgnoreCase));
    }

    /// SpecifiedColumn takes a fixed ordinal, SameColumn matches by X-position: a following line
    /// can hold fewer or more columns than the label's own - a value alone on its row beneath a
    /// shared label row - so an ordinal would miss it. Either way a match more than 100 units away
    /// is rejected, so an absent value cannot fall back to an unrelated column.
    internal static DocumentLineColumn? FindNextLineColumnByPosition(
        DocumentLine nextLine,
        LimitTo limitTo,
        int columnIndex,
        double? anchorLeftPosition,
        IReadOnlyList<string>? excludeColumnStartingWith = null)
    {
        if (limitTo == LimitTo.SpecifiedColumn)
        {
            return nextLine.Columns.Count > columnIndex ? nextLine.Columns[columnIndex] : null;
        }

        // Filtered before the nearest-column search, not after: otherwise an excluded column wins
        // on proximity and shuts out a valid one further along the row.
        var candidateColumns = nextLine.Columns
            .Where(c => c.Words.FirstOrDefault() != null)
            .Where(c => excludeColumnStartingWith == null
                || !excludeColumnStartingWith.Any(term =>
                    c.Text.TrimStart().StartsWith(term, StringComparison.OrdinalIgnoreCase)))
            .ToList();

        var columnToKeep = candidateColumns
            .OrderBy(c => Math.Abs(c.Words[0].Coordinates.Left - (anchorLeftPosition ?? 0)))
            .FirstOrDefault();

        var columnLeftPosition = columnToKeep?.Words.FirstOrDefault()?.Coordinates.Left;

        if (columnToKeep != null
            && columnLeftPosition <= anchorLeftPosition + 100
            && columnLeftPosition >= anchorLeftPosition - 100)
        {
            return columnToKeep;
        }

        if (anchorLeftPosition == null)
        {
            return null;
        }

        // The value may still be on this line, glued to an unrelated field because the gap fell
        // just under the ~18pt column split (xDiff >= 18 in PdfPigNoOcrDataExtractorService's row
        // builder) - an address ending and a value starting ~17pt later. A word only counts as a
        // split point if the gap before it is near that threshold, well wider than an ordinary
        // space.
        const double minimumNearMissGap = 10;

        var nearestWord = candidateColumns
            .SelectMany(column => column.Words
                .Select((word, index) => (column, word, index)))
            .Where(cw => cw.index > 0
                && cw.word.Coordinates.Left - cw.column.Words[cw.index - 1].Coordinates.Right >= minimumNearMissGap
                && Math.Abs(cw.word.Coordinates.Left - anchorLeftPosition.Value) <= 100)
            .OrderBy(cw => Math.Abs(cw.word.Coordinates.Left - anchorLeftPosition.Value))
            .FirstOrDefault();

        if (nearestWord.column == null)
        {
            return null;
        }

        return new DocumentLineColumn(nearestWord.column.Words.Skip(nearestWord.index).ToList());
    }

    private static async Task<IReadOnlyList<LabelGroupResult>> ProcessLinkedLicenceAsync(
        DocumentLine line,
        IReadOnlyList<LabelGroupResult> siblingMatches,
        LabelToMatch label,
        List<string> previouslyParsedFiles,
        int regionCode,
        int processRunId,
        LookupConfiguration lookupConfiguration,
        PdfDataExtractorService pdfDataExtractorService)
    {
        var returnList = new List<LabelGroupResult>();
        
        var licenceNumbers = siblingMatches
            .Where(siblingMatch => siblingMatch.MatchedLabel?.Name == label.RelatedName)
            .Select(result => result.Text?.FirstOrDefault())
            .ToList();
        
        var pathsToFetch = new List<(string RelatedFileName, string LicenceNumber)>();
        
        foreach (var licenceNumber in licenceNumbers)
        {
            if (string.IsNullOrEmpty(licenceNumber?.Text))
            {
                continue;
            }
            
            var dmsFileData = await lookupConfiguration.DmsLookupService.GetDmsFileDataAsync(licenceNumber.Text, lookupConfiguration.CacheService);
                    
            if (dmsFileData == null)
            {
                continue;
            }
            
            var destinationFilenames = dmsFileData.DestinationFileName!;
                
            if (previouslyParsedFiles.Contains(destinationFilenames))
            {
                continue;
            }

            previouslyParsedFiles.Add(destinationFilenames);
            pathsToFetch.Add((destinationFilenames, licenceNumber.Text));
        }

        foreach (var (relatedFileName, relatedLicenceNumber) in pathsToFetch)
        {
            if (!File.Exists(relatedFileName))
            {
                continue;
            }

            var clonedConfig = lookupConfiguration.Clone();
            clonedConfig.RegionId = regionCode;
            
            var linkedDmsFileData = await lookupConfiguration.DmsLookupService.GetDmsFileDataAsync(
                relatedLicenceNumber,
                lookupConfiguration.CacheService);

            if (linkedDmsFileData == null)
            {
                ConsoleHelper.WriteLine(
                    $"INFO - {nameof(FindLabelGroupMatchesHelper)} - ProcessLinkedLicenceAsync - excluding file as doesn't have file id set");
                
                break;
            }

            (bool StopExecution, bool? AlreadySaved, MatchesResult? Item) relatedFileMatches;
            
            try
            {
                relatedFileMatches = await pdfDataExtractorService.GetMatchesAsync(
                    relatedFileName,
                    linkedDmsFileData,
                    clonedConfig,
                    previouslyParsedFiles,
                    processRunId);

                if (relatedFileMatches.StopExecution)
                {
                    continue;
                }
                
                ConsoleHelper.WriteLine($"INFO - {nameof(FindLabelGroupMatchesHelper)} - Finished/released lock/saving for {linkedDmsFileData.FileId}");

                if (relatedFileMatches.AlreadySaved != true && lookupConfiguration.UseLockExclusivity)
                {
                    await pdfDataExtractorService.SaveMatchResultAsync(
                        relatedFileMatches.Item!,
                        linkedDmsFileData.FileId,
                        processRunId,
                        lookupConfiguration.UseLockExclusivity);
                }
            }
            catch (Exception ex)
            {
                ConsoleHelper.WriteLine($"ERROR - {nameof(FindLabelGroupMatchesHelper)} - {linkedDmsFileData.FileId} had error, releasing lock. {ex}");
                
                await lookupConfiguration.OutputService.SaveErrorMatchesResultAsync(
                    relatedFileName,
                    linkedDmsFileData.FileId,
                    processRunId,
                    ex.ToString(),
                    lookupConfiguration.UseLockExclusivity);
                
                throw;
            }
            
            if (relatedFileMatches.StopExecution)
            {
                continue;
            }

            var labelResult = new LabelGroupResult
            {
                MatchedLabel = label,
                SubResults = relatedFileMatches.Item!.Matches!,
                LabelStartPageNumber = line.PageNumber
            };

            FormattingHelper.RemoveRemoves(labelResult, []); // TODO do this properly at some point
            returnList.Add(labelResult);
        }

        if (pathsToFetch.Count > 0)
        {
            label.Completed = true;
        }

        return returnList;
    }
    
    private static bool NotMatchedAll(
        DocumentLine line,
        DocumentLine lineForPosition,
        LabelToMatch label,
        int lineCount,
        IReadOnlyList<DocumentLine> previousLines,
        IReadOnlyList<DocumentLine> nextLines)
    {
        var matchedAll = true;
                    
        foreach (var labelText in label.TextToMatch!)
        {
            var nextLineTemp = nextLines.FirstOrDefault();
            
            if (LabelMatchingHelper.LineContainsLabel(
                line,
                nextLineTemp,
                lineForPosition,
                [labelText],
                label.Position,
                lineCount,
                PositionConstants.UnknownLinesTotal,
                out _,
                out _,
                out _,
                out _,          
                out _,
                out _,
                out _))
            {
                continue;
            }

            var continueOuterLoop = false;
            var count = 0;
            
            foreach (var previousLine in previousLines)
            {
                var previousPreviousLine = previousLines.Count > count + 1 ?
                    previousLines[count + 1]
                    : null;

                count += 1;
                
                if (LabelMatchingHelper.LineContainsLabel(
                    previousLine,
                    previousPreviousLine,
                    previousLine,
                    [labelText],
                    label.Position,
                    lineCount,
                    PositionConstants.UnknownLinesTotal,
                    out _,
                    out _,
                    out _,
                    out _,          
                    out _,
                    out _,
                    out _))
                {
                    continueOuterLoop = true;
                    break;
                }
            }

            count = 0;
                        
            foreach (var nextLine in nextLines)
            {
                var nextNextLine = nextLines.Count > count + 1 ?
                    nextLines[count + 1]
                    : null;

                count += 1;
                
                if (LabelMatchingHelper.LineContainsLabel(
                    nextLine,
                    nextNextLine,
                    nextLine,
                    [labelText],
                    label.Position,
                    lineCount,
                    PositionConstants.UnknownLinesTotal,
                    out _,
                    out _,
                    out _,
                    out _,          
                    out _,
                    out _,
                    out _))
                {
                    continueOuterLoop = true;
                    break;
                }
            }

            if (continueOuterLoop)
            {
                continue;
            }
                        
            matchedAll = false;
            break;
        }

        if (!matchedAll)
        {
            return true;
        }
        
        return false;
    }
    
    private static bool IsStartOfBlock(LabelToMatch label)
    {
        return label.TextToMatch?
            .Select(t => t.Text)
            .Contains("[START_OF_BLOCK]") == true;
    }
    
    private static List<TextAndLabelAndPosition> GetLineBeforeAtAndAfterText(
        DocumentLine line,
        DocumentLine? nextLineToContinueOnto,
        LabelToMatch label)
    {
        var returnItems = new List<TextAndLabelAndPosition>();
        
        var lineColumns = line.Columns
            .Select(c => c.Text)
            .ToList();

        if (label.TextToMatch == null || IsStartOfBlock(label))
        {
            returnItems.Add(new TextAndLabelAndPosition
            {
                ColumnsText = lineColumns,
                Label = label,
                Position = "StartOfBlock"
            });

            return returnItems;
        }

        var combinedText = nextLineToContinueOnto != null ?
            $"{line.Text} {nextLineToContinueOnto.Text}"
            : line.Text;
        
        if (label.TextToMatch?.FirstOrDefault()?.Regex != null &&
            label.Position == LabelPosition.LabelIsActuallyResult)
        {
            var regex = label.TextToMatch.FirstOrDefault()!.Regex;
            var matches = regex!.Matches(combinedText);

            foreach (var match in matches.AsQueryable())
            {
                var regexValue = match.Value;
                var positionIndexOnLine = combinedText.IndexOf(regexValue, StringComparison.Ordinal);

                if (positionIndexOnLine > 0)
                {
                    var previousChar = combinedText[positionIndexOnLine - 1];
                    var firstChar = match.Value[0];
                    
                    if (previousChar != ' ' && previousChar != ',' && previousChar != '.'
                        && firstChar != ' ' && firstChar != ',' && firstChar != '.')
                    {
                        continue;
                    }
                }

                var valueStartPositionOnLine = combinedText.IndexOf(
                    regexValue,
                    StringComparison.OrdinalIgnoreCase);
                
                var valueEndPositionOnLine = valueStartPositionOnLine + regexValue.Length;

                var beforeColumns = new List<string>();
                var valueColumns = new List<string>();
                var afterColumns = new List<string>();
                
                var totalLengthBeforeThisColumn = 0;
                
                foreach (var lineColumn in lineColumns)
                {
                    var totalLengthSoFarExcludingThisColumn =
                        beforeColumns.Sum(bc => 1 + bc.Length)
                        + valueColumns.Sum(vc => 1 + vc.Length)
                        + afterColumns.Sum(ac => 1 + ac.Length);
                    
                    var totalLengthSoFarIncludingThisColumn = lineColumn.Length
                        + totalLengthSoFarExcludingThisColumn;
                    
                    // Our value starts at or past the end of this column
                    if (valueStartPositionOnLine >= totalLengthSoFarIncludingThisColumn)
                    {
                        if (!string.IsNullOrWhiteSpace(lineColumn))
                        {
                            beforeColumns.Add(lineColumn);
                        }
                    }
                    // We've seen past the point of the value now
                    else if (totalLengthSoFarExcludingThisColumn > valueEndPositionOnLine)
                    {
                        if (!string.IsNullOrWhiteSpace(lineColumn))
                        {
                            afterColumns.Add(lineColumn);
                        }
                    }
                    // Our value starts before the end of this column (partial)
                    else if (valueStartPositionOnLine < totalLengthSoFarIncludingThisColumn)
                    {
                        var newPos = valueStartPositionOnLine - totalLengthBeforeThisColumn;
                        var cutoffLength = regexValue.Length;
                        
                        if (newPos < 0)
                        {
                            cutoffLength += newPos;
                            newPos = 0;
                        }

                        var beforeText = lineColumn[..newPos];
                        if (!string.IsNullOrWhiteSpace(beforeText))
                        {
                            beforeColumns.Add(beforeText);
                        }

                        var val = lineColumn[newPos..];
                        
                        if (val.Length > cutoffLength)
                        {
                            var afterText = val[cutoffLength..];

                            if (!string.IsNullOrWhiteSpace(afterText))
                            {
                                afterColumns.Add(afterText);
                            }

                            val = val[..cutoffLength];
                        }

                        if (!string.IsNullOrWhiteSpace(val))
                        {
                            valueColumns.Add(val);
                        }
                    }

                    totalLengthBeforeThisColumn = totalLengthSoFarIncludingThisColumn + 1;
                }

                if (beforeColumns.Count > 1 || !string.IsNullOrWhiteSpace(beforeColumns.FirstOrDefault()))
                {
                    var beforeLabel = label.Clone();
                    beforeLabel.Position = LabelPosition.LabelIsAfterTextToFind;
                    
                    returnItems.Add(new TextAndLabelAndPosition
                    {
                        ColumnsText = beforeColumns,
                        Label = beforeLabel,
                        Position = BeforeLabel
                    });
                }
                
                returnItems.Add(new TextAndLabelAndPosition
                {
                    ColumnsText = valueColumns,
                    Label = label,
                    Position = "AtLabel"
                });

                if (afterColumns.Count > 1 || !string.IsNullOrWhiteSpace(afterColumns.FirstOrDefault()))
                {
                    var afterLabel = label.Clone();
                    afterLabel.Position = LabelPosition.LabelIsBeforeTextToFind;

                    returnItems.Add(new TextAndLabelAndPosition
                    {
                        ColumnsText = afterColumns,
                        Label = afterLabel,
                        Position = "AfterLabel"
                    });
                }
            }

            return returnItems;
        }
        
        var labelTextPositionIndex = PositionConstants.PositionNotFound;
        string? matchedLabelText = null;

        foreach (var labelText in label.TextToMatch!)
        {
            var index = combinedText.IndexOf(
                labelText.Text,
                StringComparison.OrdinalIgnoreCase);

            if (index > PositionConstants.PositionNotFound)
            {
                labelTextPositionIndex = index;
                matchedLabelText = labelText.Text;

                break;
            }
        }

        if (labelTextPositionIndex == PositionConstants.PositionNotFound)
        {
            return [];
        }

        var textBeforeLabel = combinedText[..labelTextPositionIndex];
        var textAtLabel = matchedLabelText;
        var textAfterLabel = combinedText[(labelTextPositionIndex + matchedLabelText!.Length)..];

        if (!string.IsNullOrEmpty(textBeforeLabel)
            && label.Position is LabelPosition.LabelIsAfterTextToFind
                or LabelPosition.LabelIsBeforeAndOrAfterTextToFindPreferLabelToBeBefore
                or LabelPosition.LabelIsBeforeAndOrAfterTextToFindPreferLabelToBeAfter
                or LabelPosition.LabelIsInMiddleOfTextToFind
                or LabelPosition.TextToFindIsBetweenLabels
                or LabelPosition.ContractIsSuccession
                or LabelPosition.RelatedCategoryPosition
                or LabelPosition.ApplicableToMost
                or LabelPosition.SplitAtLabel)
        {
            var returnLabel = label.Clone();
            returnLabel.Position = label.Position is
                LabelPosition.LabelIsBeforeAndOrAfterTextToFindPreferLabelToBeBefore
                or LabelPosition.LabelIsBeforeAndOrAfterTextToFindPreferLabelToBeAfter
                or LabelPosition.TextToFindIsBetweenLabels
                ? LabelPosition.LabelIsAfterTextToFind
                : label.Position;

            returnItems.Add(new TextAndLabelAndPosition
            {
                ColumnsText = [textBeforeLabel],
                Label = returnLabel,
                Position = BeforeLabel
            });
        }

        if (!string.IsNullOrEmpty(textAtLabel) &&
            (label.IncludeStartLabelText || label.Possibilities?.Any() == true))
        {
            var returnLabel = label.Clone();
            returnLabel.Position = LabelPosition.LabelIsActuallyResult;

            returnItems.Add(new TextAndLabelAndPosition
            {
                ColumnsText = [textAtLabel],
                Label = returnLabel,
                Position = "AtLabel"
            });
        }

        if (!string.IsNullOrEmpty(textAfterLabel)
            && label.Position is LabelPosition.LabelIsBeforeTextToFind
                or LabelPosition.LabelIsBeforeAndOrAfterTextToFindPreferLabelToBeBefore
                or LabelPosition.LabelIsBeforeAndOrAfterTextToFindPreferLabelToBeAfter
                or LabelPosition.LabelIsInMiddleOfTextToFind
                or LabelPosition.TextToFindIsBetweenLabels
                or LabelPosition.ContractIsSuccession
                or LabelPosition.RelatedCategoryPosition
                or LabelPosition.ApplicableToMost
                or LabelPosition.SplitAtLabel)
        {
            var returnLabel = label.Clone();
            returnLabel.Position = label.Position is
                LabelPosition.LabelIsBeforeAndOrAfterTextToFindPreferLabelToBeBefore
                or LabelPosition.LabelIsBeforeAndOrAfterTextToFindPreferLabelToBeAfter
                or LabelPosition.TextToFindIsBetweenLabels
                ? LabelPosition.LabelIsBeforeTextToFind
                : label.Position;

            returnItems.Add(new TextAndLabelAndPosition
            {
                ColumnsText = [textAfterLabel],
                Label = returnLabel,
                Position = "AfterLabel"
            });
        }

        if (label.Position == LabelPosition.LabelIsActuallyResult
            && !string.IsNullOrEmpty(textAtLabel) 
            && returnItems.All(item => item.Position != nameof(LabelPosition.LabelIsActuallyResult)))
        {
            returnItems.Add(new TextAndLabelAndPosition
            {
                ColumnsText = [textAtLabel],
                Label = label,
                Position = "AtLabel"
            });
        }

        return returnItems;
    }
    
    
    private static Dictionary<LabelPosition, Func<FunctionInputModel, Task<List<LabelGroupResult>>>>
        GetRelevantLookupExpressions(LabelToMatch label)
    {
        var expressions = new List<(
            LabelPosition Position,
            Func<
                FunctionInputModel,
                Task<List<LabelGroupResult>>> ResultIfMatched,
            int Order)>
        {
            (LabelPosition.ApplicableToMost, ApplicableToMost.FunctionAsync, 0),
            (LabelPosition.SplitAtLabel, SplitAtLabel.FunctionAsync, 0),
            (LabelPosition.RelatedCategoryPosition, RelatedCategoryPosition.FunctionAsync, 0),
            (LabelPosition.TextToFindIsBetweenLabels, TextToFindIsBetweenLabels.FunctionAsync, 0),
            (LabelPosition.LabelIsBeforeAndOrAfterTextToFindPreferLabelToBeBefore, LabelIsBeforeAndOrAfterTextToFindPreferLabelToBeBefore.FunctionAsync, -1),
            (LabelPosition.LabelIsBeforeAndOrAfterTextToFindPreferLabelToBeAfter, LabelIsBeforeAndOrAfterTextToFindPreferLabelToBeAfter.FunctionAsync, -1),
            (LabelPosition.LabelIsInMiddleOfTextToFind, LabelIsInMiddleOfTextToFind.FunctionAsync, -1),
            (LabelPosition.LabelIsBeforeTextToFind, LabelIsBeforeTextToFind.FunctionAsync, 0),
            (LabelPosition.LabelIsAfterTextToFind, LabelIsAfterTextToFind.FunctionAsync, 1)
        };

        return expressions
            .Where(expression =>
            {
                switch (label.Position)
                {
                    case LabelPosition.ContractIsSuccession
                        when expression.Position is LabelPosition.ContractIsSuccession
                            or LabelPosition.LabelIsBeforeTextToFind
                            or LabelPosition.LabelIsAfterTextToFind:
                    case LabelPosition.TextToFindIsBetweenLabels
                        when expression.Position == LabelPosition.TextToFindIsBetweenLabels:
                        return true;
                    case LabelPosition.RelatedCategoryPosition
                        when expression.Position is LabelPosition.RelatedCategoryPosition:
                        return true;
                    case LabelPosition.SplitAtLabel
                        when expression.Position is LabelPosition.SplitAtLabel:
                        return true;
                    case LabelPosition.LabelIsBeforeTextToFind
                        when expression.Position is LabelPosition.LabelIsBeforeTextToFind:
                    case LabelPosition.LabelIsAfterTextToFind
                        when expression.Position is LabelPosition.LabelIsAfterTextToFind:
                    case LabelPosition.LabelIsBeforeAndOrAfterTextToFindPreferLabelToBeBefore
                        when expression.Position is LabelPosition.LabelIsBeforeAndOrAfterTextToFindPreferLabelToBeBefore
                            or LabelPosition.LabelIsBeforeTextToFind
                            or LabelPosition.LabelIsAfterTextToFind:
                    case LabelPosition.LabelIsBeforeAndOrAfterTextToFindPreferLabelToBeAfter
                        when expression.Position is LabelPosition.LabelIsBeforeAndOrAfterTextToFindPreferLabelToBeAfter
                            or LabelPosition.LabelIsBeforeTextToFind
                            or LabelPosition.LabelIsAfterTextToFind:
                    case LabelPosition.LabelIsInMiddleOfTextToFind
                        when expression.Position is LabelPosition.LabelIsInMiddleOfTextToFind:
                        return true;
                    default:
                        return expression.Position is LabelPosition.ApplicableToMost
                           && label.Position != LabelPosition.SplitAtLabel
                           && label.Position != LabelPosition.RelatedCategoryPosition
                           && label.Position != LabelPosition.TextToFindIsBetweenLabels;
                }
            })
            .OrderBy(expression =>
            {
                if (expression.Position == LabelPosition.ApplicableToMost)
                {
                    const int minimumPositionForOrderingAscending = -1;
                    return minimumPositionForOrderingAscending;
                }

                return label.Position switch
                {
                    LabelPosition.TextToFindIsBetweenLabels => -2,
                    LabelPosition.LabelIsBeforeAndOrAfterTextToFindPreferLabelToBeBefore =>
                        expression.Position is LabelPosition.LabelIsBeforeTextToFind
                            or LabelPosition.LabelIsBeforeAndOrAfterTextToFindPreferLabelToBeAfter
                            or LabelPosition.LabelIsBeforeAndOrAfterTextToFindPreferLabelToBeBefore
                            ? -0.25
                            : 1,
                    LabelPosition.LabelIsBeforeAndOrAfterTextToFindPreferLabelToBeAfter =>
                        expression.Position is LabelPosition.LabelIsAfterTextToFind
                            or LabelPosition.LabelIsBeforeAndOrAfterTextToFindPreferLabelToBeAfter
                            or LabelPosition.LabelIsBeforeAndOrAfterTextToFindPreferLabelToBeBefore
                            ? -0.25
                            : 1,
                    LabelPosition.LabelIsInMiddleOfTextToFind =>
                        expression.Position is LabelPosition.LabelIsInMiddleOfTextToFind ? -0.25 : 1,
                    LabelPosition.LabelIsBeforeTextToFind or LabelPosition.ContractIsSuccession
                        => expression.Position is LabelPosition.LabelIsBeforeTextToFind ? 0 : 1,
                    _ => expression.Position == LabelPosition.LabelIsAfterTextToFind ? 0 : 1
                };
            })
            .ThenBy(expression => expression.Order)
            .Select(expression => (expression.Position, expression.ResultIfMatched))
            .ToDictionary(x => x.Position, x => x.ResultIfMatched);
    }
    
    private static int Position(LabelGroupResult result)
        => (result.LabelStartPageNumber * 1000) + result.LabelStartLineNumber;

    // A licence can hold the same section twice - the schedule in force and the one that replaces
    // it on expiry - and the copies carry different values.
    internal static List<LabelGroupResult> PreferMatchesNearestGroup(
        List<LabelGroupResult> returnList,
        LabelToMatch? label,
        IReadOnlyList<LabelGroupResult>? siblingMatches)
    {
        var groupName = label?.PreferMatchesNearestLabelGroup;

        if (string.IsNullOrEmpty(groupName) || siblingMatches == null || returnList.Count < 2)
        {
            return returnList;
        }

        var anchors = siblingMatches
            .Where(sibling => sibling.LabelGroupName == groupName)
            .Select(Position)
            .ToList();

        if (anchors.Count == 0)
        {
            return returnList;
        }

        var nearest = returnList
            .OrderBy(result => anchors.Min(anchor => Math.Abs(Position(result) - anchor)))
            .First();

        return [nearest];
    }

    private static List<LabelGroupResult> FilterDownResults(
        List<LabelGroupResult> returnList,
        LabelToMatch? label,
        IReadOnlyList<LabelGroupResult>? siblingMatches = null)
    {
        // De-dupe exact matches
        returnList = returnList
            .GroupBy(x => x.MatchedLabel!.FindMultipleOnSingleLine ?
                $"{x.LabelStartPageNumber}_{x.LabelStartLineNumber}_{x.LabelStartCharPosition}_{x.MatchedLabel?.Name}_{x.Text?.FirstOrDefault()?.Text}"
                : $"{x.LabelStartPageNumber}_{x.LabelStartLineNumber}_{x.MatchedLabel?.Name}_{x.Text?.FirstOrDefault()?.Text}")
            .Select(x => x.OrderByDescending(y => y.MatchedLabel?.TextToMatch?.FirstOrDefault()?.Text == "[START_OF_BLOCK]" ? 0 : 1).First())
            .ToList();
        
        returnList = PreferMatchesNearestGroup(returnList, label, siblingMatches);

        var ifMultiplePreferLast = label!.TextToMatch?.FirstOrDefault()?.IfMultiplePreferLast ?? false;
        var ifMultiplePreferLongest =
            label.TextToMatch?.FirstOrDefault()?.IfMultiplePreferLongest ?? false;

        // TOOD there should only be one below - not 2 or more
        if (!ifMultiplePreferLast && !ifMultiplePreferLongest) return returnList;
        
        var alreadyOutput = returnList
            .Where(r => r.MatchedLabel?.Name == label.Name)
            .ToList();

        if (alreadyOutput.Count >= 2)
        {
            var i = alreadyOutput
                .OrderBy(x =>
                    ifMultiplePreferLast ? ((x.LabelStartPageNumber * 100) + x.LabelStartLineNumber) : x.Text?.Count)
                .First();

            returnList.Remove(i);
        }

        return returnList;
    }
    
    private static async Task<ExpressionResult> ProcessExpressionResultAsync(
        Func<FunctionInputModel, Task<List<LabelGroupResult>>> expression,
        FunctionInputModel request,
        DocumentLine partialLine,
        bool singleValueWanted)
    {
        var returnList = new List<LabelGroupResult>();
        var results = await expression(request);
        
        var continuePartialLoop = false;
        DocumentLine? newPartialLine = null;
                        
        if (results.Count == 0)
        {
            return new ExpressionResult
            {
                Continue = true
            };
        }

        // TODO the below has some weird behaviour with line numbers 33 vs 32, but is kept for now
        // as some tests depend upon it
        foreach (var result in results)
        {
            var newLineNumber = result.Text?.FirstOrDefault()?.LineNumber;

            if (newLineNumber.HasValue && newLineNumber != result.LabelStartLineNumber)
            {
                result.LabelStartLineNumber = newLineNumber.Value;
            }
        }

        if (singleValueWanted && results.Count >= 1)
        {
            if (request.label!.MultipleMatchBehaviour is
                MultipleMatchBehaviour.FindSingleInstanceOfLabelWithASingleValue)
            {
                // Prefer ones that have some text (important in split logic)
                var singleValueResult = new List<LabelGroupResult>
                {
                    results.OrderByDescending(x => x.Text?.Count > 0).First()
                };
                
                return new ExpressionResult
                {
                    Return = true,
                    Results = singleValueResult
                };
            }

            var deDupedResults = FilterDownResults(results, request.label, request.siblingMatches);
            returnList.AddRange(deDupedResults);
            
            return new ExpressionResult
            {
                Break = true,
                ContinuePartialLoop = true,
                Results = returnList
            };
        }                        
                        
        returnList.AddRange(results.Where(result => result.MatchedPosition != MatchedPosition.NotFound));

        // NOTE - It may first appear we can do the following - but we need to keep looking because
        // of the way we look up labels per page
        /*if (label.MultipleBehaviour is MultipleType.FindSingleInstanceOfLabelWithMultipleValues)
        {
            label.Completed = true;
            return returnList;
        }*/
        
        /*var askedToLookForMore = ifMultiplePreferLast || ifMultiplePreferLongest;
        
        if (matchedLabel.MultipleBehaviour is MultipleType.FindSingleInstanceOfLabelWithMultipleValues
            && !askedToLookForMore)
        {
            return returnList;
        }*/

        if (request.label!.Position == LabelPosition.TextToFindIsBetweenLabels
            && results.Count > 0)
        {
            var result = results[0];

            if (result.LabelStartLineNumber == partialLine.LineNumber)
            {
                var resultText = result.Text?.FirstOrDefault()?.Text;

                if (resultText != null)
                {
                    var startIndexOfMatch =
                        partialLine.Text.IndexOf(resultText,
                            StringComparison.OrdinalIgnoreCase);

                    var endIndexOfMatch = startIndexOfMatch + resultText.Length;

                    if (startIndexOfMatch > -1 && partialLine.Text.Length > endIndexOfMatch)
                    {
                        var newPartialLineText = partialLine.Text[endIndexOfMatch..];

                        if (newPartialLineText != string.Empty)
                        {
                            var newPartialLineTextWords = partialLine.Columns
                                .SelectMany(c => c.Words)
                                .ToList();
                            
                            newPartialLineTextWords = DocumentLineColumn.FilterWordsFromText(newPartialLineTextWords, newPartialLineText);
                            
                            partialLine = partialLine.Clone([new DocumentLineColumn(newPartialLineTextWords)]);

                            newPartialLine = partialLine;
                            continuePartialLoop = true;
                        }
                    }
                }
            }
        }

        return new ExpressionResult
        {
            ContinuePartialLoop = continuePartialLoop,
            NewPartialLine = newPartialLine,
            Results = returnList
        };
    }
}