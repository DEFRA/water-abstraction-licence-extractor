using WALE.ProcessFile.Core.Constants;
using WALE.ProcessFile.Core.Enums;
using WALE.ProcessFile.Core.Models;

namespace WALE.ProcessFile.Core.Helpers;

public static class LabelMatchingHelper
{
    public static bool ShouldSkipLineAsForbidden(string? text, LabelToMatch label)
    {
        return label.SkipLineWhenContains?
            .Any(mustNotContainText =>
                TextContainsText(text, mustNotContainText)) == true;
    }
    
    public static bool ShouldSkipResultAsForbidden(string? text, LabelToMatch label)
    {
        return label.IgnoreMatchIfContains?
            .Any(mustNotContainText =>
                TextContainsText(text, mustNotContainText)) == true;
    }
    
    public static bool ShouldSkipBlockAsForbidden(string? text, LabelToMatch label)
    {
        return label.IgnoreBlockIfContains?
            .Any(mustNotContainText =>
                TextContainsText(text, mustNotContainText)) == true;
    }

    private static bool TextContainsText(string? text, string subText)
    {
        return text?.Contains(subText, StringComparison.OrdinalIgnoreCase) == true;
    }
    
    public static bool PotentialMatchOnLabelLine(
        IEnumerable<TextAndLabel> textBeforeAndAfterLabel)
    {
        const string shortHyphen = "-";
        const string longHyphen = "—";
        
        foreach (var item in textBeforeAndAfterLabel)
        {
            foreach (var columnText in item.ColumnsText!)
            {
                var text = columnText.Trim();
            
                if (!FormattingHelper.IsNullOrEmptyWhitespaceOrPunctuation(text)
                    && text != shortHyphen
                    && text != longHyphen)
                {
                    return true;
                }   
            }
        }

        return false;
    }

    private static bool? LineContainsLabelRegex(
        TextToMatch labelTextOption,
        string lineToCheckText,
        DocumentLine lineForPosition,
        ref TextToMatch? matchedText,
        ref int labelStartPageNumber,
        ref int labelStartLineNumber,
        ref int labelStartCharIndex,
        ref int labelEndPageNumber,
        ref int labelEndLineNumber,
        ref int labelEndCharIndex)
    {
        var matches = labelTextOption.Regex!.Matches(lineToCheckText);

        if (matches.Count <= 0)
        {
            return null;
        }
        
        matchedText = labelTextOption.Clone(labelTextOption.Text);

        foreach (var match in matches.AsQueryable())
        {
            labelStartPageNumber = lineForPosition.PageNumber;
            labelEndPageNumber = lineForPosition.PageNumber;

            labelStartLineNumber = lineForPosition.LineNumber;
            labelEndLineNumber = lineForPosition.LineNumber;
            
            labelStartCharIndex = lineForPosition.Text.IndexOf(
                match.Value,
                StringComparison.OrdinalIgnoreCase);
            
            labelEndCharIndex = labelStartCharIndex + match.Value.Length;
            
            if (labelStartCharIndex is -1 or 0)
            {
                return true;
            }

            var previousChar = lineForPosition.Text[labelStartCharIndex - 1];
            var firstChar = match.Value[0];
                        
            if (previousChar is ' ' or ',' or '.'
                || firstChar is ' ' or ',' or '.')
            {
                return true;
            }
        }

        return false;
    }

    private static bool LookingForStartOfBlock(string labelText)
    {
        return labelText.Equals(PositionConstants.StartOfBlockMarker);
    }

    private static bool ColumnStartsWithLabel(string columnText, string labelTextWithoutMarkers, ref bool? resultOut)
    {
        if (resultOut.HasValue)
        {
            return resultOut.Value;
        }
        
        var result = columnText.StartsWith(labelTextWithoutMarkers, StringComparison.OrdinalIgnoreCase);

        resultOut = result;
        return result;
    }
    
