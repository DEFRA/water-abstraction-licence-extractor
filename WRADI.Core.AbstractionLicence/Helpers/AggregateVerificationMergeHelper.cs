using WALE.ProcessFile.Core.Helpers;
using WRADI.Core.AbstractionLicence.Models;

namespace WRADI.Core.AbstractionLicence.Helpers;

public static class AggregateVerificationMergeHelper
{
    public const string NoAggregatesSentinel = "None";

    public static (List<string> AggregateIds, List<Aggregate> Aggregates, List<LicenceSectionItemSummary> Summaries) Merge(
        IEnumerable<string>? scrapedIds,
        IEnumerable<Aggregate>? scrapedAggregates,
        IEnumerable<LicenceSectionVerification> verifications,
        int? processRunId)
    {
        var originalIds = (scrapedIds ?? []).ToList();
        var ids = originalIds.ToList();
        var scrapedAggregateList = (scrapedAggregates ?? []).ToList();
        var aggregates = scrapedAggregateList.ToList();
        var summaries = new List<LicenceSectionItemSummary>();

        foreach (var verification in VerificationMergeHelper.OrderVerifications(verifications))
        {
            VerificationMergeHelper.UpdateSectionSummaries(summaries, verification);

            if (VerificationMergeHelper.IsAutoOrRequestBusinessReview(verification.VerificationType))
            {
                continue;
            }

            var itemId = verification.LicenceSectionItemId!;

            if (itemId == NoAggregatesSentinel)
            {
                if (ids.Count > 0 || aggregates.Count > 0)
                {
                    FlagItemSummary(summaries, itemId, "'None' verification contradicted by existence of aggregates");
                    ids.Clear();
                    aggregates.Clear();

                    var staleItemIds = summaries
                        .Where(s => s.LicenceSectionItemId != NoAggregatesSentinel
                                    && s.CurrentVerificationType != "Removed")
                        .Select(s => s.LicenceSectionItemId)
                        .ToList();

                    foreach (var staleItemId in staleItemIds)
                    {
                        VerificationMergeHelper.SimulateRemoval(summaries, staleItemId);
                    }
                }

                continue;
            }

            if (VerificationMergeHelper.IsCompleteBusinessReviewMissingJson(verification))
            {
                FlagItemSummary(summaries, itemId, VerificationMergeHelper.MissingJsonFlagReason);
                continue;
            }

            if (verification.ProcessRunId < processRunId)
            {
                var wasScrapedThisRun = originalIds.Contains(itemId);
                var wasScrapedOnVerificationRun = !string.IsNullOrEmpty(verification.LicenceSectionScrapedValue);

                if (wasScrapedThisRun != wasScrapedOnVerificationRun)
                {
                    var flagReason = wasScrapedThisRun
                        ? "Aggregate added to scraper output since the verification run"
                        : "Aggregate removed from scraper output since the verification run";
                    FlagItemSummary(summaries, itemId, flagReason);
                }
            }

            var existingAggregate = aggregates.FirstOrDefault(a => a.Id == itemId);

            switch (verification.VerificationType)
            {
                case "Confirmed":
                case "CompleteBusinessReview":
                case "AutoConfirm":
                case "Edited":
                case "Added":
                    try
                    {
                        var json = verification.LicenceSectionOverrideValue
                                   ?? verification.LicenceSectionSnapshotValue
                                   ?? verification.LicenceSectionScrapedValue;

                        if (string.IsNullOrEmpty(json))
                        {
                            ConsoleHelper.WriteLine(
                                $"ERROR - {nameof(AggregateVerificationMergeHelper)} - Verification {verification.LicenceSectionVerificationId} does not have any JSON");
                            continue;
                        }

                        var verificationAggregate =
                            VerificationMergeHelper.DeserializeVerificationValue<Aggregate>(json, out var verificationNode);

                        if (verificationAggregate == null)
                        {
                            ConsoleHelper.WriteLine(
                                $"ERROR - {nameof(AggregateVerificationMergeHelper)} - Verification {verification.LicenceSectionVerificationId} does not have valid JSON");
                            continue;
                        }

                        VerificationMergeHelper.ApplyCurrentRunValuesForMissingProperties(verificationAggregate,
                            scrapedAggregateList.FirstOrDefault(a => a.Id == itemId), verificationNode!);

                        if (existingAggregate != null)
                        {
                            aggregates.Remove(existingAggregate);
                        }

                        aggregates.Add(verificationAggregate);

                        if (!ids.Contains(itemId))
                        {
                            ids.Add(itemId);
                        }

                        var noneSummary = summaries.FirstOrDefault(s => s.LicenceSectionItemId == NoAggregatesSentinel);
                        if (noneSummary != null && noneSummary.CurrentVerificationType != "Removed")
                        {
                            // This aggregate contradicts the earlier "confirmed none" state
                            VerificationMergeHelper.SimulateRemoval(summaries, NoAggregatesSentinel);
                        }
                    }
                    catch (Exception ex)
                    {
                        ConsoleHelper.WriteLine($"ERROR - {nameof(AggregateVerificationMergeHelper)} - {ex}");
                    }

                    break;
                case "Removed":
                    ids.Remove(itemId);
                    if (existingAggregate != null)
                    {
                        aggregates.Remove(existingAggregate);
                    }

                    break;
            }
        }

        // Drop entries that were Added and eventually Removed
        var compactedSummaries = summaries
            .Where(s => ids.Contains(s.LicenceSectionItemId)
                        || !(s.VerificationTypes.Contains("Added") && s.VerificationTypes.Contains("Removed")))
            .ToList();

        return (ids, aggregates, compactedSummaries);
    }

    private static void FlagItemSummary(List<LicenceSectionItemSummary> sectionSummaries, string? itemId, string flagReason)
        => VerificationMergeHelper.FlagItemSummary(sectionSummaries, itemId, flagReason, nameof(AggregateVerificationMergeHelper));
}
