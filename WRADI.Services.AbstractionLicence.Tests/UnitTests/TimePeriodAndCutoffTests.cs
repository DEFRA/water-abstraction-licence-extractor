using WALE.ProcessFile.Core.Models;
using WRADI.Core.AbstractionLicence.Enums;
using WRADI.Core.AbstractionLicence.Models;
using WRADI.DocumentType.AbstractionLicence.Helpers;
using WRADI.Services.AbstractionLicence.Tests.Helper;

namespace WRADI.Services.AbstractionLicence.Tests.UnitTests;

// GetTimePeriod and GetTimeCutoff read the same text and divide it between them: a phrase naming
// both ends is a period, one naming a single boundary is a cutoff.
public class TimePeriodAndCutoffTests
{
    [Fact]
    public void WhenBothEndsAreNamed_ThenItIsASetPeriod()
    {
        var period = LimitPeriodHelper.GetTimePeriod(Match("1 April to 31 March"));

        Assert.NotNull(period);
        Assert.Equal("1 April", period.StartDate);
        Assert.Equal("31 March", period.EndDate);
        Assert.Equal(AbstractionPeriodType.SetPeriod, period.PeriodType);
        Assert.True(period.Inclusive);
        Assert.Equal((1, 4), (period.Start?.Day, period.Start?.Month));
        Assert.Equal((31, 3), (period.End?.Day, period.End?.Month));
        Assert.False(period.IsStartDateFlagged);
        Assert.False(period.IsEndDateFlagged);
    }

    [Theory]
    [InlineData("1 April and ending on 31 March")]
    [InlineData("beginning on 1 April to 31 March")]
    public void TheWordingIsNormalisedBeforeSplitting(string text)
    {
        var period = LimitPeriodHelper.GetTimePeriod(Match(text));

        Assert.NotNull(period);
        Assert.Equal("1 April", period.StartDate);
        Assert.Equal("31 March", period.EndDate);
    }

    [Theory]
    [InlineData("From 1 April")]
    [InlineData("Until 31 March")]
    [InlineData("Up to and including 31 March 2038")]
    [InlineData("beginning on 1 April")]
    [InlineData("1 April")]
    [InlineData("")]
    [InlineData("   ")]
    public void OneSidedOrUnparseableTextIsNotAPeriod(string text)
    {
        Assert.Null(LimitPeriodHelper.GetTimePeriod(Match(text)));
    }

    [Fact]
    public void ToString_UsesTheParsedDates()
    {
        var period = new TimePeriod
        {
            StartDate = "1st day of April",
            Start = new PartialDate { Day = 1, Month = 4 },
            End = new PartialDate { Day = 31, Month = 3 }
        };

        Assert.Equal("1 April to 31 March", period.ToString());
    }

    [Fact]
    public void ToString_UsesTheRawTextWhenADateDidNotParseCleanly()
    {
        var period = new TimePeriod
        {
            StartDate = "1 Apirl",
            Start = new PartialDate { Day = 1, UnparsedText = "Apirl" },
            EndDate = "31 March"
        };

        Assert.Equal("1 Apirl to 31 March", period.ToString());
    }

    [Fact]
    public void ToString_WhenOneSideIsMissing_ThenItIsShownAsNotAvailable()
    {
        Assert.Equal("1 April to N/A", new TimePeriod { StartDate = "1 April" }.ToString());
    }

    [Fact]
    public void ToString_WhenThereAreNoDates_ThenThePeriodTypeIsUsed()
    {
        Assert.Equal("PerYear", new TimePeriod { PeriodType = AbstractionPeriodType.PerYear }.ToString());
        Assert.Equal("N/A", new TimePeriod().ToString());
    }

    [Fact]
    public void WhenThereIsNoMatch_ThenThereIsNoPeriodAndNoCutoff()
    {
        Assert.Null(LimitPeriodHelper.GetTimePeriod(null));
        Assert.Null(LimitPeriodHelper.GetTimeCutoff(null));
    }

