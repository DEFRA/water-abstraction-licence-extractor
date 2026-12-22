using WALE.ProcessFile.Core.Models;

namespace WRADI.DocumentType.AbstractionLicence.Helpers;

public static class FutureScheduleHelper
{
    // Schedule B takes effect when Schedule A expires, so its quantity block names fewer points
    // than the licence has, dragging the lowest named count down and promoting clauses with it.
    public static bool IsInFutureSchedule(LabelGroupResult clause, int futureScheduleStart)
    {
        return (clause.LabelStartPageNumber * 1000) + clause.LabelStartLineNumber
               >= futureScheduleStart;
    }

    public static int FutureScheduleStart(IReadOnlyList<LabelGroupResult> matches)
    {
        return matches
            .Where(match => match.LabelGroupName == "ScheduleOfConditionsB")
            .Select(match => (match.LabelStartPageNumber * 1000) + match.LabelStartLineNumber)
            .DefaultIfEmpty(int.MaxValue)
            .Min();
    }
}
