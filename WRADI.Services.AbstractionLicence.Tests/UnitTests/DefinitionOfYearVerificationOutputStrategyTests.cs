using System.Text.Json;
using System.Text.Json.Nodes;
using WALE.ProcessFile.Core.Helpers;
using WRADI.Core.AbstractionLicence.Enums;
using DefinitionOfYearVerificationMergeHelper = WRADI.Core.AbstractionLicence.Helpers.DefinitionOfYearVerificationMergeHelper;
using VerificationMergeHelper = WRADI.Core.AbstractionLicence.Helpers.VerificationMergeHelper;
using WRADI.Core.AbstractionLicence.Models;
using WRADI.Core.AbstractionLicence.Strategies;
using PartialDateParser = WRADI.Core.AbstractionLicence.Helpers.PartialDateParser;

namespace WRADI.Services.AbstractionLicence.Tests.UnitTests;

public class DefinitionOfYearVerificationOutputStrategyTests
{
    private const string LicenceNumber = "03/28/60/0130";
    private const string ItemId = DefinitionOfYearVerificationMergeHelper.ItemId;
    private const int ProcessRunId = 10;

    private static readonly Guid FileId = Guid.NewGuid();

    [Fact]
    public void WhenThereAreNoVerifications_ThenScrapedValueIsKeptAndNoSummaryIsAdded()
    {
        // Arrange
        var scraped = CreateDefinitionOfYear("1 April", "31 March");
        var listRow = CreateListRow(scraped);

        // Act
        HandleVerifications(listRow);

        // Assert
        Assert.Same(scraped, listRow.definitionOfYear);
        Assert.Null(listRow.licenceSectionVerifications);
    }

    [Fact]
    public void WhenConfirmed_ThenValueIsKeptAndSummaryIsAdded()
    {
        // Arrange
        var scraped = CreateDefinitionOfYear("1 April", "31 March");
        var listRow = CreateListRow(scraped);

        // Act
        HandleVerifications(listRow, CreateVerification("Confirmed", snapshot: scraped, scrapedValue: scraped));

        // Assert
        Assert.Equal("1 April", listRow.definitionOfYear?.StartDate);
        var summary = GetSummary(listRow);
        Assert.Equal("Confirmed", summary.CurrentVerificationType);
        Assert.Equal("1 April to 31 March", summary.DisplayValue);
        Assert.False(summary.IsFlagged);
    }

    [Fact]
    public void WhenEdited_ThenOverrideValueIsUsed()
    {
        // Arrange
        var scraped = CreateDefinitionOfYear("1 April", "31 March");
        var edited = CreateDefinitionOfYear("1 January", "31 December");
        var listRow = CreateListRow(scraped);

        // Act
        HandleVerifications(listRow,
            CreateVerification("Edited", snapshot: scraped, overrideValue: edited, scrapedValue: scraped));

        // Assert
        Assert.Equal("1 January", listRow.definitionOfYear?.StartDate);
        Assert.Equal("31 December", listRow.definitionOfYear?.EndDate);
        Assert.Equal("1 January to 31 December", GetSummary(listRow).DisplayValue);
    }

    [Fact]
    public void WhenRemoved_ThenValueIsNull()
    {
        // Arrange
        var scraped = CreateDefinitionOfYear("1 April", "31 March");
        var listRow = CreateListRow(scraped);

        // Act
        HandleVerifications(listRow, CreateVerification("Removed", snapshot: scraped, scrapedValue: scraped));

        // Assert
        Assert.Null(listRow.definitionOfYear);
        Assert.Equal("Removed", GetSummary(listRow).CurrentVerificationType);
        Assert.Equal("None", GetSummary(listRow).DisplayValue);
    }

    [Fact]
    public void WhenConfirmedNone_ThenValueIsNull()
    {
        // Arrange
        var listRow = CreateListRow(null);

        // Act
        HandleVerifications(listRow, CreateVerification("Confirmed"));

        // Assert
        Assert.Null(listRow.definitionOfYear);
        Assert.Equal("Confirmed", GetSummary(listRow).CurrentVerificationType);
        Assert.Equal("None", GetSummary(listRow).DisplayValue);
    }

    [Fact]
    public void WhenAddedWithNoneScraped_ThenAddedValueIsUsed()
    {
        // Arrange
        var added = CreateDefinitionOfYear("1 April", "31 March");
        var listRow = CreateListRow(null);

        // Act
        HandleVerifications(listRow, CreateVerification("Added", overrideValue: added));

        // Assert
        Assert.Equal("1 April", listRow.definitionOfYear?.StartDate);
    }

    [Fact]
    public void WhenBusinessReviewRequestedAfterEdit_ThenEditedValueIsKept()
    {
        // Arrange
        var scraped = CreateDefinitionOfYear("1 April", "31 March");
        var edited = CreateDefinitionOfYear("1 January", "31 December");
        var listRow = CreateListRow(scraped);

        // Act
        HandleVerifications(listRow,
            CreateVerification("Edited", snapshot: scraped, overrideValue: edited, scrapedValue: scraped),
            CreateVerification("RequestBusinessReview", createdOffsetMinutes: 1));

        // Assert
        Assert.Equal("1 January", listRow.definitionOfYear?.StartDate);
        Assert.Equal("RequestBusinessReview", GetSummary(listRow).CurrentVerificationType);
    }

