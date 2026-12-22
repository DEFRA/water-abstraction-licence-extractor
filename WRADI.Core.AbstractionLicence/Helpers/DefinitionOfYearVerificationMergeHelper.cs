using System.Text.Json;
using WALE.ProcessFile.Core.Helpers;
using WRADI.Core.AbstractionLicence.Models;

namespace WRADI.Core.AbstractionLicence.Helpers;

public static class DefinitionOfYearVerificationMergeHelper
{
    // A licence has at most one Definition of Year, so every verification of it shares this item id
    public const string ItemId = "Definition of Year";

    public static (DefinitionOfYear? Merged, List<LicenceSectionItemSummary> Summaries) Merge(
        DefinitionOfYear? scraped,
        IEnumerable<LicenceSectionVerification> verifications,
        int? processRunId)
    {
        var merged = scraped;
        var summaries = new List<LicenceSectionItemSummary>();

        foreach (var verification in VerificationMergeHelper.OrderVerifications(verifications))
        {
            VerificationMergeHelper.UpdateSectionSummaries(summaries, verification);

            if (VerificationMergeHelper.IsAutoOrRequestBusinessReview(verification.VerificationType))
            {
                continue;
            }

            var itemId = verification.LicenceSectionItemId!;

            if (VerificationMergeHelper.IsCompleteBusinessReviewMissingJson(verification))
            {
                FlagItemSummary(summaries, itemId, VerificationMergeHelper.MissingJsonFlagReason);
                continue;
            }

            if (verification.ProcessRunId < processRunId)
            {
                var flagReason = GetScraperChangeFlagReason(scraped, verification);
                if (flagReason != null)
                {
                    FlagItemSummary(summaries, itemId, flagReason);
                }
            }

            switch (verification.VerificationType)
            {
                case "Confirmed":
                case "CompleteBusinessReview":
                case "AutoConfirm":
                case "Edited":
                case "Added":
                    var json = verification.LicenceSectionOverrideValue
                               ?? verification.LicenceSectionSnapshotValue
                               ?? verification.LicenceSectionScrapedValue;

                    if (string.IsNullOrEmpty(json))
                    {
                        if (verification.VerificationType is "Confirmed" or "AutoConfirm")
                        {
                            // Confirmed with no value - there is no Definition of Year
                            merged = null;
                            continue;
                        }

                        ConsoleHelper.WriteLine(
                            $"ERROR - {nameof(DefinitionOfYearVerificationMergeHelper)} - Verification {verification.LicenceSectionVerificationId} does not have any JSON");
                        continue;
                    }

                    try
                    {
                        var verificationValue =
                            VerificationMergeHelper.DeserializeVerificationValue<DefinitionOfYear>(json, out var verificationNode);

                        if (verificationValue == null)
                        {
                            ConsoleHelper.WriteLine(
                                $"ERROR - {nameof(DefinitionOfYearVerificationMergeHelper)} - Verification {verification.LicenceSectionVerificationId} does not have valid JSON");
                            continue;
                        }

                        VerificationMergeHelper.ApplyCurrentRunValuesForMissingProperties(verificationValue, scraped,
                            verificationNode!);

                        merged = verificationValue;
                    }
                    catch (Exception ex)
                    {
                        ConsoleHelper.WriteLine($"ERROR - {nameof(DefinitionOfYearVerificationMergeHelper)} - {ex}");
                    }

                    break;
                case "Removed":
                    merged = null;
                    break;
            }
        }

        if (merged?.DateFlagReason is { } dateFlagReason
            && summaries.Any(summary => summary.LicenceSectionItemId == ItemId))
        {
            VerificationMergeHelper.AppendItemSummaryFlag(summaries, ItemId, dateFlagReason,
                nameof(DefinitionOfYearVerificationMergeHelper));
        }

        foreach (var summary in summaries)
        {
            summary.DisplayValue = merged?.ToString() ?? VerificationMergeHelper.NoValueDisplayValue;
        }

        return (merged, summaries);
    }

    private static string? GetScraperChangeFlagReason(DefinitionOfYear? scraped,
        LicenceSectionVerification verification)
    {
        var wasScrapedThisRun = scraped != null;
        var scrapedOnVerificationRun = TryDeserialize(verification.LicenceSectionScrapedValue);

        if (wasScrapedThisRun != (scrapedOnVerificationRun != null))
        {
            return wasScrapedThisRun
                ? "Definition of Year added to scraper output since the verification run"
                : "Definition of Year removed from scraper output since the verification run";
        }

        return wasScrapedThisRun && !IsSamePeriod(scraped!, scrapedOnVerificationRun!)
            ? "Definition of Year changed in scraper output since the verification run"
            : null;
    }

    private static DefinitionOfYear? TryDeserialize(string? json)
    {
        if (string.IsNullOrEmpty(json))
        {
            return null;
        }

        try
        {
            return VerificationMergeHelper.DeserializeVerificationValue<DefinitionOfYear>(json, out _);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    // ContainedIn is deliberately ignored - only the period itself matters
    private static bool IsSamePeriod(DefinitionOfYear a, DefinitionOfYear b)
        => a.PeriodType == b.PeriodType
           && a.StartDate == b.StartDate
           && a.EndDate == b.EndDate
           && PartialDate.AreSame(a.Start, b.Start)
           && PartialDate.AreSame(a.End, b.End)
           && a.Inclusive == b.Inclusive;

    private static void FlagItemSummary(List<LicenceSectionItemSummary> sectionSummaries, string? itemId, string flagReason)
        => VerificationMergeHelper.FlagItemSummary(sectionSummaries, itemId, flagReason,
            nameof(DefinitionOfYearVerificationMergeHelper));
}
