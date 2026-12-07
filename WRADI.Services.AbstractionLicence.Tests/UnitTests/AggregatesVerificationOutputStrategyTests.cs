using System.Text.Json;
using WALE.ProcessFile.Core.Helpers;
using WRADI.Core.AbstractionLicence.Enums;
using WRADI.Core.AbstractionLicence.Models;
using WRADI.Core.AbstractionLicence.Strategies;

namespace WRADI.Services.AbstractionLicence.Tests.UnitTests;

public class AggregatesVerificationOutputStrategyTests
{
    private const string LicenceNumber = "03/28/60/0130";
    private const string OtherLicenceNumber = "03/28/60/0131";

    private static readonly Guid FileId = Guid.NewGuid();

    [Fact]
    public void WhenThereAreNoVerifications_ThenScrapedAggregatesAreKept()
    {
        // Arrange
        var scraped = CreateAggregate(PrimaryType.InLicence);
        var listRow = CreateListRow(scraped);

        // Act
        HandleVerifications(listRow);

        // Assert
        Assert.Equal([PrimaryType.InLicence], GetPrimaryTypes(listRow));
    }

    [Fact]
    public void WhenAggregateIsRemoved_ThenItIsDropped()
    {
        // Arrange
        var scraped = CreateAggregate(PrimaryType.InLicence);
        var listRow = CreateListRow(scraped);

        // Act
        HandleVerifications(listRow, CreateVerification("Removed", scraped.Id, scraped, scraped));

        // Assert
        Assert.Empty(GetPrimaryTypes(listRow));
        Assert.Empty(listRow.aggregateIds!);
    }

    [Fact]
    public void WhenAggregateIsAdded_ThenItsTypeIsPresent()
    {
        // Arrange
        var scraped = CreateAggregate(PrimaryType.InLicence);
        var added = CreateAggregate(PrimaryType.LicenceToLicence);
        var listRow = CreateListRow(scraped);

        // Act
        HandleVerifications(listRow, CreateVerification("Added", added.Id, added));

        // Assert
        Assert.Equal([PrimaryType.InLicence, PrimaryType.LicenceToLicence], GetPrimaryTypes(listRow));
    }

    [Fact]
    public void WhenTypeChangeIsSavedAsRemovedAndAdded_ThenOnlyTheNewTypeRemains()
    {
        // Arrange
        var scraped = CreateAggregate(PrimaryType.InLicence);
        var changed = CreateAggregate(PrimaryType.LicenceToLicence);
        var listRow = CreateListRow(scraped);

        // Act
        HandleVerifications(
            listRow,
            CreateVerification("Removed", scraped.Id, scraped, scraped),
            CreateVerification("Added", changed.Id, changed, createdOffsetMinutes: 1));

        // Assert
        Assert.Equal([PrimaryType.LicenceToLicence], GetPrimaryTypes(listRow));
        Assert.Equal([changed.Id], listRow.aggregateIds!);
    }

    [Fact]
    public void WhenEditKeepsTheIdButChangesTheType_ThenTheTypeComesFromTheVerification()
    {
        // Arrange
        var scraped = CreateAggregate(PrimaryType.InLicence);
        var edited = CreateAggregate(PrimaryType.LicenceToLicence);
        var listRow = CreateListRow(scraped);

        // Act
        HandleVerifications(listRow, CreateVerification("Edited", scraped.Id, edited, scraped));

        // Assert
        Assert.Equal([PrimaryType.LicenceToLicence], GetPrimaryTypes(listRow));
    }

    [Fact]
    public void WhenEditAddsADescription_ThenTheMergedAggregateCarriesIt()
    {
        // Arrange
        var scraped = CreateAggregate(PrimaryType.InLicence);
        var edited = CreateAggregate(PrimaryType.InLicence);
        edited.Description = "Hello, world!";
        var listRow = CreateListRow(scraped);

        // Act
        HandleVerifications(listRow, CreateVerification("Edited", scraped.Id, edited, scraped));

        // Assert
        var merged = Assert.Single(listRow.aggregates!);
        Assert.Equal("Hello, world!", merged.Description);
        Assert.Equal([scraped.Id], listRow.aggregateIds);
    }

    [Fact]
    public void WhenVariationIsEdited_ThenItIsUpdatedInsideItsParent()
    {
        // Arrange
        var (parent, variation) = CreateIncomingParentWithVariation();
        var listRow = CreateListRow(parent);
        var edited = CloneVariation(variation, parent.Id);
        edited.Description = "Edited";
        edited.VariationReasons = [];
        edited.PercentageSimilarity = 50;

        // Act
        HandleVerifications(listRow, CreateVerification("Edited", variation.Id, edited, variation));

        // Assert
        var mergedParent = Assert.Single(listRow.aggregates!);
        Assert.Equal([parent.Id], listRow.aggregateIds!);
        var mergedVariation = Assert.Single(mergedParent.Variations!);
        Assert.Equal("Edited", mergedVariation.Description);
        // Reasons/similarity are scraper-derived, so the scraped values are kept over the JSON's
        Assert.Equal(AggregateDifferenceReasonName.DifferentOrderOnly, Assert.Single(mergedVariation.VariationReasons).Name);
        Assert.Equal(95, mergedVariation.PercentageSimilarity);
        Assert.Null(variation.Description); // scraped input not mutated
        Assert.Same(variation, Assert.Single(parent.Variations!));
    }

