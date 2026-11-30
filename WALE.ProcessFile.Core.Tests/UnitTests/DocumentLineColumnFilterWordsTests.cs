using WALE.ProcessFile.Core.Constants;
using WALE.ProcessFile.Core.Models;

namespace WALE.ProcessFile.Core.Tests.UnitTests;

public class DocumentLineColumnFilterWordsTests
{
    // "abc," trims to "abc" so the trimmed lookup succeeds, but the untrimmed word does not
    // contain, start with or end with "abc." - the punctuation-mismatch branch.
    private const string WordWithTrailingComma = "abc,";
    private const string TextWithTrailingFullStop = "abc.";

    [Fact]
    public void WhenThePunctuationVersionsDisagreeAndThrowingIsOff_ThenItReturnsWhatItHas()
    {
        var words = FilterWordsFromText(throwIfMissing: false);

        Assert.Empty(words);
    }

    [Fact]
    public void WhenThePunctuationVersionsDisagreeAndThrowingIsOn_ThenItThrows()
    {
        var exception = Assert.Throws<Exception>(() => FilterWordsFromText(throwIfMissing: true));

        Assert.Contains("punctuation", exception.Message);
    }

    [Fact]
    public void WhenThePunctuationVersionsAgree_ThenTheWordIsReturned()
    {
        var words = DocumentLineColumn.FilterWordsFromText(
            [Word(WordWithTrailingComma)],
            WordWithTrailingComma);

        Assert.Equal(WordWithTrailingComma, Assert.Single(words).Text);
    }

    private static List<DocumentLineWord> FilterWordsFromText(bool throwIfMissing)
    {
        return DocumentLineColumn.FilterWordsFromText(
            [Word(WordWithTrailingComma)],
            TextWithTrailingFullStop,
            throwIfMissing);
    }

    private static DocumentLineWord Word(string text)
    {
        return new DocumentLineWord(text, null, PositionConstants.UnknownCoordinates, null);
    }
}