    /// <summary>
    /// A cheap check to make before LineContainsLabel, as hardly any line has the label on it. False means
    /// LineContainsLabel would definitely return false, true means it has to be called to find out
    /// </summary>
    /// <param name="lineText"></param>
    /// <param name="lineAndNextLineText">The line and the one after it, joined by a space, as a label can wrap</param>
    /// <param name="labelTextOptions"></param>
    /// <param name="position"></param>
    /// <param name="lineIndex"></param>
    /// <param name="howManyLinesTotal"></param>
    /// <returns></returns>
    public static bool LineMightContainLabel(
        string lineText,
        string lineAndNextLineText,
        IReadOnlyList<TextToMatch> labelTextOptions,
        LabelPosition position,
        int lineIndex,
        int howManyLinesTotal)
    {
        var isLastLine = lineIndex == howManyLinesTotal - 1;

        if (position == LabelPosition.SplitAtLabel && isLastLine)
        {
            return true;
        }

        foreach (var labelTextOption in labelTextOptions)
        {
            if (labelTextOption.Regex != null)
            {
                if (labelTextOption.Regex.IsMatch(lineText))
                {
                    return true;
                }

                continue;
            }

            if (lineIndex == 0 && LookingForStartOfBlock(labelTextOption.Text))
            {
                return true;
            }

            var labelStartCharIndex = lineAndNextLineText.IndexOf(
                labelTextOption.TextWithoutMarkers,
                StringComparison.OrdinalIgnoreCase);

            if (labelStartCharIndex > -1 && labelStartCharIndex < lineText.Length)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// For this function to return true, a column or line must start with the text
    /// </summary>
    /// <param name="lineToCheck"></param>
    /// <param name="nextLineToContinueOnto"></param>
    /// <param name="lineForPosition"></param>
    /// <param name="labelTextOptions"></param>
    /// <param name="position"></param>
    /// <param name="lineIndex"></param>
    /// <param name="howManyLinesTotal"></param>
    /// <param name="matchedText"></param>
    /// <param name="labelStartPageNumber"></param>
    /// <param name="labelStartLineNumber"></param>
    /// <param name="labelStartCharIndex"></param>
    /// <param name="labelEndPageNumber"></param>
    /// <param name="labelEndLineNumber"></param>
    /// <param name="labelEndCharIndex"></param>
    /// <returns></returns>
    public static bool LineContainsLabel(
        DocumentLine lineToCheck,
        DocumentLine? nextLineToContinueOnto,
        DocumentLine lineForPosition,
        IReadOnlyList<TextToMatch>? labelTextOptions,
        LabelPosition position,
        int lineIndex,
        int howManyLinesTotal,
        out TextToMatch? matchedText,
        out int labelStartPageNumber,
        out int labelStartLineNumber,
        out int labelStartCharIndex,
        out int labelEndPageNumber,
        out int labelEndLineNumber,
        out int labelEndCharIndex)
    {
        matchedText = null;
        labelStartPageNumber = -1;
        labelStartLineNumber = -1;
        labelStartCharIndex = -1;
        labelEndPageNumber = -1;
        labelEndLineNumber = -1;
        labelEndCharIndex = -1;

        var labelHasNoTextToMatch = labelTextOptions == null;
        
        if (labelHasNoTextToMatch)
        {
            return true;
        }
        
        // Re-read wherever lineToCheck is reassigned below - its text changes there.
        var lineToCheckText = lineToCheck.Text;

        var combinedText = nextLineToContinueOnto != null ?
            $"{lineToCheckText} {nextLineToContinueOnto.Text}"
            : lineToCheckText;

        foreach (var labelTextOption in labelTextOptions!)
        {
            var labelText = labelTextOption.Text;

            if (labelTextOption.Regex != null)
            {
                var regexResult = LineContainsLabelRegex(
                    labelTextOption,
                    lineToCheckText,
                    lineForPosition,
                    ref matchedText,
                    ref labelStartPageNumber,
                    ref labelStartLineNumber,
                    ref labelStartCharIndex,
                    ref labelEndPageNumber,
                    ref labelEndLineNumber,
                    ref labelEndCharIndex);
                
                return regexResult.HasValue;
            }
            
            var labelTextWithoutMarkers = labelTextOption.TextWithoutMarkers;
            
            var combinedTextStartCharIndex = combinedText?.IndexOf(
                labelTextWithoutMarkers,
                StringComparison.OrdinalIgnoreCase);
            
            if (combinedTextStartCharIndex > -1)
            {
                var startsOnLine1 = combinedTextStartCharIndex < lineToCheckText.Length;

                if (!startsOnLine1)
                {
                    continue;
                }
                
                labelStartCharIndex = startsOnLine1
                    ? combinedTextStartCharIndex.Value
                    : combinedTextStartCharIndex.Value - lineToCheckText.Length;
                labelStartLineNumber = startsOnLine1
                    ? lineToCheck.LineNumber
                    : nextLineToContinueOnto!.LineNumber;
                labelStartPageNumber = startsOnLine1
                    ? lineToCheck.PageNumber
                    : nextLineToContinueOnto!.PageNumber;
                
                var combinedTextEndCharIndex = combinedTextStartCharIndex + labelTextWithoutMarkers.Length;
                var endsOnLine2 = combinedTextEndCharIndex > lineToCheckText.Length;

                labelEndCharIndex = endsOnLine2
                    ? combinedTextEndCharIndex.Value - lineToCheckText.Length - 1
                    : combinedTextEndCharIndex.Value;
                labelEndLineNumber = endsOnLine2
                    ? nextLineToContinueOnto!.LineNumber
                    : lineToCheck.LineNumber;
                labelEndPageNumber = endsOnLine2
                    ? nextLineToContinueOnto!.PageNumber
                    : lineToCheck.PageNumber;
                
                if (startsOnLine1 && endsOnLine2)
                {
                    lineToCheck = lineToCheck.Clone();
                    lineToCheck.Columns.AddRange(nextLineToContinueOnto!.Columns);
                    lineToCheckText = lineToCheck.Text;
                }
                
                matchedText = labelTextOption;
            }

            var isLastLine = lineIndex == howManyLinesTotal - 1;
            var isSplitAtLabelAndLast = position == LabelPosition.SplitAtLabel && isLastLine;

            // Every check below needs the label text to be somewhere in the line, other than these two
            if (combinedTextStartCharIndex == -1
                && !isSplitAtLabelAndLast
                && !LookingForStartOfBlock(labelText))
            {
                matchedText = null;
                continue;
            }

            if (LookingForStartOfBlock(labelText))
            {
                var isFirstLine = lineIndex == 0;
                
                if (!isFirstLine)
                {
                    continue;
                }
                
                labelStartCharIndex = 0;
                labelStartLineNumber = lineToCheck.LineNumber;
                labelStartPageNumber = lineToCheck.PageNumber;
                labelEndCharIndex = 0;
                labelEndLineNumber = lineToCheck.LineNumber;
                labelEndPageNumber = lineToCheck.PageNumber;
                
                matchedText = labelTextOption;
                return true;
            }
            
            var mustContainEndOfColumnMarker = labelText.Contains(PositionConstants.EndOfColumnMarker);
            var mustContainEndOfLineMarker = labelText.Contains(PositionConstants.EndOfLineMarker);

            // No special conditions
            if (!string.IsNullOrEmpty(matchedText?.Text)
                && !mustContainEndOfColumnMarker
                && !mustContainEndOfLineMarker
                && labelTextOption is { ColumnMustStartWith: false, LineMustStartWith: false }
                && !isSplitAtLabelAndLast)
            {
                return true;
            }

            matchedText = null;
            
            var labelTextWithSpaceBefore = $" {labelText}";
            var labelTextWithAsteriskBefore = $"*{labelText}";            
            
            var lineStartsWithLabel =  lineToCheckText.StartsWith(labelTextWithoutMarkers, StringComparison.OrdinalIgnoreCase)
                || lineToCheckText.StartsWith(labelTextWithSpaceBefore, StringComparison.OrdinalIgnoreCase) // Might be redundant because of the way wr trim
                || lineToCheckText.StartsWith(labelTextWithAsteriskBefore, StringComparison.OrdinalIgnoreCase);
            
            var lineEndsWithLabel =
                lineToCheckText.EndsWith(labelTextWithoutMarkers, StringComparison.OrdinalIgnoreCase);
            
            foreach (var column in lineToCheck.Columns)
            {
                var columnStartsWithLabel = (bool?)null;

                var columnText = column.Text;

                if (mustContainEndOfColumnMarker)
                {
                    var columnEndsWithMarker = columnText.EndsWith(
                        labelTextWithoutMarkers,
                        StringComparison.OrdinalIgnoreCase);
                    
                    if (columnEndsWithMarker)
                    {
                        if (labelTextOption.ColumnMustStartWith)
                        {
                            if (ColumnStartsWithLabel(columnText, labelTextWithoutMarkers, ref columnStartsWithLabel))
                            {
                                matchedText = labelTextOption.Clone(labelTextWithoutMarkers);
                                return true;
                            }
                        }
                        else if (labelTextOption.LineMustStartWith)
                        {
                            if (lineStartsWithLabel)
                            {
                                matchedText = labelTextOption.Clone(labelTextWithoutMarkers);
                                return true;
                            }
                        }
                        else
                        {
                            matchedText = labelTextOption.Clone(labelTextWithoutMarkers);
                            return true;                        
                        }
                    }
                }
                else if (mustContainEndOfLineMarker)
                {
                    if (lineEndsWithLabel)
                    {
                        if (labelTextOption.ColumnMustStartWith)
                        {
                            if (ColumnStartsWithLabel(columnText, labelTextWithoutMarkers, ref columnStartsWithLabel))
                            {
                                matchedText = labelTextOption.Clone(labelTextWithoutMarkers);
                                return true;
                            }
                        }
                        else if (labelTextOption.LineMustStartWith)
                        {
                            if (lineStartsWithLabel)
                            {
                                matchedText = labelTextOption.Clone(labelTextWithoutMarkers);
                                return true;
                            }
                        }
                        else
                        {
                            matchedText = labelTextOption.Clone(labelTextWithoutMarkers);
                            return true;                        
                        }
                    }
                }
                else
                {
                    if (labelTextOption.ColumnMustStartWith)
                    {
                        if (ColumnStartsWithLabel(columnText, labelTextWithoutMarkers, ref columnStartsWithLabel))
                        {
                            matchedText = labelTextOption;
                            return true;
                        }
                    }
                    else if (labelTextOption.LineMustStartWith)
                    {
                        if (lineStartsWithLabel)
                        {
                            matchedText = labelTextOption;
                            return true;
                        }
                    }
                    else if (lineStartsWithLabel
                        || lineEndsWithLabel
                        || ColumnStartsWithLabel(columnText, labelTextWithoutMarkers, ref columnStartsWithLabel)
                        || columnText.EndsWith(labelText, StringComparison.OrdinalIgnoreCase)
                        || columnText.Contains(labelTextWithSpaceBefore, StringComparison.OrdinalIgnoreCase)
                        || columnText.Contains(labelTextWithAsteriskBefore, StringComparison.OrdinalIgnoreCase))
                    {
                        matchedText = labelTextOption;
                        return true;
                    }
                }
            }
                
            if (isSplitAtLabelAndLast)
            {
                labelStartCharIndex = lineToCheckText.Length;
                labelStartLineNumber = lineToCheck.LineNumber;
                labelStartPageNumber = lineToCheck.PageNumber;
                labelEndCharIndex = lineToCheckText.Length;
                labelEndLineNumber = lineToCheck.LineNumber;
                labelEndPageNumber = lineToCheck.PageNumber;
                
                return true;
            }
        }
        
        return false;
    }
}