    [Fact]
    public void WhenCompleteBusinessReviewHasNoJson_ThenItIsFlaggedAndValueIsKept()
    {
        // Arrange
        var scraped = CreateDefinitionOfYear("1 April", "31 March");
        var listRow = CreateListRow(scraped);

        // Act
        HandleVerifications(listRow, CreateVerification("CompleteBusinessReview"));

        // Assert
        Assert.Equal("1 April", listRow.definitionOfYear?.StartDate);
        var summary = GetSummary(listRow);
        Assert.True(summary.IsFlagged);
        Assert.Equal(VerificationMergeHelper.MissingJsonFlagReason, summary.FlagReason);
    }

    [Fact]
    public void WhenScrapedSinceAnEarlierConfirmedNone_ThenItIsFlagged()
    {
        // Arrange
        var scraped = CreateDefinitionOfYear("1 April", "31 March");
        var listRow = CreateListRow(scraped);

        // Act
        HandleVerifications(listRow, CreateVerification("Confirmed", processRunId: ProcessRunId - 1));

        // Assert
        Assert.Null(listRow.definitionOfYear);
        var summary = GetSummary(listRow);
        Assert.True(summary.IsFlagged);
        Assert.Equal("Definition of Year added to scraper output since the verification run", summary.FlagReason);
    }

    [Fact]
    public void WhenNoLongerScrapedSinceAnEarlierConfirm_ThenItIsFlagged()
    {
        // Arrange
        var previouslyScraped = CreateDefinitionOfYear("1 April", "31 March");
        var listRow = CreateListRow(null);

        // Act
        HandleVerifications(listRow, CreateVerification("Confirmed", snapshot: previouslyScraped,
            scrapedValue: previouslyScraped, processRunId: ProcessRunId - 1));

        // Assert
        Assert.Equal("1 April", listRow.definitionOfYear?.StartDate);
        Assert.Equal("Definition of Year removed from scraper output since the verification run",
            GetSummary(listRow).FlagReason);
    }

    [Fact]
    public void WhenScrapedPeriodChangedSinceAnEarlierConfirm_ThenItIsFlagged()
    {
        // Arrange
        var previouslyScraped = CreateDefinitionOfYear("1 April", "31 March");
        var scraped = CreateDefinitionOfYear("1 January", "31 December");
        var listRow = CreateListRow(scraped);

        // Act
        HandleVerifications(listRow, CreateVerification("Confirmed", snapshot: previouslyScraped,
            scrapedValue: previouslyScraped, processRunId: ProcessRunId - 1));

        // Assert
        Assert.Equal("1 April", listRow.definitionOfYear?.StartDate);
        Assert.Equal("Definition of Year changed in scraper output since the verification run",
            GetSummary(listRow).FlagReason);
    }

    [Fact]
    public void WhenOnlyContainedInChangedSinceAnEarlierConfirm_ThenItIsNotFlagged()
    {
        // Arrange
        var previouslyScraped = CreateDefinitionOfYear("1 April", "31 March");
        var scraped = CreateDefinitionOfYear("1 April", "31 March");
        scraped.ContainedIn = [new ContainedInInformation { SectionName = "Other", PageNumber = 3 }];
        var listRow = CreateListRow(scraped);

        // Act
        HandleVerifications(listRow, CreateVerification("Confirmed", snapshot: previouslyScraped,
            scrapedValue: previouslyScraped, processRunId: ProcessRunId - 1));

        // Assert
        Assert.False(GetSummary(listRow).IsFlagged);
    }

    [Fact]
    public void WhenVerificationJsonIsMissingAProperty_ThenCurrentRunValueIsUsed()
    {
        // Arrange
        var scraped = CreateDefinitionOfYear("1 April", "31 March");
        scraped.ContainedIn = [new ContainedInInformation { SectionName = "Limits", PageNumber = 2 }];
        var listRow = CreateListRow(scraped);

        var json = JsonNode.Parse(Serialize(CreateDefinitionOfYear("1 January", "31 December")))!.AsObject();
        json.Remove("containedIn");
        var verification = CreateVerification("Edited");
        verification.LicenceSectionOverrideValue = json.ToJsonString();

        // Act
        HandleVerifications(listRow, verification);

        // Assert
        Assert.Equal("1 January", listRow.definitionOfYear?.StartDate);
        Assert.Equal("Limits", Assert.Single(listRow.definitionOfYear!.ContainedIn!).SectionName);
    }

    [Fact]
    public void WhenConfirmedWithTextThatDoesNotReadAsADate_ThenItIsFlagged()
    {
        // Arrange
        var scraped = CreateDefinitionOfYear("1 Apirl", "31 March");
        var listRow = CreateListRow(scraped);

        // Act
        HandleVerifications(listRow, CreateVerification("Confirmed", snapshot: scraped, scrapedValue: scraped));

        // Assert
        var summary = GetSummary(listRow);
        Assert.True(summary.IsFlagged);
        Assert.Equal("Start date '1 Apirl': no month recognised; Start date '1 Apirl': unrecognised text 'Apirl'",
            summary.FlagReason);
    }

