using WALE.ProcessFile.Core.Enums;
using WALE.ProcessFile.Core.Models;
using WALE.ProcessFile.Core.Models.Dms;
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
}