    [Theory]
    [InlineData("From 1 April to 31 October inclusive", "1 April", "31 October")]
    [InlineData("From 1 April to 30 September inclusive", "1 April", "30 September")]
    [InlineData("From 1 November to 31 March inclusive", "1 November", "31 March")]
    public void WhenAFromPhraseAlsoNamesAnEnd_ThenItIsARangeAndNotACutoff(
        string text,
        string expectedStart,
        string expectedEnd)
    {
        var period = LimitPeriodHelper.GetTimePeriod(Match(text));

        Assert.NotNull(period);
        Assert.Equal(expectedStart, period.StartDate);
        Assert.Equal(expectedEnd, period.EndDate);
        Assert.Null(LimitPeriodHelper.GetTimeCutoff(Match(text)));
    }

    [Theory]
    [InlineData("Between 1 June and 31 July inclusive", "1 June", "31 July")]
    [InlineData("Between 1 May and 30 September inclusive", "1 May", "30 September")]
    // The year qualifier is dropped with everything else past the date. It does say the period
    // crosses a year boundary, which these two fields cannot hold either way.
    [InlineData("Between 1 November in any one year and 31 March in the following year",
        "1 November", "31 March")]
    public void ABetweenPhraseIsARange(string text, string expectedStart, string expectedEnd)
    {
        var period = LimitPeriodHelper.GetTimePeriod(Match(text));

        Assert.NotNull(period);
        Assert.Equal(expectedStart, period.StartDate);
        Assert.Equal(expectedEnd, period.EndDate);
        Assert.Null(LimitPeriodHelper.GetTimeCutoff(Match(text)));
    }

    [Theory]
    [InlineData("Up to and including 31 March 2038")]
    [InlineData("Up to 31 March 2027")]
    [InlineData("For the purpose of trickle irrigation up to and including 31 March 2025")]
    public void AnUpperBoundIsACutoffAndNotAPeriod(string text)
    {
        Assert.Null(LimitPeriodHelper.GetTimePeriod(Match(text)));

        var cutoff = LimitPeriodHelper.GetTimeCutoff(Match(text));

        Assert.NotNull(cutoff);
        Assert.Equal(CutoffType.Upto, cutoff.CutoffType);
        Assert.DoesNotContain(" to ", cutoff.Date);
    }

    [Theory]
    [InlineData("as varied from time to time")]
    [InlineData("(from time to time) for the purpose")]
    [InlineData("subject to the provisions")]
    public void ProseIsNotARange(string text)
    {
        Assert.Null(LimitPeriodHelper.GetTimePeriod(Match(text)));
    }

    [Fact]
    public void AMonthWithoutADayIsStillADate()
    {
        var period = LimitPeriodHelper.GetTimePeriod(Match("From April to October inclusive"));

        Assert.NotNull(period);
        Assert.Equal("April", period.StartDate);
        Assert.Equal("October", period.EndDate);
        Assert.Null(period.Start?.Day);
        Assert.Equal(4, period.Start?.Month);
        Assert.Equal(10, period.End?.Month);
        Assert.Null(period.DateFlagReason);
    }

    [Fact]
    public void ADateDoesNotRunOnIntoTheRestOfTheClause()
    {
        var period = LimitPeriodHelper.GetTimePeriod(
            Match("Between 01 June and 31 July inclusive, abstraction shall not exceed 60,000"));

        Assert.NotNull(period);
        Assert.Equal("01 June", period.StartDate);
        Assert.Equal("31 July", period.EndDate);
    }

    [Fact]
    public void ACutoffDateDoesNotRunOnIntoTheRestOfTheClause()
    {
        var cutoff = LimitPeriodHelper.GetTimeCutoff(
            Match("Up to and including 31 March 2027, the aggregate quantity of water"));

        Assert.NotNull(cutoff);
        Assert.Equal("31 March 2027", cutoff.Date);
    }

