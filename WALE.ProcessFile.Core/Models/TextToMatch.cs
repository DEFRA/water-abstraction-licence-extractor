using System.Text.RegularExpressions;
using WALE.ProcessFile.Core.Constants;

namespace WALE.ProcessFile.Core.Models;

public class TextToMatch(string text)
{
    public string Text { get; } = text;

    /// The text to look for on a line. Kept, as every label is checked against every line
    internal string TextWithoutMarkers => field ??= Text
        .Replace(PositionConstants.EndOfColumnMarker, string.Empty)
        .Replace(PositionConstants.EndOfLineMarker, string.Empty);

    public bool LineMustStartWith { get; init; }
    
    public bool ColumnMustStartWith { get; init; }
    
    public bool IfMultiplePreferLast { get; init; }
    
    public bool IfMultiplePreferLongest { get; init; }
    
    public bool ColumnMustHave2SequentialNumbers { get; set; }
    
    public bool RemoveWholeLine { get; init; }

    public int InstanceNumber { get; init; } = 1;
    
    public Regex? Regex { get; init; }
    
    public bool ExceptWhenInsideWord { get; set; }
    
    public bool SingleLinePerItem { get; set; }

    public TextToMatch Clone(string textToSet)
    {
        return new TextToMatch(textToSet)
        {
            LineMustStartWith = LineMustStartWith,
            ColumnMustStartWith = ColumnMustStartWith,
            IfMultiplePreferLast = IfMultiplePreferLast,
            IfMultiplePreferLongest = IfMultiplePreferLongest,
            ColumnMustHave2SequentialNumbers = ColumnMustHave2SequentialNumbers,
            RemoveWholeLine = RemoveWholeLine,
            InstanceNumber = InstanceNumber,
            Regex = Regex,
            ExceptWhenInsideWord = ExceptWhenInsideWord,
            SingleLinePerItem = SingleLinePerItem
        };
    }
}