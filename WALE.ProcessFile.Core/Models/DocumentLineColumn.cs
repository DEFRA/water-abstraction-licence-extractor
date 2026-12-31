using System.Text.Json.Serialization;
using WALE.ProcessFile.Core.Constants;
using WALE.ProcessFile.Core.Helpers;

namespace WALE.ProcessFile.Core.Models;

public class DocumentLineColumn
{
    public DocumentLineColumn(List<DocumentLineWord> words)
    {
        Words = words;
    }
    
    public DocumentLineColumn() : this([]) { }

    [JsonIgnore]
    public string Text
    {
        get
        {
            var words = Words;

            // Read many thousands of times per document, so avoid LINQ and intermediate buffers
            switch (words.Count)
            {
                case 0:
                    return string.Empty;
                case 1:
                    return words[0].Text;
            }

            return string.Create(TextLength(), this, static (span, column) => column.CopyTextTo(span));
        }
    }

    /// Same as Text.Length, without building the text
    internal int TextLength()
    {
        var length = Math.Max(Words.Count - 1, 0);

        foreach (var word in Words)
        {
            length += word.Text.Length;
        }

        return length;
    }

    /// Same as copying Text, without building the text. Returns its length
    internal int CopyTextTo(Span<char> destination)
    {
        var position = 0;

        for (var index = 0; index < Words.Count; index++)
        {
            if (index > 0)
            {
                destination[position++] = ' ';
            }

            var wordText = Words[index].Text;
            wordText.CopyTo(destination[position..]);
            position += wordText.Length;
        }

        return position;
    }

    /// Same as Text.Length > 0, without building the text
    public bool HasText() => Words.Count > 1 || (Words.Count == 1 && Words[0].Text.Length > 0);

    private List<DocumentLineWord>? _words;
    public List<DocumentLineWord> Words
    {
        get => _words!;
        set
        {
            foreach (var word in value)
            {
                if (word.Text.Contains(' '))
                {
                    throw new Exception($"Word cannot contain space ('{word.Text}')");
                }
            }
            
            _words = value;
        }
    }

    public double? OcrConfidence
    {
        get
        {
            var totalConfidence = 0.0;
            var anyHaveOcrConfidence = false;
            
            foreach (var word in Words)
            {
                if (word.OcrConfidence == null)
                {
                    continue;
                }
                
                totalConfidence += word.OcrConfidence.Value;
                anyHaveOcrConfidence = true;
            }

            if (!anyHaveOcrConfidence)
            {
                return null;
            }
            
            var averageConfidence = totalConfidence / Words.Count;
            return averageConfidence;
        }
    }
    
    public DocumentLineColumn Clone()
    {
        // TODO replace with a source generator
        
        return new DocumentLineColumn(Words.Select(w => w.Clone()).ToList());
    }

    public DocumentLine AsDocumentLine(DocumentLine line)
    {
        return new DocumentLine
        {
            LineNumber = line.LineNumber,
            PageNumber = line.PageNumber,
            Columns = [this]
        };
    }
    
    public static List<DocumentLineWord> TextToWords(
        string text,
        double? ocrConfidence,
        DocumentLineWordCoordinates? coordinates = null)
    {
        return text
            .Split(' ')
            .Select(word =>
                new DocumentLineWord(
                    word,
                    ocrConfidence,
                    coordinates ?? PositionConstants.UnknownCoordinates,
                    null))
            .ToList();
    }

    public static List<DocumentLineWord> FilterWordsFromText(
        List<DocumentLineWord> inputWords,
        string inputText,
        bool throwIfMissing = false)
    {
        var inputTextTrimmed = FormattingHelper.TrimFormatting(inputText, true, true);
        
        if (string.IsNullOrEmpty(inputTextTrimmed))
        {
            return [];
        }
        
        var inputTextWords = inputText.Split(' ');

        // Punctuation is only trimmed from the outside of the first and last words
        var inputWordsTrimmed = inputWords
            .Select(word => word == inputWords[0] || word == inputWords[^1]
                ? FormattingHelper.TrimFormatting(word.Text, word == inputWords[0], word == inputWords[^1])!
                : word.Text)
            .ToArray();

        // Where to look from, being the word after the last one found
        var startIndex = 0;
        
        var outputWords = new List<DocumentLineWord>();
        
        for (var index = 0; index < inputTextWords.Length; index++)
        {
            var isFirstWord = index == 0;
            var isLastWord = index == inputTextWords.Length - 1;
            var inputTextWord = inputTextWords[index].Trim();

            var inputTextWordTrimmedText = FormattingHelper.TrimFormatting(
                inputTextWord,
                isFirstWord,
                isLastWord);

            if (string.IsNullOrEmpty(inputTextWordTrimmedText))
            {
                continue;
            }

            var position = Array.FindIndex(inputWordsTrimmed, startIndex, text =>
                text.Contains(inputTextWordTrimmedText, StringComparison.OrdinalIgnoreCase));
                
            if (position == -1)
            {
                if (!throwIfMissing)
                {
                    return outputWords;
                }
                
                var inputWordsForDisplay = string.Join(' ', inputWords.Select(iw => iw.Text));
                throw new Exception($"Words don't contain input text '{inputTextWordTrimmedText}';\n\nWords - '{inputWordsForDisplay}'\nText  - '{inputText}'");
            }

            // Use the none punctuation fixed versions from now
            var startPos = inputWords[position].Text.IndexOf(inputTextWord, StringComparison.OrdinalIgnoreCase);

            if (startPos == -1)
            {
                position = inputWords.FindIndex(
                    startIndex,
                    lw => lw.Text.StartsWith(inputTextWord, StringComparison.OrdinalIgnoreCase)
                          || lw.Text.EndsWith(inputTextWord, StringComparison.OrdinalIgnoreCase));

                if (position == -1)
                {
                    if (!throwIfMissing)
                    {
                        return outputWords;
                    }

                    throw new Exception("Issue (1) with difference between punctuation and none-punctuation versions");
                }

                startPos = inputWords[position].Text.IndexOf(inputTextWord, StringComparison.OrdinalIgnoreCase);

                if (startPos == -1)
                {
                    if (!throwIfMissing)
                    {
                        return outputWords;
                    }

                    throw new Exception("Issue (2) with difference between punctuation and none-punctuation versions");
                }
            }
            
            var outputWord = inputWords[position].Clone();
            outputWord.Text = outputWord.Text.Substring(startPos, inputTextWord.Length);
            
            outputWords.Add(outputWord);
            startIndex = position + 1;
        }

        if (throwIfMissing)
        {
            var outputWordsText = string.Join(' ', outputWords.Select(w => w.Text));
            var outputWordsTextTrimmed = FormattingHelper.TrimFormatting(outputWordsText, true, true);

            System.Diagnostics.Debug.Assert(
                inputTextTrimmed.Equals(outputWordsTextTrimmed, StringComparison.OrdinalIgnoreCase),
                $"Words are different between;\n\n(Input)  - {inputText}\n(Output) - {outputWordsTextTrimmed}");
        }

        return outputWords;
    }
}