    [Theory]
    [InlineData("From 1 April to 31 October inclusive")]
    [InlineData("Between 1 June and 31 July inclusive")]
    [InlineData("Up to and including 31 March 2038")]
    public void ACutoffDateNeverHoldsARange(string text)
    {
        var date = LimitPeriodHelper.GetTimeCutoff(Match(text))?.Date;

        Assert.DoesNotContain(" to ", date ?? string.Empty);
        Assert.DoesNotContain(" and ", date ?? string.Empty);
    }

    [Theory]
    [InlineData("From 1 April", CutoffType.From, "1 April")]
    [InlineData("Until 31 March", CutoffType.Upto, "31 March")]
    [InlineData("Up to and including 31 March", CutoffType.Upto, "31 March")]
    public void ASingleBoundaryBecomesACutoff(string text, CutoffType expectedType, string expectedDate)
    {
        var cutoff = LimitPeriodHelper.GetTimeCutoff(Match(text));

        Assert.NotNull(cutoff);
        Assert.Equal(expectedType, cutoff.CutoffType);
        Assert.Equal(expectedDate, cutoff.Date);
    }

    [Theory]
    [InlineData("1 April to 31 March")]
    [InlineData("beginning on 1 April")]
    [InlineData("")]
    public void TextNamingNoBoundaryIsNotACutoff(string text)
    {
        Assert.Null(LimitPeriodHelper.GetTimeCutoff(Match(text)));
    }

    [Theory]
    [InlineData("between 1 June and 31 July inclusive")]
    [InlineData("BETWEEN 1 JUNE AND 31 JULY INCLUSIVE")]
    public void TheWordingIsMatchedWhateverItsCase(string text)
    {
        Assert.NotNull(LimitPeriodHelper.GetTimePeriod(Match(text)));
    }

    // Both ends have to read as dates to make a range, but the one that does is kept as the
    // boundary it is rather than discarded with the other.
    [Theory]
    [InlineData("From 1 April to the end of the season")]
    [InlineData("Between 1 April and such date as the Agency may specify")]
    public void ARangeWithAVagueEndKeepsTheStartAsALowerBound(string text)
    {
        Assert.Null(LimitPeriodHelper.GetTimePeriod(Match(text)));

        var cutoff = LimitPeriodHelper.GetTimeCutoff(Match(text));

        Assert.NotNull(cutoff);
        Assert.Equal(CutoffType.From, cutoff.CutoffType);
        Assert.Equal("1 April", cutoff.Date);
    }

    [Fact]
    public void ARangeWithAVagueStartKeepsTheEndAsAnUpperBound()
    {
        var cutoff = LimitPeriodHelper.GetTimeCutoff(
            Match("From such date as the Agency may specify to 31 October"));

        Assert.NotNull(cutoff);
        Assert.Equal(CutoffType.Upto, cutoff.CutoffType);
        Assert.Equal("31 October", cutoff.Date);
    }

    // Neither end readable is still nothing
    [Fact]
    public void ARangeWithNeitherEndReadableIsNothing()
    {
        Assert.Null(LimitPeriodHelper.GetTimePeriod(Match("as varied from time to time")));
        Assert.Null(LimitPeriodHelper.GetTimeCutoff(Match("as varied from time to time")));
    }

    [Fact]
    public void ABetweenPhraseNamingThreeThingsIsNotARange()
    {
        Assert.Null(LimitPeriodHelper.GetTimePeriod(
            Match("Between 1 April and 30 June and 1 September")));
    }

    [Theory]
    [InlineData("1 April to 31 March")]
    [InlineData("From 1 April to 31 March inclusive")]
    public void ARangeIsInclusiveWhetherOrNotTheWordAppears(string text)
    {
        Assert.True(LimitPeriodHelper.GetTimePeriod(Match(text))?.Inclusive);
    }

    [Fact]
    public void ADateIsTrimmedWhetherOrNotTheClauseHasAComma()
    {
        var cutoff = LimitPeriodHelper.GetTimeCutoff(
            Match("Up to and including 31 March 2027 for the purpose of spray irrigation"));

        Assert.Equal("31 March 2027", cutoff?.Date);
    }