    [Fact]
    public void WhenVariationIsRemoved_ThenItIsDroppedFromItsParent()
    {
        // Arrange
        var (parent, variation) = CreateIncomingParentWithVariation();
        var listRow = CreateListRow(parent);

        // Act
        HandleVerifications(listRow,
            CreateVerification("Removed", variation.Id, CloneVariation(variation, parent.Id), variation));

        // Assert
        var mergedParent = Assert.Single(listRow.aggregates!);
        Assert.Null(mergedParent.Variations);
        Assert.True(mergedParent.Discrepancies?.HasDiscrepancies); // kept when the parent is cloned
        Assert.Single(parent.Variations!);
    }

    [Fact]
    public void WhenVariationTypeChangeIsSavedAsRemovedAndAdded_ThenTheNewVariationStaysInTheSameParent()
    {
        // Arrange
        var (parent, variation) = CreateIncomingParentWithVariation();
        var listRow = CreateListRow(parent);
        var changed = CloneVariation(variation, parent.Id);
        changed.PrimaryType = PrimaryType.InLicence;

        // Act
        HandleVerifications(listRow,
            CreateVerification("Removed", variation.Id, CloneVariation(variation, parent.Id), variation),
            CreateVerification("Added", changed.Id, changed, createdOffsetMinutes: 1));

        // Assert
        var mergedParent = Assert.Single(listRow.aggregates!);
        Assert.Equal([parent.Id], listRow.aggregateIds!);
        Assert.Equal([changed.Id], mergedParent.Variations!.Select(v => v.Id));
        Assert.Null(mergedParent.Variations![0].ParentAggregateId);
    }

    [Fact]
    public void WhenVariationParentIsMissing_ThenTheItemIsFlagged()
    {
        // Arrange
        var (parent, variation) = CreateIncomingParentWithVariation();
        var listRow = CreateListRow();
        var added = CloneVariation(variation, parent.Id);

        // Act
        HandleVerifications(listRow, CreateVerification("Added", variation.Id, added));

        // Assert
        Assert.Empty(listRow.aggregates!);
        var summary = GetSummary(listRow, variation.Id);
        Assert.True(summary.IsFlagged);
        Assert.Equal("Parent aggregate no longer in scraper output", summary.FlagReason);
    }

    [Fact]
    public void WhenTopLevelAggregateBecomesAVariation_ThenItIsFlaggedAndMergedAsAVariation()
    {
        // Arrange
        var (parent, variation) = CreateIncomingParentWithVariation();
        var listRow = CreateListRow(parent);
        listRow.processRunId = 2;
        var verified = CreateAggregate(PrimaryType.LicenceToLicence);
        verified.LinkedLicences = variation.LinkedLicences;
        verified.Description = "Verified";

        // Act
        HandleVerifications(listRow, CreateVerification("Confirmed", variation.Id, verified, verified, processRunId: 1));

        // Assert
        var summary = GetSummary(listRow, variation.Id);
        Assert.True(summary.IsFlagged);
        Assert.Equal("Aggregate changed from top-level to variation since the verification run", summary.FlagReason);
        Assert.Equal("Verified", Assert.Single(Assert.Single(listRow.aggregates!).Variations!).Description);
    }

    [Fact]
    public void WhenVariationBecomesTopLevel_ThenItIsFlaggedAndMergedAsAPlainTopLevelAggregate()
    {
        // Arrange
        var (parent, variation) = CreateIncomingParentWithVariation();
        var topLevel = CreateAggregate(PrimaryType.LicenceToLicence);
        topLevel.LinkedLicences = variation.LinkedLicences;
        topLevel.Discrepancies = new AggregateDiscrepancies { HasDiscrepancies = true };
        var listRow = CreateListRow(topLevel);
        listRow.processRunId = 2;
        var verified = CloneVariation(variation, parent.Id);
        verified.Description = "Verified";

        // Act
        HandleVerifications(listRow, CreateVerification("Confirmed", topLevel.Id, verified, variation, processRunId: 1));

        // Assert
        var summary = GetSummary(listRow, topLevel.Id);
        Assert.Equal("Aggregate changed from variation to top-level since the verification run", summary.FlagReason);
        var merged = Assert.Single(listRow.aggregates!);
        Assert.Equal("Verified", merged.Description);
        Assert.IsNotType<AggregateVariation>(merged);
        Assert.True(merged.Discrepancies?.HasDiscrepancies); // absent from the variation JSON, so the scraped value is kept
    }

