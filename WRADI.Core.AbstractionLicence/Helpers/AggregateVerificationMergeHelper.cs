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

        // Variation Id -> parent aggregate Id, as scraped this run (first parent wins if a variation is nested twice)
        var scrapedVariationParentIds = new Dictionary<string, string>();
        foreach (var parentAggregate in scrapedAggregateList)
        {
            foreach (var variation in parentAggregate.Variations ?? [])
            {
                scrapedVariationParentIds.TryAdd(variation.Id, parentAggregate.Id);
            }
        }

        foreach (var verification in OrderVerifications(verifications))
        {
            UpdateSectionSummaries(summaries, verification);

            if (IsAutoOrRequestBusinessReview(verification.VerificationType))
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
                        SimulateRemoval(summaries, staleItemId);
                    }
                }

                continue;
            }

            if (VerificationMergeHelper.IsCompleteBusinessReviewMissingJson(verification))
            {
                FlagItemSummary(summaries, itemId, VerificationMergeHelper.MissingJsonFlagReason);
                continue;
            }

            var json = verification.LicenceSectionOverrideValue
                       ?? verification.LicenceSectionSnapshotValue
                       ?? verification.LicenceSectionScrapedValue;
            var verificationAggregate = TryDeserialize(json, verification, out var verificationNode);

            if (verification.ProcessRunId < processRunId)
            {
                var wasScrapedThisRun = originalIds.Contains(itemId) || scrapedVariationParentIds.ContainsKey(itemId);
                var wasScrapedOnVerificationRun = !string.IsNullOrEmpty(verification.LicenceSectionScrapedValue);

                if (wasScrapedThisRun != wasScrapedOnVerificationRun)
                {
                    var flagReason = wasScrapedThisRun
                        ? "Aggregate added to scraper output since the verification run"
                        : "Aggregate removed from scraper output since the verification run";
                    FlagItemSummary(summaries, itemId, flagReason);
                }

                if (wasScrapedThisRun && verificationAggregate != null)
                {
                    FlagStructureChange(summaries, itemId, verificationAggregate.ParentAggregateId,
                        originalIds.Contains(itemId) ? null : scrapedVariationParentIds[itemId]);
                }
            }

            // A top-level match always wins; otherwise the item is a variation nested in a (non-editable) parent
            var existingAggregate = aggregates.FirstOrDefault(a => a.Id == itemId);
            var variationParent = existingAggregate == null
                ? aggregates.FirstOrDefault(a => a.Variations?.Any(v => v.Id == itemId) == true)
                  ?? (verificationAggregate?.ParentAggregateId is { } parentId
                      ? aggregates.FirstOrDefault(a => a.Id == parentId)
                      : null)
                : null;
            var isVariation = existingAggregate == null
                              && (variationParent != null || verificationAggregate?.ParentAggregateId != null);

            switch (verification.VerificationType)
            {
                case "Confirmed":
                case "CompleteBusinessReview":
                case "AutoConfirm":
                case "Edited":
                case "Added":
                    try
                    {
                        if (verificationAggregate == null)
                        {
                            continue;
                        }

                        if (isVariation)
                        {
                            if (variationParent == null)
                            {
                                FlagItemSummary(summaries, itemId, "Parent aggregate no longer in scraper output");
                                continue;
                            }

                            var scrapedVariation = scrapedAggregateList
                                .SelectMany(a => a.Variations ?? [])
                                .FirstOrDefault(v => v.Id == itemId);
                            VerificationMergeHelper.ApplyCurrentRunValuesForMissingProperties(verificationAggregate,
                                scrapedVariation, verificationNode!);

                            var parent = CloneIntoList(aggregates, variationParent);
                            var existingVariation = parent.Variations?.FirstOrDefault(v => v.Id == itemId);
                            // Reasons/similarity are scraper-derived for this run, so the existing variation's win over the JSON's
                            var variation = AggregateVariation.FromAggregate(verificationAggregate,
                                existingVariation?.VariationReasons ?? verificationAggregate.VariationReasons,
                                existingVariation != null
                                    ? existingVariation.PercentageSimilarity
                                    : verificationAggregate.PercentageSimilarity);
                            variation.ParentAggregateId = null; // relationship is held by the nesting

                            var variations = (parent.Variations ?? []).ToList();
                            var existingIndex = existingVariation == null ? -1 : variations.IndexOf(existingVariation);
                            if (existingIndex >= 0)
                            {
                                variations[existingIndex] = variation;
                            }
                            else
                            {
                                variations.Add(variation);
                            }

                            // Note: the parent's Discrepancies are scraper output and aren't recalculated for the edited variation
                            parent.Variations = variations.ToArray();
                        }
                        else
                        {
                            VerificationMergeHelper.ApplyCurrentRunValuesForMissingProperties<Aggregate>(verificationAggregate,
                                scrapedAggregateList.FirstOrDefault(a => a.Id == itemId), verificationNode!);

                            if (existingAggregate != null)
                            {
                                aggregates.Remove(existingAggregate);
                            }

                            // Clone so the top-level list holds a plain Aggregate rather than an AggregateVariation
                            aggregates.Add(((Aggregate)verificationAggregate).Clone());

                            if (!ids.Contains(itemId))
                            {
                                ids.Add(itemId);
                            }
                        }

                        var noneSummary = summaries.FirstOrDefault(s => s.LicenceSectionItemId == NoAggregatesSentinel);
                        if (noneSummary != null && noneSummary.CurrentVerificationType != "Removed")
                        {
                            // This aggregate contradicts the earlier "confirmed none" state
                            SimulateRemoval(summaries, NoAggregatesSentinel);
                        }
                    }
                    catch (Exception ex)
                    {
                        ConsoleHelper.WriteLine($"ERROR - {nameof(AggregateVerificationMergeHelper)} - {ex}");
                    }

                    break;
                case "Removed":
                    if (existingAggregate != null)
                    {
                        ids.Remove(itemId);
                        aggregates.Remove(existingAggregate);
                    }
                    else if (variationParent != null)
                    {
                        var parent = CloneIntoList(aggregates, variationParent);
                        var remaining = parent.Variations?.Where(v => v.Id != itemId).ToArray();
                        parent.Variations = remaining?.Length > 0 ? remaining : null;
                    }
                    else
                    {
                        ids.Remove(itemId);
                    }

                    break;
            }
        }

        // Drop entries that were Added and eventually Removed
        var variationIds = aggregates
            .SelectMany(a => a.Variations ?? [])
            .Select(v => v.Id)
            .ToHashSet();

        var compactedSummaries = summaries
            .Where(s => ids.Contains(s.LicenceSectionItemId)
                        || variationIds.Contains(s.LicenceSectionItemId)
                        || !(s.VerificationTypes.Contains("Added") && s.VerificationTypes.Contains("Removed")))
            .ToList();

        return (ids, aggregates, compactedSummaries);
    }

    private static AggregateVariation? TryDeserialize(string? json, LicenceSectionVerification verification,
        out System.Text.Json.Nodes.JsonObject? node)
    {
        node = null;

        if (string.IsNullOrEmpty(json))
        {
            if (verification.VerificationType is not "Removed")
            {
                ConsoleHelper.WriteLine(
                    $"ERROR - {nameof(AggregateVerificationMergeHelper)} - Verification {verification.LicenceSectionVerificationId} does not have any JSON");
            }

            return null;
        }

        try
        {
            // Deserialised as a variation so ParentAggregateId/VariationReasons/PercentageSimilarity are read; a top-level aggregate just leaves them null
            var aggregate = VerificationMergeHelper.DeserializeVerificationValue<AggregateVariation>(json, out node);

            if (aggregate == null)
            {
                ConsoleHelper.WriteLine(
                    $"ERROR - {nameof(AggregateVerificationMergeHelper)} - Verification {verification.LicenceSectionVerificationId} does not have valid JSON");
            }

            return aggregate;
        }
        catch (Exception ex)
        {
            ConsoleHelper.WriteLine($"ERROR - {nameof(AggregateVerificationMergeHelper)} - {ex}");
            return null;
        }
    }

    private static void FlagStructureChange(List<LicenceSectionItemSummary> summaries, string itemId,
        string? parentIdOnVerificationRun, string? parentIdThisRun)
    {
        var flagReason = (parentIdOnVerificationRun, parentIdThisRun) switch
        {
            (null, null) => null,
            (null, _) => "Aggregate changed from top-level to variation since the verification run",
            (_, null) => "Aggregate changed from variation to top-level since the verification run",
            _ when parentIdOnVerificationRun != parentIdThisRun => "Aggregate's parent changed since the verification run",
            _ => null
        };

        if (flagReason != null)
        {
            FlagItemSummary(summaries, itemId, flagReason);
        }
    }

    // The scraped aggregates are shared with the caller, so a parent is cloned before its Variations are changed
    private static Aggregate CloneIntoList(List<Aggregate> aggregates, Aggregate parent)
    {
        var clone = parent.Clone();
        aggregates[aggregates.IndexOf(parent)] = clone;
        return clone;
    }

    private static List<LicenceSectionVerification> OrderVerifications(
        IEnumerable<LicenceSectionVerification> verifications)
        => verifications
            .Where(v => v.LicenceSectionItemId is not null)
            .OrderBy(v => v.CreatedDateTimeUtc)
            .ToList();

    private static bool IsAutoOrRequestBusinessReview(string? verificationType)
        => verificationType is "AutoWarn" or "AutoFail"
            or "RequestBusinessReview";

    private static void UpdateSectionSummaries(List<LicenceSectionItemSummary> sectionSummaries,
        LicenceSectionVerification verification)
    {
        var itemId = verification.LicenceSectionItemId!;
        var existingSummary = sectionSummaries.FirstOrDefault(s => s.LicenceSectionItemId == itemId);

        if (existingSummary == null)
        {
            sectionSummaries.Add(new LicenceSectionItemSummary
            {
                LicenceSectionItemId = itemId,
                VerificationTypes = [verification.VerificationType!],
                CurrentVerificationType = verification.VerificationType!,
                VerificationTypesWithNotes = [VerificationMergeHelper.GetVerificationWithNotes(verification)]
            });
        }
        else
        {
            // New business review tags should override previous ones - clear the previous ones first
            if (VerificationMergeHelper.IsBusinessReview(verification.VerificationType))
            {
                existingSummary.VerificationTypes = existingSummary.VerificationTypes
                    .Where(x => !VerificationMergeHelper.IsBusinessReview(x))
                    .ToArray();
                
                existingSummary.VerificationTypesWithNotes = existingSummary.VerificationTypesWithNotes
                    .Where(x => !VerificationMergeHelper.IsBusinessReviewWithNotes(x))
                    .ToArray();
            }

            existingSummary.CurrentVerificationType = verification.VerificationType!;
            if (!existingSummary.VerificationTypes.Contains(verification.VerificationType!))
            {
                VerificationMergeHelper.AddNewVerificationType(verification, existingSummary);
            }
            else
            {
                // remove existing and re add
                existingSummary.VerificationTypes = existingSummary.VerificationTypes
                    .Where(x => x != verification.VerificationType!)
                    .ToArray();
                
                existingSummary.VerificationTypesWithNotes = existingSummary.VerificationTypesWithNotes
                    .Where(x => !VerificationMergeHelper.IsExistingVerificationType(x, verification.VerificationType!))
                    .ToArray();
                
                VerificationMergeHelper.AddNewVerificationType(verification, existingSummary);
            }

            if (!IsAutoOrRequestBusinessReview(verification.VerificationType))
            {
                // Clear the flag, it'll be re-calculated for this verification later
                existingSummary.IsFlagged = false;
                existingSummary.FlagReason = null;
            }
        }
    }

    private static void SimulateRemoval(List<LicenceSectionItemSummary> sectionSummaries, string itemId)
    {
        var syntheticVerification = new LicenceSectionVerification
        {
            LicenceSectionItemId = itemId,
            VerificationType = "Removed"
        };

        UpdateSectionSummaries(sectionSummaries, syntheticVerification);
    }

    private static void FlagItemSummary(List<LicenceSectionItemSummary> sectionSummaries, string? itemId, string flagReason)
    {
        var summary = sectionSummaries.FirstOrDefault(s => s.LicenceSectionItemId == itemId);

        if (summary != null)
        {
            // Co-occurring reasons are combined rather than the latest overwriting the rest
            summary.IsFlagged = true;
            summary.FlagReason = string.IsNullOrEmpty(summary.FlagReason)
                ? flagReason
                : summary.FlagReason.Split("; ").Contains(flagReason)
                    ? summary.FlagReason
                    : $"{summary.FlagReason}; {flagReason}";
            return;
        }

        ConsoleHelper.WriteLine(
            $"ERROR - {nameof(AggregateVerificationMergeHelper)} - Flag was not set - no summary found for {itemId}");
    }
}
