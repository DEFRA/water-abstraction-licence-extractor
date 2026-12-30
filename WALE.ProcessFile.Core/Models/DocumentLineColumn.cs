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

            var length = words.Count - 1;

            foreach (var word in words)
            {
                length += word.Text.Length;
            }

            return string.Create(length, words, static (span, wordsToJoin) =>
            {
                var position = 0;

                for (var index = 0; index < wordsToJoin.Count; index++)
                {
                    if (index > 0)
                    {
                        span[position++] = ' ';
                    }

                    var wordText = wordsToJoin[index].Text;
                    wordText.CopyTo(span[position..]);
                    position += wordText.Length;
                }
            });
        }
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
        
        var inputTextWords = TextToWords(inputText, null);
        var inputWordsTrimmed = FormattingHelper.TrimFormatting(inputWords.ToList());

        // The following 2 should reflect each other
        var inputWordsCopy = inputWords.ToList();
        var inputWordsTrimmedCopy = inputWordsTrimmed.ToList();
        
        var outputWords = new List<DocumentLineWord>();
        
        foreach (var inputTextWord in inputTextWords)
        {
            var isFirstWord = inputTextWords[0] == inputTextWord;
            var isLastWord = inputTextWords.Last() == inputTextWord;

            var inputTextWordTrimmedText = FormattingHelper.TrimFormatting(
                inputTextWord.Text,
                isFirstWord,
                isLastWord);

            if (string.IsNullOrEmpty(inputTextWordTrimmedText))
            {
                continue;
            }

            var position = inputWordsTrimmedCopy.FindIndex(lw =>
                lw.Text.Contains(inputTextWordTrimmedText, StringComparison.OrdinalIgnoreCase));
                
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
            var startPos = inputWordsCopy[position].Text.IndexOf(inputTextWord.Text, StringComparison.OrdinalIgnoreCase);

            if (startPos == -1)
            {
                position = inputWordsCopy.FindIndex(
                    lw => lw.Text.StartsWith(inputTextWord.Text, StringComparison.OrdinalIgnoreCase)
                          || lw.Text.EndsWith(inputTextWord.Text, StringComparison.OrdinalIgnoreCase));

                if (position == -1)
                {
                    if (!throwIfMissing)
                    {
                        return outputWords;
                    }

                    throw new Exception("Issue (1) with difference between punctuation and none-punctuation versions");
                }

                startPos = inputWordsCopy[position].Text.IndexOf(inputTextWord.Text, StringComparison.OrdinalIgnoreCase);

                if (startPos == -1)
                {
                    if (!throwIfMissing)
                    {
                        return outputWords;
                    }

                    throw new Exception("Issue (2) with difference between punctuation and none-punctuation versions");
                }
            }
            
            var substring = inputWordsCopy[position].Text.Substring(startPos, inputTextWord.Text.Length);

            var inputWordsCopyClone = inputWordsCopy[position].Clone();
            inputWordsCopyClone.Text = substring;
            
            outputWords.Add(inputWordsCopyClone);
            
            inputWordsCopy = inputWordsCopy.Slice(position + 1, inputWordsCopy.Count - position - 1);
            inputWordsTrimmedCopy = inputWordsTrimmedCopy.Slice(position + 1, inputWordsTrimmedCopy.Count - position - 1);
        }

        var outputWordsText = string.Join(' ', outputWords.Select(w => w.Text));
        var outputWordsTextTrimmed = FormattingHelper.TrimFormatting(outputWordsText, true, true);

        if (throwIfMissing)
        {
            System.Diagnostics.Debug.Assert(
                inputTextTrimmed.Equals(outputWordsTextTrimmed, StringComparison.OrdinalIgnoreCase),
                $"Words are different between;\n\n(Input)  - {inputText}\n(Output) - {outputWordsTextTrimmed}");
        }

        return outputWords;
    }
}