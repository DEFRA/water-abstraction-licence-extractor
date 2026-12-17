using WRADI.Core.AbstractionLicence.Models;
using PartialDateBackfillHelper = WRADI.Core.AbstractionLicence.Helpers.PartialDateBackfillHelper;

namespace WRADI.Services.AbstractionLicence.Tests.UnitTests;

// Licences stored before TimePeriods carried typed dates are given them on load.
public class PartialDateBackfillHelperTests
{
    [Fact]
    public void WhenAPeriodHasTextButNoDates_ThenTheTextIsRead()
    {
        var period = new TimePeriod { StartDate = "1 April", EndDate = "31 March" };

        PartialDateBackfillHelper.Backfill(period);

        Assert.Equal((1, 4), (period.Start?.Day, period.Start?.Month));
        Assert.Equal((31, 3), (period.End?.Day, period.End?.Month));
    }

    [Fact]
    public void WhenAPeriodAlreadyHasDates_ThenTheyAreKept()
    {
        // A verification's correction of text the parser could not read
        var corrected = new PartialDate { Day = 1, Month = 4 };
        var period = new TimePeriod { StartDate = "1 Apirl", EndDate = "31 March", Start = corrected };

        PartialDateBackfillHelper.Backfill(period);

        Assert.Same(corrected, period.Start);
        Assert.Equal(3, period.End?.Month);
    }

    [Fact]
    public void WhenAPeriodHasNoText_ThenItHasNoDates()
    {
        var period = new TimePeriod { StartDate = "  " };

        PartialDateBackfillHelper.Backfill(period);

        Assert.Null(period.Start);
        Assert.Null(period.End);
        Assert.Null(period.DateFlagReason);
    }

    [Fact]
    public void WhenTheTextDoesNotRead_ThenWhatWasReadIsKeptAndFlagged()
    {
        var period = new TimePeriod { StartDate = "1 Apirl", EndDate = "31 March" };

        PartialDateBackfillHelper.Backfill(period);

        Assert.Equal(1, period.Start?.Day);
        Assert.True(period.IsStartDateFlagged);
    }

    [Fact]
    public void WhenALicenceIsBackfilled_ThenEveryPeriodItHoldsIsRead()
    {
        var licence = new Licence
        {
            DefinitionOfYear = new DefinitionOfYear { StartDate = "1 April", EndDate = "31 March" },
            PeriodsOfAbstraction = [new PeriodOfAbstraction { StartDate = "1 November", EndDate = "31 March" }],
            AbstractionLimits = new AbstractionLimits
            {
                Individual = [new AbstractionLimitGroup { TimePeriod = new TimePeriod { StartDate = "April", EndDate = "October" } }],
                Aggregates = [new Aggregate { TimePeriod = new TimePeriod { StartDate = "1 Jun", EndDate = "30 Sept" } }]
            }
        };

        PartialDateBackfillHelper.Backfill(licence);

        Assert.Equal(4, licence.DefinitionOfYear.Start?.Month);
        Assert.Equal(11, licence.PeriodsOfAbstraction[0].Start?.Month);
        Assert.Equal(10, licence.AbstractionLimits.Individual![0].TimePeriod?.End?.Month);
        Assert.Equal(9, licence.AbstractionLimits.Aggregates![0].TimePeriod?.End?.Month);
    }

    [Fact]
    public void WhenALicenceHasNoPeriods_ThenNothingFails()
    {
        PartialDateBackfillHelper.Backfill(new Licence());
        PartialDateBackfillHelper.Backfill((Licence?)null);
        PartialDateBackfillHelper.Backfill((TimePeriod?)null);
    }
}
