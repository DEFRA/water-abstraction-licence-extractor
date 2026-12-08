using WALE.ProcessFile.Core.Enums;
using WALE.ProcessFile.Core.Models;
using WALE.ProcessFile.Core.Models.Dms;
using WALE.ProcessFile.Core.Models.Nald;
using WRADI.Core.AbstractionLicence.Enums;
using WRADI.Core.AbstractionLicence.Models;
using WRADI.DocumentType.AbstractionLicence.Helpers;
using Xunit;

namespace WRADI.Services.AbstractionLicence.Tests.UnitTests;

public class LinkedLicenceDecisionsTests
{
    // In the order the branches are tested: the order is what settles a row missing more than
    // one of them.
    public static TheoryData<DmsFileData?, ScrapeStatus?> MissingDocument => new()
    {
        { null, ScrapeStatus.NotFound },
        { new DmsFileData { DestinationFileName = "", FileId = Guid.Empty }, ScrapeStatus.PathMissing },
        { new DmsFileData { DestinationFileName = "a.pdf", FileId = Guid.Empty }, ScrapeStatus.FileIdMissing },
        { new DmsFileData { DestinationFileName = "a.pdf", FileId = Guid.NewGuid() }, null },
    };

    [Theory]
    [MemberData(nameof(MissingDocument))]
    public void MissingDocumentStatusFollowsItsOwnOrder(DmsFileData? dmsFileData, ScrapeStatus? expected) =>
        Assert.Equal(expected, LinkedLicenceDecisions.MissingDocumentStatus(dmsFileData));

    [Fact]
    public void NaldsRegionWinsOverTheReferencingLicences() =>
        Assert.Equal(7, LinkedLicenceDecisions.RegionForLookup(
            new NaldAbstractionData { FgacRegionCode = 7 }, 3));

    [Fact]
    public void WithoutNaldTheReferencingLicencesRegionIsUsed() =>
        Assert.Equal(3, LinkedLicenceDecisions.RegionForLookup(null, 3));

    [Fact]
    public void ALicenceAlreadyHeldUnderOneOfTheStrippedFormsIsRecognised()
    {
        var held = new Licence
        {
            LicenceNumber = new ValueWithConfidence<string>("2/27/24/479/R01", -1, -1),
            RegionId = 3
        };

        var forms = LinkedLicenceDecisions.StrippedFormsToTry("2/27/24/479/R01", 3);

        Assert.True(LinkedLicenceDecisions.IsAlreadyHeld(forms, [held]));
    }

    [Fact]
    public void ALicenceNotYetHeldIsNotRecognised()
    {
        var held = new Licence
        {
            LicenceNumber = new ValueWithConfidence<string>("2/27/24/480/R01", -1, -1),
            RegionId = 3
        };

        var forms = LinkedLicenceDecisions.StrippedFormsToTry("2/27/24/479/R01", 3);

        Assert.False(LinkedLicenceDecisions.IsAlreadyHeld(forms, [held]));
    }

    [Theory]
    [InlineData(1, 1, true)]
    [InlineData(1, 3, true)]
    [InlineData(1, 4, false)]
    [InlineData(2, 1, false)]
    [InlineData(2, 3, false)]
    public void OnlyTheFirstLinesOfPageOneCountAsTheHeader(int page, int line, bool expected) =>
        Assert.Equal(expected, LinkedLicenceDecisions.IsInTheDocumentHeader(
            new LabelGroupResult { LabelStartPageNumber = page, LabelStartLineNumber = line }));

    private static ContainedInInformation Entry(
        string section = "Purposes",
        int line = 10,
        int page = 1,
        InformationDirection direction = InformationDirection.Outgoing,
        InformationSource source = InformationSource.Document,
        List<NaldLicenceNumberHistoryOutput>? history = null) =>
        new()
        {
            SectionName = section, LineNumber = line, PageNumber = page,
            Direction = direction, Source = source, History = history
        };

    [Fact]
    public void TheSameSectionNamingALinkTwiceIsADuplicate() =>
        Assert.True(LinkedLicenceDecisions.IsAlreadyRepresented(
            [Entry(section: "Purposes", line: 10)], Entry(section: "Purposes", line: 99)));

    [Fact]
    public void AnotherSectionQuotingTheSameLineIsADuplicate() =>
        Assert.True(LinkedLicenceDecisions.IsAlreadyRepresented(
            [Entry(section: "Additional", line: 10)],
            Entry(section: "ReasonsForConditions", line: 10)));

    [Fact]
    public void AnotherSectionOnADifferentLineIsNot() =>
        Assert.False(LinkedLicenceDecisions.IsAlreadyRepresented(
            [Entry(section: "Additional", line: 10)],
            Entry(section: "ReasonsForConditions", line: 11)));

    [Fact]
    public void TheOppositeDirectionIsNeverADuplicate() =>
        Assert.False(LinkedLicenceDecisions.IsAlreadyRepresented(
            [Entry(direction: InformationDirection.Outgoing)],
            Entry(direction: InformationDirection.Incoming)));

    [Fact]
    public void ANaldEntryOnTheSameLineIsNotAPositionalDuplicate() =>
        Assert.False(LinkedLicenceDecisions.IsAlreadyRepresented(
            [Entry(section: "Additional", line: 10)],
            Entry(section: "Points", line: 10, source: InformationSource.Nald)));

    [Fact]
    public void AHistoricalCandidateIsNeverADuplicate() =>
        Assert.False(LinkedLicenceDecisions.IsAlreadyRepresented(
            [Entry()], Entry(history: [new NaldLicenceNumberHistoryOutput()])));

    [Fact]
    public void AHistoricalEntryAlreadyKeptDoesNotSuppressANewOne() =>
        Assert.False(LinkedLicenceDecisions.IsAlreadyRepresented(
            [Entry(history: [new NaldLicenceNumberHistoryOutput()])], Entry()));

    private static Licence WithLink(string number, InformationDirection direction) =>
        new()
        {
            LinkedLicences =
            [
                new LinkedLicence
                {
                    LicenceNumber = number,
                    ContainedIn = [Entry(direction: direction)]
                }
            ]
        };

    [Fact]
    public void AnIncomingLinkAlreadyRecordedSuppressesAnother() =>
        Assert.True(LinkedLicenceDecisions.AlreadyLinksIn(
            WithLink("2/27/24/479/R01", InformationDirection.Incoming), "2/27/24/479/R01"));

    [Fact]
    public void AnOutgoingLinkToTheSameLicenceDoesNot() =>
        Assert.False(LinkedLicenceDecisions.AlreadyLinksIn(
            WithLink("2/27/24/479/R01", InformationDirection.Outgoing), "2/27/24/479/R01"));

    [Fact]
    public void AnIncomingLinkToADifferentLicenceDoesNot() =>
        Assert.False(LinkedLicenceDecisions.AlreadyLinksIn(
            WithLink("2/27/24/480/R01", InformationDirection.Incoming), "2/27/24/479/R01"));

    [Fact]
    public void ALicenceWithNoLinksAtAllDoesNot() =>
        Assert.False(LinkedLicenceDecisions.AlreadyLinksIn(new Licence(), "2/27/24/479/R01"));

}