    [Fact]
    public void WhenEditedToSupplyTheDates_ThenTheRawTextIsKeptAndItIsNotFlagged()
    {
        // Arrange
        var scraped = CreateDefinitionOfYear("1 Apirl", "31 March");
        var edited = CreateDefinitionOfYear("1 Apirl", "31 March");
        edited.Start = new PartialDate { Day = 1, Month = 4 };
        var listRow = CreateListRow(scraped);

        // Act
        HandleVerifications(listRow,
            CreateVerification("Edited", snapshot: scraped, overrideValue: edited, scrapedValue: scraped));

        // Assert
        Assert.Equal("1 Apirl", listRow.definitionOfYear?.StartDate);
        Assert.Equal(4, listRow.definitionOfYear?.Start?.Month);
        Assert.False(GetSummary(listRow).IsFlagged);
    }

    [Fact]
    public void WhenTheScraperChangedAndTheTextDoesNotReadAsADate_ThenBothReasonsAreGiven()
    {
        // Arrange
        var previouslyScraped = CreateDefinitionOfYear("1 April", "31 Marhc");
        var scraped = CreateDefinitionOfYear("1 January", "31 December");
        var listRow = CreateListRow(scraped);
        var confirmed = previouslyScraped;

        // Act
        HandleVerifications(listRow, CreateVerification("Confirmed", snapshot: confirmed,
            scrapedValue: previouslyScraped, processRunId: ProcessRunId - 1));

        // Assert
        Assert.Equal("Definition of Year changed in scraper output since the verification run; "
                     + "End date '31 Marhc': no month recognised; End date '31 Marhc': unrecognised text 'Marhc'",
            GetSummary(listRow).FlagReason);
    }

    [Fact]
    public void WhenVerificationJsonPredatesTheTypedDates_ThenTheCurrentRunDatesAreUsed()
    {
        // Arrange
        var scraped = CreateDefinitionOfYear("1 April", "31 March");
        var listRow = CreateListRow(scraped);

        var json = JsonNode.Parse(Serialize(scraped))!.AsObject();
        json.Remove("start");
        json.Remove("end");
        var verification = CreateVerification("Confirmed", scrapedValue: scraped);
        verification.LicenceSectionSnapshotValue = json.ToJsonString();

        // Act
        HandleVerifications(listRow, verification);

        // Assert
        Assert.Equal(1, listRow.definitionOfYear?.Start?.Day);
        Assert.Equal(3, listRow.definitionOfYear?.End?.Month);
        Assert.False(GetSummary(listRow).IsFlagged);
    }

    private static DefinitionOfYear CreateDefinitionOfYear(string startDate, string endDate)
    {
        return new DefinitionOfYear
        {
            PeriodType = AbstractionPeriodType.SetPeriod,
            StartDate = startDate,
            EndDate = endDate,
            Start = PartialDateParser.Parse(startDate),
            End = PartialDateParser.Parse(endDate),
            Inclusive = true
        };
    }

    private static OutputListDataItem CreateListRow(DefinitionOfYear? scraped)
    {
        return new OutputListDataItem
        {
            processRunId = ProcessRunId,
            definitionOfYear = scraped
        };
    }

    private static LicenceSectionVerification CreateVerification(
        string verificationType,
        DefinitionOfYear? snapshot = null,
        DefinitionOfYear? overrideValue = null,
        DefinitionOfYear? scrapedValue = null,
        int processRunId = ProcessRunId,
        int createdOffsetMinutes = 0)
    {
        return new LicenceSectionVerification
        {
            VerificationType = verificationType,
            LicenceSectionItemId = ItemId,
            ProcessRunId = processRunId,
            LicenceSectionSnapshotValue = snapshot == null ? null : Serialize(snapshot),
            LicenceSectionOverrideValue = overrideValue == null ? null : Serialize(overrideValue),
            LicenceSectionScrapedValue = scrapedValue == null ? null : Serialize(scrapedValue),
            CreatedDateTimeUtc = DateTime.UtcNow.AddMinutes(createdOffsetMinutes)
        };
    }

    private static string Serialize(DefinitionOfYear value)
        => JsonSerializer.Serialize(value, JsonHelper.GetSerializerOptions());

    private static void HandleVerifications(
        OutputListDataItem listRow,
        params LicenceSectionVerification[] verifications)
    {
        var lookups = new LicenceVerificationLookups();

        if (verifications.Length > 0)
        {
            lookups.BySourceLicence[(FileId, LicenceNumber)] = verifications.ToList();
        }

        new DefinitionOfYearVerificationOutputStrategy().HandleVerifications(listRow, lookups, FileId, LicenceNumber);
    }

    private static LicenceSectionItemSummary GetSummary(OutputListDataItem listRow)
    {
        var section = Assert.Single(listRow.licenceSectionVerifications!);
        Assert.Equal("Definition of Year", section.LicenceSectionName);
        return Assert.Single(section.LicenceSectionItems);
    }
}
