using FakeItEasy;
using WALE.ProcessFile.Core.Configuration;
using WALE.ProcessFile.Core.Enums;
using WALE.ProcessFile.Core.Interfaces;
using WALE.ProcessFile.Core.Models;
using WALE.ProcessFile.Core.Models.Dms;
using WRADI.Core.AbstractionLicence.Enums;
using WRADI.Core.AbstractionLicence.Models;
using WRADI.DocumentType.AbstractionLicence.Converters;
using WRADI.DocumentType.AbstractionLicence.Helpers;
using WRADI.DocumentType.AbstractionLicence.Interfaces;
using WRADI.Services.AbstractionLicence.Tests.Helper;

namespace WRADI.Services.AbstractionLicence.Tests.UnitTests;

/// A run processes its files in a random order, so the order must not decide which licences are kept.
public class LicenceSetMergeOrderTests
{
    private const int RegionCode = 3;
    private const string LimitsSetId = "LIM22632101-22632221-22632344";

    private static readonly string[] LicenceNumbers = ["2/26/32/101", "2/26/32/221", "2/26/32/344"];

    [Theory]
    [InlineData(0, 1, 2)]
    [InlineData(0, 2, 1)]
    [InlineData(1, 0, 2)]
    [InlineData(1, 2, 0)]
    [InlineData(2, 0, 1)]
    [InlineData(2, 1, 0)]
    public async Task WhenEachFileOnlyScrapedItsOwnLicence_ThenAllAreKeptInAnyOrder(params int[] fileOrder)
    {
        var licenceSetGroups = fileOrder
            .Select(index => GroupFromFileOf(LicenceNumbers[index]))
            .ToList();

        var result = await AbstractionLicenceSchemaConverter.AddAdditionalLicenceSetsAsync(
            licenceSetGroups,
            LookupConfiguration(),
            NaldWithNoData());

        var licenceSet = Assert.Single(result);

        Assert.Equal(LimitsSetId, licenceSet.LicenceSetId);
        Assert.Equal(LicenceNumbers, licenceSet.Licences.Select(licence => licence.LicenceNumber!.Value));
        Assert.All(licenceSet.Licences, licence =>
        {
            Assert.Equal(ScrapeStatus.Ok, licence.Status);
            Assert.Equal(LimitsSetId, Assert.Single(licence.LicenceSets).LicenceSetId);
        });
    }

    [Fact]
    public void WhenALicenceWasNeverScraped_ThenItsPlaceholderIsKept()
    {
        var placeholder = Placeholder("2/26/32/101");
        var licenceSet = SetOf(placeholder, Scraped("2/26/32/221"));

        LicenceSetHelper.ReplacePlaceholdersWithScrapedLicences([licenceSet], [[licenceSet]]);

        Assert.Same(placeholder, licenceSet.Licences[0]);
    }

    [Fact]
    public void WhenASetAlreadyHasAScrapedCopy_ThenItIsNotReplacedByAnother()
    {
        var scraped = Scraped("2/26/32/101");
        var licenceSet = SetOf(scraped);

        LicenceSetHelper.ReplacePlaceholdersWithScrapedLicences(
            [licenceSet],
            [[SetOf(Scraped("2/26/32/101"))], [licenceSet]]);

        Assert.Same(scraped, Assert.Single(licenceSet.Licences));
    }

    private static IReadOnlyList<LicenceSet> GroupFromFileOf(string scrapedLicenceNumber) =>
    [
        SetOf(LicenceNumbers
            .Select(licenceNumber => licenceNumber == scrapedLicenceNumber
                ? Scraped(licenceNumber)
                : Placeholder(licenceNumber))
            .ToArray())
    ];

    private static LicenceSet SetOf(params Licence[] licences) => new()
    {
        LicenceSetType = LicenceSetType.LicencesGroupedByAbstractionLimits,
        Licences = licences
    };

    private static Licence Scraped(string licenceNumber)
    {
        var links = LicenceNumbers
            .Where(otherLicenceNumber => otherLicenceNumber != licenceNumber)
            .Select(otherLicenceNumber => new LinkedLicence
            {
                LicenceNumber = otherLicenceNumber,
                RegionId = RegionCode,
                ContainedIn = []
            })
            .ToArray();

        var licence = LicenceBuilder.A()
            .Numbered(licenceNumber)
            .LinkedTo(links)
            .InLicenceSets(LimitsSetId)
            .Build();

        licence.RegionId = RegionCode;
        return licence;
    }

    private static Licence Placeholder(string licenceNumber) => LicenceBuilder.A()
        .Numbered(licenceNumber)
        .ThatDidNotExtractCleanly(ScrapeStatus.NotFound)
        .InLicenceSets(LimitsSetId)
        .Build();

    private static INaldDataLookupService NaldWithNoData()
    {
        var nald = A.Fake<INaldDataLookupService>();

        A.CallTo(() => nald.GetNaldAbstractionDataLineAsync(A<string?>._, A<int>._, A<bool>._))
            .Returns((NaldAbstractionData?)null);
        A.CallTo(() => nald.GetNaldImpoundmentDataLineAsync(A<string?>._, A<int>._))
            .Returns((NaldImpoundmentData?)null);

        return nald;
    }

    private static LookupConfiguration LookupConfiguration()
    {
        var dms = A.Fake<IDmsLookupService>();

        A.CallTo(() => dms.GetDmsFileDataAsync(A<string?>._, A<ICacheService>._))
            .Returns((DmsFileData?)null);

        return new LookupConfiguration(
            [],
            [],
            A.Fake<IFileService>(),
            A.Fake<ICacheService>(),
            A.Fake<IOutputService>(),
            A.Fake<ILicenceNumberServiceCore>(),
            A.Fake<ITableExtractorService>(),
            A.Fake<ITableExtractorService>(),
            dms,
            RegionCode,
            DateTime.Now);
    }
}
