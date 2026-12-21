using WALE.ProcessFile.Core.Models;
using WRADI.DocumentType.AbstractionLicence.Converters;

namespace WRADI.Services.AbstractionLicence.Tests.UnitTests;

/// <summary>
/// 2/27/24/007 and 2/27/22/128 say "Schedule A ... shall expire on ... Thereafter, Schedule B
/// shall ...", and Schedule B's quantity block was being read as a clause in force.
/// </summary>
public class FutureScheduleClauseTests
{
    private static LabelGroupResult At(int page, int line, string? groupName = null) =>
        new() { LabelStartPageNumber = page, LabelStartLineNumber = line, LabelGroupName = groupName };

    [Fact]
    public void TheFutureScheduleStartsWhereItsSectionMatched()
    {
        var start = AbstractionLicenceSchemaConverter.FutureScheduleStart(
            [At(4, 4, "ScheduleOfConditionsA"), At(8, 3, "ScheduleOfConditionsB")]);

        Assert.Equal(8003, start);
    }

    [Fact]
    public void ALicenceWithOneScheduleHasNoBoundary()
    {
        var start = AbstractionLicenceSchemaConverter.FutureScheduleStart(
            [At(4, 4, "ScheduleOfConditionsA")]);

        Assert.Equal(int.MaxValue, start);
    }

    [Fact]
    public void AClauseAfterTheBoundaryIsNotInForce()
    {
        Assert.True(AbstractionLicenceSchemaConverter.IsInFutureSchedule(At(8, 20), 8003));
    }

    [Fact]
    public void AClauseBeforeTheBoundaryIsInForce()
    {
        Assert.False(AbstractionLicenceSchemaConverter.IsInFutureSchedule(At(5, 5), 8003));
    }

    [Fact]
    public void WithNoBoundaryEveryClauseIsInForce()
    {
        Assert.False(AbstractionLicenceSchemaConverter.IsInFutureSchedule(At(8, 20), int.MaxValue));
    }
}
