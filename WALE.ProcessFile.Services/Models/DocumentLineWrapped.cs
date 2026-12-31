using WALE.ProcessFile.Core.Models;

namespace WALE.ProcessFile.Services.Models;

public class DocumentLineWrapped
{
    public DocumentLine? Line { get; init; }
    public int Index { get; init; }

    private string? _text;
    private string? _textWithNextLine;

    /// The line's text, kept as every label is checked against every line. DropTextCache must be called after
    /// anything that could have changed a line's words
    public string Text => _text ??= Line!.Text;

    /// The text of this line and the one after it, joined by a space
    public string TextWithNextLine(IReadOnlyList<DocumentLineWrapped> lines)
    {
        return _textWithNextLine ??= Index + 1 < lines.Count
            ? $"{Text} {lines[Index + 1].Text}"
            : Text;
    }

    public static void DropTextCache(IReadOnlyList<DocumentLineWrapped>? lines)
    {
        foreach (var line in lines ?? [])
        {
            line._text = null;
            line._textWithNextLine = null;
        }
    }

    public IReadOnlyList<DocumentLine> PreviousLines(IReadOnlyList<DocumentLineWrapped> lines, LabelToMatch label)
    {
        return GetPreviousLines(lines, Index, label.PreviousLinesToFetch);
    }

    public IReadOnlyList<DocumentLine> NextLines(IReadOnlyList<DocumentLineWrapped> lines, LabelToMatch label)
    {
        return GetNextLines(lines, Index, label.NextLinesToFetch);
    }
    
    private static IReadOnlyList<DocumentLine> GetPreviousLines(IReadOnlyList<DocumentLineWrapped> lines, int startIndex, int numberToTake)
    {
        var newIndex = startIndex - 1;
        var returnList = new List<DocumentLine>();
        var count = 0;

        while (newIndex >= 0 && count++ < numberToTake)
        {
            var line = lines[newIndex];

            returnList.Add(line.Line!);
            newIndex -= 1;
        }

        return returnList;
    }
    
    private static IReadOnlyList<DocumentLine>? GetNextLines(
        IReadOnlyList<DocumentLineWrapped>? lines,
        int index,
        int n)
    {
        if (lines == null)
        {
            return null;
        }
        
        var newIndex = index + 1;
        var returnList = new List<DocumentLine>();
        var count = 0;
        
        while (newIndex < lines.Count && count++ < n)
        {
            var line = lines[newIndex];
            
            returnList.Add(line.Line!);
            newIndex += 1;
        }

        return returnList;
    }
    
    public static List<DocumentLineWrapped>? WrapLines(IReadOnlyList<DocumentLine>? lines, bool clone)
    {
        return lines?.Select((line, index) => new DocumentLineWrapped
            {
                Line = line.Clone(),
                Index = index
            })
            .ToList();
    }
}