    [Theory]
    [InlineData("summary data from it to the Agency within 28 calendar days of 31 March in each year")]
    [InlineData("From the lined amenity pond")]
    [InlineData("Up to and including the sum of yearly abstraction totals")]
    public void ProseQuotingADateIsNotACutoff(string text)
    {
        Assert.Null(LimitPeriodHelper.GetTimeCutoff(Match(text)));
    }

    [Fact]
    public void ADateKeepsItsValueWhereTheArticlePrecedesIt()
    {
        var cutoff = LimitPeriodHelper.GetTimeCutoff(Match("Up to and including the 31 March 2031"));

        Assert.Equal("31 March 2031", cutoff?.Date);
    }

    private static LabelGroupResult Match(string text)
    {
        return LabelGroupResultBuilder.A().Saying(text).Build();
    }

    // Taken from periods held in stored licences, not invented.
    [Theory]
    [InlineData("1 April to 31 October \n6\nMAXIMUM QUANTITIES OF WATER TO BE ABSTRACTED",
        "1 April", "31 October")]
    [InlineData("1 April to 30 September \nPage 2 of 6\nLicence Serial No: AN/033/0046/012",
        "1 April", "30 September")]
    [InlineData("01 April 2016 to 31 March 2028 the maximum quantities of water the",
        "01 April 2016", "31 March 2028")]
    [InlineData("1 st November to 31 st March \n6\nMAXIMUM QUANTITIES", "1 st November", "31 st March")]
    public void APeriodStopsAtTheDate(string text, string expectedStart, string expectedEnd)
    {
        var period = LimitPeriodHelper.GetTimePeriod(Match(text));

        Assert.NotNull(period);
        Assert.Equal(expectedStart, period.StartDate);
        Assert.Equal(expectedEnd, period.EndDate);
        Assert.Null(period.DateFlagReason);
    }

    [Fact]
    public void AnAbbreviatedMonthWithoutADayIsStillADate()
    {
        var period = LimitPeriodHelper.GetTimePeriod(Match("From Apr to Oct inclusive"));

        Assert.NotNull(period);
        Assert.Equal(4, period.Start?.Month);
        Assert.Equal(10, period.End?.Month);
        Assert.Null(period.DateFlagReason);
    }

    [Fact]
    public void AnAbbreviatedDateDoesNotRunOnIntoTheRestOfTheClause()
    {
        var period = LimitPeriodHelper.GetTimePeriod(
            Match("1 Apr to 30 Sept. the maximum quantities of water the"));

        Assert.NotNull(period);
        Assert.Equal("1 Apr", period.StartDate);
        Assert.Equal("30 Sept", period.EndDate);
        Assert.Equal((30, 9), (period.End?.Day, period.End?.Month));
    }

    [Fact]
    public void AYearInAPeriodIsKept()
    {
        var period = LimitPeriodHelper.GetTimePeriod(
            Match("01 April 2016 to 31 March 2028 the maximum quantities of water the"));

        Assert.Equal(2016, period!.Start?.Year);
        Assert.Equal(2028, period.End?.Year);
    }

    [Theory]
    [InlineData("Up to and including 31 March 2031: \nThe aggregate quantity of water", "31 March 2031")]
    [InlineData("Until 31 March \n6\nMAXIMUM QUANTITIES", "31 March")]
    public void ACutoffStopsAtTheDate(string text, string expectedDate)
    {
        var cutoff = LimitPeriodHelper.GetTimeCutoff(Match(text));

        Assert.NotNull(cutoff);
        Assert.Equal(expectedDate, cutoff.Date);
    }

    [Fact]
    public void AStartOnlyPhraseStopsAtTheDate()
    {
        var cutoff = LimitPeriodHelper.GetTimeCutoff(Match("From 1 April \n5. PERIOD OF ABSTRACTION"));

        Assert.NotNull(cutoff);
        Assert.Equal("1 April", cutoff.Date);
    }
}
