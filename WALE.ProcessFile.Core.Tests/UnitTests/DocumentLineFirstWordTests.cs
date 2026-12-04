using WALE.ProcessFile.Core.Constants;
using WALE.ProcessFile.Core.Models;

namespace WALE.ProcessFile.Core.Tests.UnitTests;

public class DocumentLineFirstWordTests
{
    [Fact]
    public void WhenTheLineHasNoColumns_ThenThereIsNoFirstWord()
    {
        var line = new DocumentLine();

        Assert.Null(line.FirstWordOrNull());
    }

    [Fact]
    public void WhenTheFirstColumnHasNoWords_ThenThereIsNoFirstWord()
    {
        var line = Line(new DocumentLineColumn([]));

        Assert.Null(line.FirstWordOrNull());
    }

    [Fact]
    public void WhenTheFirstColumnHasWords_ThenTheFirstOfThemIsReturned()
    {
        var line = Line(new DocumentLineColumn([Word("first"), Word("second")]));

        Assert.Equal("first", line.FirstWordOrNull()?.Text);
    }

    [Fact]
    public void WhenOnlyALaterColumnHasWords_ThenThereIsNoFirstWord()
    {
        var line = Line(new DocumentLineColumn([]), new DocumentLineColumn([Word("second")]));

        Assert.Null(line.FirstWordOrNull());
    }

    private static DocumentLine Line(params DocumentLineColumn[] columns)
    {
        return new DocumentLine(
            1,
            1,
            columns.ToList(),
            PositionConstants.UnknownCoordinate,
            PositionConstants.UnknownCoordinate,
            PositionConstants.UnknownCoordinate,
            PositionConstants.UnknownCoordinate);
    }

    private static DocumentLineWord Word(string text)
    {
        return new DocumentLineWord(text, null, PositionConstants.UnknownCoordinates, null);
    }
}
