using WRADI.Core.AbstractionLicence.Models;
using WRADI.DocumentType.AbstractionLicence.Helpers;

namespace WRADI.Services.AbstractionLicence.Tests.UnitTests;

// The parser keeps whatever it can read; PartialDate.GetProblems says what is wrong with it.
public class PartialDateParserTests
{
    [Theory]
    [InlineData("1 April", 1, 4, null)]
    [InlineData("01 June", 1, 6, null)]
    [InlineData("1st April", 1, 4, null)]
    [InlineData("1 st November", 1, 11, null)]
    [InlineData("31 MARCH", 31, 3, null)]
    [InlineData("01 April 2016", 1, 4, 2016)]
    [InlineData("29 February", 29, 2, null)]
    [InlineData("31 March.", 31, 3, null)]
    public void WhenTheTextIsADate_ThenEveryPartIsReadAndThereAreNoProblems(
        string text, int? day, int? month, int? year)
    {
        var date = PartialDateParser.Parse(text);

        Assert.NotNull(date);
        Assert.Equal(day, date.Day);
        Assert.Equal(month, date.Month);
        Assert.Equal(year, date.Year);
        Assert.Null(date.UnparsedText);
        Assert.Empty(date.GetProblems());
    }

    [Theory]
    [InlineData("1 Jan", 1, 1)]
    [InlineData("28 Feb", 28, 2)]
    [InlineData("31 Mar", 31, 3)]
    [InlineData("1 Apr.", 1, 4)]
    [InlineData("1 Jun", 1, 6)]
    [InlineData("31 Jul", 31, 7)]
    [InlineData("31 AUG", 31, 8)]
    [InlineData("30 Sep", 30, 9)]
    [InlineData("30 Sept", 30, 9)]
    [InlineData("1st Oct", 1, 10)]
    [InlineData("30 Nov", 30, 11)]
    [InlineData("31 dec", 31, 12)]
    public void WhenTheMonthIsAbbreviated_ThenItIsRead(string text, int day, int month)
    {
        var date = PartialDateParser.Parse(text);

        Assert.NotNull(date);
        Assert.Equal(day, date.Day);
        Assert.Equal(month, date.Month);
        Assert.Empty(date.GetProblems());
    }

    [Theory]
    [InlineData("1 Marine")]
    [InlineData("1 Ju")]
    public void WhenAWordOnlyStartsLikeAMonth_ThenItIsNotAMonth(string text)
    {
        var date = PartialDateParser.Parse(text);

        Assert.Null(date!.Month);
        Assert.NotNull(date.UnparsedText);
    }

    [Theory]
    [InlineData("November")]
    [InlineData("APRIL")]
    [InlineData("Nov")]
    public void WhenTheTextIsOnlyAMonth_ThenItHasNoDayAndNoProblems(string text)
    {
        var date = PartialDateParser.Parse(text);

        Assert.NotNull(date);
        Assert.Null(date.Day);
        Assert.NotNull(date.Month);
        Assert.Empty(date.GetProblems());
    }

    [Fact]
    public void WhenTheMonthIsMisspelt_ThenTheRestIsKeptAndTheWordIsUnparsed()
    {
        var date = PartialDateParser.Parse("1 Apirl 2016");

        Assert.NotNull(date);
        Assert.Equal(1, date.Day);
        Assert.Null(date.Month);
        Assert.Equal(2016, date.Year);
        Assert.Equal("Apirl", date.UnparsedText);
        Assert.Equal(["no month recognised", "unrecognised text 'Apirl'"], date.GetProblems());
    }

    [Fact]
    public void WhenWordsFollowTheDate_ThenTheDateIsReadAndTheWordsAreUnparsed()
    {
        var date = PartialDateParser.Parse("1 April onwards");

        Assert.NotNull(date);
        Assert.Equal(1, date.Day);
        Assert.Equal(4, date.Month);
        Assert.Equal("onwards", date.UnparsedText);
        Assert.Equal(["unrecognised text 'onwards'"], date.GetProblems());
    }

    [Fact]
    public void WhenMayIsPartOfASentence_ThenItIsReadButTheRestIsUnparsed()
    {
        var date = PartialDateParser.Parse("such date as the Agency may specify");

        Assert.NotNull(date);
        Assert.Equal(5, date.Month);
        Assert.Equal("such date as the Agency specify", date.UnparsedText);
        Assert.NotEmpty(date.GetProblems());
    }

    [Fact]
    public void WhenTheDayIsPastTheEndOfTheMonth_ThenItIsKeptAndIsAProblem()
    {
        var date = PartialDateParser.Parse("31 April");

        Assert.NotNull(date);
        Assert.Equal(31, date.Day);
        Assert.Equal(4, date.Month);
        Assert.Equal(["April has no day 31"], date.GetProblems());
    }

    [Fact]
    public void WhenTheYearIsNotALeapYear_Then29FebruaryIsAProblem()
    {
        var date = PartialDateParser.Parse("29 February 2023");

        Assert.Equal(["February 2023 has no day 29"], date!.GetProblems());
    }

    [Fact]
    public void WhenTheDayIsNotADayOfAnyMonth_ThenItIsAProblem()
    {
        var date = PartialDateParser.Parse("45 June");

        Assert.Equal(["day 45 is not between 1 and 31"], date!.GetProblems());
    }

    [Fact]
    public void WhenTwoMonthsAreNamed_ThenTheSecondIsUnparsed()
    {
        var date = PartialDateParser.Parse("1 April March");

        Assert.Equal(4, date!.Month);
        Assert.Equal("March", date.UnparsedText);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void WhenThereIsNoText_ThenThereIsNoDate(string? text)
    {
        Assert.Null(PartialDateParser.Parse(text));
    }

    [Fact]
    public void WhenBothDatesRead_ThenThePeriodIsNotFlagged()
    {
        var period = new TimePeriod
        {
            StartDate = "1 April",
            EndDate = "31 March",
            Start = PartialDateParser.Parse("1 April"),
            End = PartialDateParser.Parse("31 March")
        };

        Assert.False(period.IsStartDateFlagged);
        Assert.False(period.IsEndDateFlagged);
        Assert.Null(period.DateFlagReason);
    }

    [Fact]
    public void WhenTextHasNoDate_ThenThePeriodIsFlagged()
    {
        var period = new TimePeriod { StartDate = "1 April", EndDate = "31 March" };

        Assert.True(period.IsStartDateFlagged);
        Assert.True(period.IsEndDateFlagged);
        Assert.Equal("Start date '1 April': could not be read as a date; "
                     + "End date '31 March': could not be read as a date",
            period.DateFlagReason);
    }

    [Fact]
    public void WhenThereIsNeitherTextNorDate_ThenThePeriodIsNotFlagged()
    {
        var period = new TimePeriod();

        Assert.False(period.IsStartDateFlagged);
        Assert.False(period.IsEndDateFlagged);
        Assert.Null(period.DateFlagReason);
    }

    [Fact]
    public void WhenOnlyOneEndHasProblems_ThenOnlyThatEndIsFlagged()
    {
        var period = new TimePeriod
        {
            StartDate = "1 April",
            EndDate = "31 April",
            Start = PartialDateParser.Parse("1 April"),
            End = PartialDateParser.Parse("31 April")
        };

        Assert.False(period.IsStartDateFlagged);
        Assert.True(period.IsEndDateFlagged);
        Assert.Equal("End date '31 April': April has no day 31", period.DateFlagReason);
    }
}
