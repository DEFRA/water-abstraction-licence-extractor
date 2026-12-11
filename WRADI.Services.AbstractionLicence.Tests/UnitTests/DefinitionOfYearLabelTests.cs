using FakeItEasy;
using WALE.ProcessFile.Core.Configuration;
using WALE.ProcessFile.Core.Interfaces;
using WALE.ProcessFile.Core.Models;
using WALE.ProcessFile.Services.Helpers;
using WALE.ProcessFile.Services.Models;
using WALE.ProcessFile.Services.Services;
using WRADI.Core.AbstractionLicence.Models;
using WRADI.DocumentType.AbstractionLicence.Configuration;
using WRADI.DocumentType.AbstractionLicence.Enums;
using WRADI.DocumentType.AbstractionLicence.Helpers;
using WRADI.Services.AbstractionLicence.Tests.Helper;

namespace WRADI.Services.AbstractionLicence.Tests.UnitTests;

public class DefinitionOfYearLabelTests
{
    [Fact]
    public async Task WhenAdditionalInformationSaysWhatAYearMeans_ThenTheDefinitionIsFound()
    {
        var definition = await GetDefinitionOfYearAsync(
            "An hour means any period of 60 consecutive minutes, a day means any period of 24",
            "consecutive hours and a year means the 12 month period beginning on 1 April and",
            "ending on 31 March.");

        AssertIsAprilToMarch(definition);
    }

    [Fact]
    public async Task WhenBeginningOnIsOnTheLineAfterYearMeans_ThenTheDefinitionIsFound()
    {
        var definition = await GetDefinitionOfYearAsync(
            "A day means any period of 24 consecutive hours and a year means the",
            "12 month period beginning on 1 April and ending on 31 March.");

        AssertIsAprilToMarch(definition);
    }

    [Fact]
    public async Task WhenEndingOnIsSplitAcrossLines_ThenTheEndDateIsJustTheDate()
    {
        var definition = await GetDefinitionOfYearAsync(
            "An hour means any period of 60 consecutive minutes, a day means any period of 24",
            "consecutive hours and a year means the 12 month period beginning on 1 April and ending",
            "on 31 March.");

        AssertIsAprilToMarch(definition);
    }

    [Fact]
    public async Task WhenBeginningOnDescribesAnAbstractionPeriod_ThenThereIsNoDefinition()
    {
        Assert.Null(await GetDefinitionOfYearAsync(
            "Abstraction shall only take place during the period beginning on 1 November and",
            "ending on 31 March."));
    }

    [Fact]
    public async Task WhenBeginningOnIsInADifferentSentenceToYearMeans_ThenThereIsNoDefinition()
    {
        Assert.Null(await GetDefinitionOfYearAsync(
            "A year means any period of 12 consecutive months.",
            "Abstraction shall only take place during the period beginning on 1 November and",
            "ending on 31 March."));
    }

    private static void AssertIsAprilToMarch(DefinitionOfYear? definition)
    {
        Assert.NotNull(definition);
        Assert.Equal("1 April", definition.StartDate);
        Assert.Equal("31 March", definition.EndDate);
        Assert.True(definition.Inclusive);
        Assert.Equal(DocumentSectionNames.Additional, Assert.Single(definition.ContainedIn!).SectionName);
    }

    private static async Task<DefinitionOfYear?> GetDefinitionOfYearAsync(params string[] periodDetails)
    {
        string[] text = ["ADDITIONAL INFORMATION", "Abstraction period details", ..periodDetails];

        var lines = text
            .Select((line, index) => new DocumentLine(
                index + 1,
                1,
                LabelGroupResultBuilder.TextToLines(line)[0].Columns,
                0, 0, 0, 0))
            .ToList();

        var labels = AbstractionLicenceLabelConfiguration.GetLabels();

        var lookupConfiguration = new LookupConfiguration(
            labels,
            [],
            null,
            new TestCacheService(),
            null,
            new TestLicenceNumberServiceCore(),
            null,
            null,
            new TestDmsLookupService(),
            -1,
            DateTime.UtcNow);

        var extractor = new PdfDataExtractorService(
            A.Fake<INoOcrDataExtractorService>(),
            [],
            A.Fake<ICacheService>(),
            A.Fake<IOutputService>(),
            A.Fake<INoOcrPdfDocumentService>(),
            A.Fake<INoOcrAlternativePdfDocumentService>(),
            A.Fake<IMessageQueueService>());

        var matches = await FindLabelGroupMatchesHelper.FindLabelGroupMatchesInLinesAsync(
            DocumentLineWrapped.WrapLines(lines, true),
            labels.Single(group => group.LabelGroupName == DocumentSectionNames.Additional).Labels,
            false,
            "Test",
            DocumentSectionNames.Additional,
            [],
            [],
            -1,
            -1,
            lookupConfiguration,
            extractor,
            A.Fake<IDocumentLineService>(),
            []);

        Assert.Contains(
            matches, 
            m => m.SubResults.Any(sub => sub.MatchedLabelName == "AdditionalPoint"));

        foreach (var match in matches)
        {
            match.LabelGroupName = DocumentSectionNames.Additional;
        }

        return LimitPeriodHelper.GetDefinitionOfYear(matches.ToList());
    }
}
