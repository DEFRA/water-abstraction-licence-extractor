using WRADI.Core.AbstractionLicence.Models;

namespace WRADI.Core.AbstractionLicence.Helpers;

public static class PartialDateBackfillHelper
{
    public static void Backfill(Licence? licence)
    {
        if (licence == null)
        {
            return;
        }

        Backfill(licence.DefinitionOfYear);

        foreach (var period in licence.PeriodsOfAbstraction)
        {
            Backfill(period);
        }

        foreach (var group in licence.AbstractionLimits.Individual ?? [])
        {
            Backfill(group.TimePeriod);
        }

        foreach (var aggregate in licence.AbstractionLimits.Aggregates ?? [])
        {
            Backfill(aggregate.TimePeriod);
        }
    }

    public static void Backfill(TimePeriod? period)
    {
        if (period == null)
        {
            return;
        }

        period.Start ??= PartialDateParser.Parse(period.StartDate);
        period.End ??= PartialDateParser.Parse(period.EndDate);
    }
}