    [Fact]
    public void WhenVariationMovesToADifferentParent_ThenItIsFlagged()
    {
        // Arrange
        var (parent, variation) = CreateIncomingParentWithVariation();
        var listRow = CreateListRow(parent);
        listRow.processRunId = 2;
        var verified = CloneVariation(variation, "SOME-OTHER-PARENT");

        // Act
        HandleVerifications(listRow, CreateVerification("Confirmed", variation.Id, verified, variation, processRunId: 1));

        // Assert
        Assert.Equal("Aggregate's parent changed since the verification run", GetSummary(listRow, variation.Id).FlagReason);
        Assert.Single(Assert.Single(listRow.aggregates!).Variations!);
    }

    [Fact]
    public void WhenSeveralFlagReasonsApply_ThenTheyAreCombined()
    {
        // Arrange
        var (parent, variation) = CreateIncomingParentWithVariation();
        var listRow = CreateListRow(parent);
        listRow.processRunId = 2;
        var verified = CreateAggregate(PrimaryType.LicenceToLicence);
        verified.LinkedLicences = variation.LinkedLicences;

        // Act - not scraped on the verification run, and top-level at the time
        HandleVerifications(listRow, CreateVerification("Added", variation.Id, verified, processRunId: 1));

        // Assert
        Assert.Equal(
            "Aggregate added to scraper output since the verification run; Aggregate changed from top-level to variation since the verification run",
            GetSummary(listRow, variation.Id).FlagReason);
    }

    private static (Aggregate Parent, AggregateVariation Variation) CreateIncomingParentWithVariation()
    {
        var parent = CreateAggregate(PrimaryType.LicenceToLicence);
        parent.SourceLicenceNumber = OtherLicenceNumber;
        parent.LinkedLicences = [LicenceNumber];

        var variationSource = CreateAggregate(PrimaryType.LicenceToLicence);
        variationSource.LinkedLicences = [OtherLicenceNumber];
        var variation = AggregateVariation.FromAggregate(
            variationSource,
            [new AggregateDifferenceReason { Name = AggregateDifferenceReasonName.DifferentOrderOnly }],
            95);
        parent.Variations = [variation];
        parent.Discrepancies = new AggregateDiscrepancies { HasDiscrepancies = true };

        return (parent, variation);
    }

    private static AggregateVariation CloneVariation(AggregateVariation variation, string parentAggregateId)
    {
        var clone = variation.Clone();
        clone.ParentAggregateId = parentAggregateId;
        return clone;
    }

    private static LicenceSectionItemSummary GetSummary(OutputListDataItem listRow, string itemId)
    {
        return listRow.licenceSectionVerifications!
            .Single(s => s.LicenceSectionName == "Aggregates")
            .LicenceSectionItems!
            .Single(i => i.LicenceSectionItemId == itemId);
    }

    private static Aggregate CreateAggregate(PrimaryType primaryType)
    {
        return new Aggregate
        {
            SourceLicenceNumber = LicenceNumber,
            SourceLicenceVersionId = "LV20190619",
            PrimaryType = primaryType,
            SubType = SubType.PointToPoint
        };
    }

    private static OutputListDataItem CreateListRow(params Aggregate[] scraped)
    {
        return new OutputListDataItem
        {
            aggregateIds = scraped.Select(a => a.Id).ToArray(),
            aggregates = scraped
        };
    }

    private static LicenceSectionVerification CreateVerification(
        string verificationType,
        string itemId,
        Aggregate value,
        Aggregate? scrapedValue = null,
        int createdOffsetMinutes = 0,
        int processRunId = 0)
    {
        return new LicenceSectionVerification
        {
            VerificationType = verificationType,
            LicenceSectionItemId = itemId,
            LicenceSectionOverrideValue = JsonSerializer.Serialize(value, value.GetType(), JsonHelper.GetSerializerOptions()),
            LicenceSectionScrapedValue = scrapedValue == null
                ? null
                : JsonSerializer.Serialize(scrapedValue, scrapedValue.GetType(), JsonHelper.GetSerializerOptions()),
            ProcessRunId = processRunId,
            CreatedDateTimeUtc = DateTime.UtcNow.AddMinutes(createdOffsetMinutes)
        };
    }

    private static void HandleVerifications(
        OutputListDataItem listRow,
        params LicenceSectionVerification[] verifications)
    {
        var lookups = new LicenceVerificationLookups();

        if (verifications.Length > 0)
        {
            lookups.BySourceLicence[(FileId, LicenceNumber)] = verifications.ToList();
        }

        new AggregatesVerificationOutputStrategy().HandleVerifications(listRow, lookups, FileId, LicenceNumber);
    }

    private static PrimaryType[] GetPrimaryTypes(OutputListDataItem listRow)
    {
        return listRow.aggregates!.Select(a => a.PrimaryType).ToArray();
    }
}
