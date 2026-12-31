using FakeItEasy;
using Microsoft.Extensions.Caching.Memory;
using WALE.ProcessFile.Core.Configuration;
using WALE.ProcessFile.Core.Helpers;
using WALE.ProcessFile.Core.Interfaces;
using WALE.ProcessFile.Core.Models;
using WALE.ProcessFile.Core.Models.Dms;
using WALE.ProcessFile.Database.PostgreSQL.Services;
using WALE.ProcessFile.Services.Cache;
using WALE.ProcessFile.Services.Docnet;
using WALE.ProcessFile.Services.Output;
using WALE.ProcessFile.Services.PdfPig;
using WALE.ProcessFile.Services.Services;
using WRADI.Core.AbstractionLicence.Enums;
using WRADI.Core.AbstractionLicence.Interfaces;
using WRADI.Database.PostgreSQL.AbstractionLicence.Services;
using WRADI.DocumentType.AbstractionLicence.Configuration;
using WRADI.DocumentType.AbstractionLicence.Converters;
using WRADI.DocumentType.AbstractionLicence.Interfaces;
using WRADI.DocumentType.AbstractionLicence.Services;
using WRADI.Services.AbstractionLicence.Tests.Config;
using WRADI.Services.AbstractionLicence.Tests.Helper;
using WRADI.Services.Cache.AbstractionLicence;
using WRADI.Services.Output.AbstractionLicence;
using WALE.ProcessFile.Tests.Shared;

namespace WRADI.Services.AbstractionLicence.Tests.IntegrationTests;

public class PdfPigNoOcrPdfTests
{
    private static readonly NpgsqlDataSourceProvider NpgsqlDataSourceProvider =
        new(TestConfig.PostgresHost,
            TestConfig.PostgresPort,
            TestConfig.PostgresDbName,
            TestConfig.PostgresUsername,
            TestConfig.PostgresPassword);

    private static IAbstractionLicenceDatabaseReadService ReadService =>
        new PostgresAbstractionLicenceReadService(NpgsqlDataSourceProvider);

    private static readonly IAbstractionLicenceCacheService DatabaseCacheService =
        new DatabaseAbstractionLicenceCacheService(ReadService, null!);

    // The slowest part of the setup. It is up here so that it starts first, and runs alongside the rest.
    // It loads the licences of every region, whichever region code it is given.
    private static readonly Task<ILicenceNumberService> LicenceNumberServiceTask =
        new BaseFixture().GetLicenceNumbersServiceAsync(3, DatabaseCacheService);

    static PdfPigNoOcrPdfTests()
    {
        var realCacheService = new FileSystemCacheService(TestConfig.CacheFolder);
        var realAbsLicCacheService = new FileSystemAbstractionLicenceCacheService(TestConfig.CacheFolder);
        var realAbsLicOutputService = new FileSystemAbstractionLicenceOutputService(TestConfig.CacheFolder);

        var dmsMapping = new Dictionary<string, DmsFileData>
        {
            {
                FormattingHelper.StripForComparison("NE/026/0034/065", 3)!, new DmsFileData
                {
                    DestinationFileName =
                        "ne0260034065__2eb897f3-8d88-42ae-82d4-07f6319e0523.pdf",
                    FileId = GuidHelper.GetConsistentFileIdFromFilename(
                        "ne0260034065__2eb897f3-8d88-42ae-82d4-07f6319e0523.pdf"),
                    DmsPath = "Something to look for"
                }
            },
            {
                FormattingHelper.StripForComparison("NE/027/0022/043", 3)!, new DmsFileData
                {
                    DestinationFileName =
                        "ne0270022043__55782027-8567-0189-4af1-ec263dd45dac.pdf",
                    FileId = GuidHelper.GetConsistentFileIdFromFilename(
                        "ne0270022043__55782027-8567-0189-4af1-ec263dd45dac.pdf"),
                    DmsPath = "Something to look for"
                }
            }
        };

        (CacheService, AbsLicCacheService, AbsLicOutputService) = GeneralTestsHelper.GetFakeCacheService(
            realCacheService,
            realAbsLicCacheService,
            realAbsLicOutputService,
            [],
            dmsMapping);
        
        var memoryCache = new MemoryCache(new MemoryCacheOptions());
        NaldDataLookupService = new NaldDataLookupService(AbsLicCacheService, AbsLicOutputService, memoryCache);
    }
    
    private static readonly ICacheService CacheService;
    private static readonly IAbstractionLicenceCacheService AbsLicCacheService;
    private static readonly IAbstractionLicenceOutputService AbsLicOutputService;
    private static readonly INaldDataLookupService NaldDataLookupService;
    
    private static readonly IOutputService OutputService = new FileSystemOutputService("Output/");
    
    private static readonly INoOcrPdfDocumentService DocumentService = new PdfPigNoOcrPdfDocumentService();
    private static readonly INoOcrAlternativePdfDocumentService DocnetAlternativeDocumentService =
        new DocnetNoOcrAlternativePdfDocumentService();
    private static readonly IMessageQueueService MessageQueueService = A.Fake<IMessageQueueService>(); 
    
    private readonly IPdfDataExtractorService _pdfDataExtractor = new PdfDataExtractorService(
        new PdfPigNoOcrDataExtractorService(),
        new List<IOcrDataExtractorService>(),
        CacheService,
        OutputService,
        DocumentService,
        DocnetAlternativeDocumentService,
        MessageQueueService);
    
    private async Task<MatchesResult> GetMatchesAsync(string fileName, int regionCode)
    {
        return (await _pdfDataExtractor.GetMatchesAsync(
            fileName,
            new DmsFileData { FileId = GuidHelper.GetConsistentFileIdFromFilename(fileName) },
            await LookupConfigurationAsync(regionCode, TestConfig.PdfFolder),
            [fileName],
            0)).Item!;
    }
    
    private static async Task<LookupConfiguration> LookupConfigurationAsync(int regionCode, string pdfFolder)
    {
        return new LookupConfiguration(
            AbstractionLicenceLabelConfiguration.GetLabels(),
            await CompanyNameHelper.GetFirstNamesCsvFromFileAsync(),
            TestFileService.For(pdfFolder),
            CacheService,
            OutputService,
            await LicenceNumberServiceTask,
            null,
            null,
            new DmsLookupService(),
            regionCode,
            DateTime.Now,
            useLockExclusivity: false);
    }
    
    [Fact]
    public async Task WhenA_B()
    {
        // Arrange
        var regionCode = 3;

        const string filename = "NE0270023036__Application - New - Issued Licence 03.03.2017 9705232.pdf"; // This file messes up as it seems to remove spaces

        // Act
        var resultFull = await GetMatchesAsync(filename, regionCode: regionCode);
        var resultList = resultFull.Matches!;

        // Assert
        Assert.Equal(30, resultList.Count);
        
        var config = await LookupConfigurationAsync(regionCode, TestConfig.PdfFolder);
        
        var licenceSets = await AbstractionLicenceSchemaConverter.ToLicenceSetsAsync(
            resultFull,
            _pdfDataExtractor,
            0,
            config,
            AbsLicCacheService,
            NaldDataLookupService);
        
        Assert.Equal(2, licenceSets.Count);
        Assert.Equal(LicenceSetType.LicencesGroupedByAbstractionLimits, licenceSets[0].LicenceSetType);
        Assert.Equal(LicenceSetType.LicencesGroupedByOtherThenLimitsAndLineage, licenceSets[1].LicenceSetType);
        
        Assert.Equal(3, licenceSets.First().Licences.Length);
        
        var licence =  licenceSets.Last().Licences[1];
        Assert.Equal("NE/027/0023/036", licence.LicenceNumber!.Value);

        Assert.NotNull(licence.AbstractionLimits.Individual);
        Assert.Equal(2, licence.AbstractionLimits.Individual.Length);
        
        Assert.NotNull(licence.AbstractionLimits.Aggregates);
        Assert.Single(licence.AbstractionLimits.Aggregates); // This test is mainly to check we don't get two entries here
    }
    
    [Fact]
    public async Task WhenB_C()
    {
        // Arrange
        var regionCode = 3;

        const string filename = "22719166__Application - Transfer -Application New Licence Issued 26_11_2020 00_00_00 11595640.pdf";

        // Act
        var resultFull = await GetMatchesAsync(filename, regionCode: regionCode);
        var resultList = resultFull.Matches!;

        // Assert
        Assert.Equal(26, resultList.Count);
        
        var config = await LookupConfigurationAsync(regionCode, TestConfig.PdfFolder);
        
        var abstractionLicence = await AbstractionLicenceSchemaConverter.ToLicenceSetsAsync(
            resultFull,
            _pdfDataExtractor,
            0,
            config,
            AbsLicCacheService,
            NaldDataLookupService);
        
        Assert.Single(abstractionLicence);
        Assert.Single(abstractionLicence.First().Licences);
        
        var licence =  abstractionLicence.First().Licences[0];
        Assert.Equal("2/27/19/166", licence.LicenceNumber!.Value);

        Assert.NotNull(licence.AbstractionLimits.Individual);
        Assert.Single(licence.AbstractionLimits.Individual);
        
        Assert.Null(licence.AbstractionLimits.Aggregates);
        
        Assert.NotNull(licence.LinkedLicences);
        Assert.Empty(licence.LinkedLicences);
    }
    
    [Fact]
    public async Task WhenD_E()
    {
        // Arrange
        var regionCode = 3;

        const string filename = "NE0270024103__Application New Licence Issued - [15.03.2024] - (18.03.2024).pdf";

        // Act
        var resultFull = await GetMatchesAsync(filename, regionCode: regionCode);
        var resultList = resultFull.Matches!;

        // Assert
        Assert.Equal(26, resultList.Count);
        
        var config = await LookupConfigurationAsync(regionCode, TestConfig.PdfFolder);
        
        var abstractionLicence = await AbstractionLicenceSchemaConverter.ToLicenceSetsAsync(
            resultFull,
            _pdfDataExtractor,
            0,
            config,
            AbsLicCacheService,
            NaldDataLookupService);
        
        Assert.Single(abstractionLicence);
        Assert.Single(abstractionLicence.First().Licences);
        
        var licence =  abstractionLicence.First().Licences[0];
        Assert.Equal("NE/027/0024/103", licence.LicenceNumber!.Value);

        Assert.NotNull(licence.AbstractionLimits.Individual);
        Assert.Equal(2, licence.AbstractionLimits.Individual.Length);
        
        Assert.NotNull(licence.AbstractionLimits.Aggregates);
        Assert.Single(licence.AbstractionLimits.Aggregates);
        Assert.NotNull(licence.AbstractionLimits.Aggregates[0].ContainedIn);
        Assert.Single(licence.AbstractionLimits.Aggregates[0].ContainedIn!);
        Assert.Equal(4, licence.AbstractionLimits.Aggregates[0].ContainedIn![0].PageNumber);
        
        Assert.NotNull(licence.LinkedLicences);
        Assert.Empty(licence.LinkedLicences);
    }
    
    [Fact]
    public async Task WhenE_F()
    {
        // Arrange
        var regionCode = 3;

        const string filename = "NE0270024095R01__Application Renewal Licence Issued - 17.12.2024.pdf";

        // Act
        var resultFull = await GetMatchesAsync(filename, regionCode: regionCode);
        var resultList = resultFull.Matches!;

        // Assert
        Assert.Equal(29, resultList.Count);
        
        var config = await LookupConfigurationAsync(regionCode, TestConfig.PdfFolder);
        
        var licenceSets = await AbstractionLicenceSchemaConverter.ToLicenceSetsAsync(
            resultFull,
            _pdfDataExtractor,
            0,
            config,
            AbsLicCacheService,
            NaldDataLookupService);
        
        Assert.Single(licenceSets);
        Assert.Equal(LicenceSetType.LicencesGroupedByLineage, licenceSets[0].LicenceSetType);
        
        Assert.Equal(2, licenceSets.First().Licences.Length);
        
        var licence =  licenceSets.First().Licences[1];
        Assert.Equal("NE/027/0024/095/R01", licence.LicenceNumber!.Value);

        // 6.2.2 is Abstraction Point 3 alone, so it is that point's own limit. The other four
        // are licence-wide or span points 1 and 2 together. Adjudicated by the business.
        Assert.NotNull(licence.AbstractionLimits.Individual);
        Assert.Equal(
            ["6.2.2"],
            licence.AbstractionLimits.Individual!.Select(i => i.DocumentIdentifier).ToArray());

        Assert.NotNull(licence.AbstractionLimits.Aggregates);
        Assert.Equal(
            ["6.1", "6.2.1", "6.3", "6.4"],
            licence.AbstractionLimits.Aggregates!
                .Select(a => a.DocumentIdentifier)
                .OrderBy(identifier => identifier)
                .ToArray());

        var pointsOneAndTwo = licence.AbstractionLimits.Aggregates
            .Single(a => a.DocumentIdentifier == "6.2.1");

        Assert.NotNull(pointsOneAndTwo.ContainedIn);
        Assert.Single(pointsOneAndTwo.ContainedIn!);
        Assert.Equal(4, pointsOneAndTwo.ContainedIn![0].PageNumber);
        
        Assert.NotNull(licence.LinkedLicences);
        Assert.Single(licence.LinkedLicences);
    }
    
    [Fact]
    public async Task Incorrect_AggregateSetIdTest()
    {
        // Arrange
        var regionCode = 3;

        // NOTE - This also relies on ne0270022043__55782027-8567-0189-4af1-ec263dd45dac.pdf
        const string filename = "22722265__caf68b07-482d-1bed-2f13-ca35d40c666b.pdf";

        // Act
        var resultFull = await GetMatchesAsync(filename, regionCode: regionCode);
        var resultList = resultFull.Matches!;

        // Assert
        Assert.Equal(30, resultList.Count);
        
        var config = await LookupConfigurationAsync(regionCode, TestConfig.PdfFolder);
        
        var licenceSets = await AbstractionLicenceSchemaConverter.ToLicenceSetsAsync(
            resultFull,
            _pdfDataExtractor,
            0,
            config,
            AbsLicCacheService,
            NaldDataLookupService);
        
        Assert.Single(licenceSets);
        Assert.Equal("LIM22722265-NE0270022043", licenceSets[0].LicenceSetId);
        Assert.Equal(LicenceSetType.LicencesGroupedByAbstractionLimits, licenceSets[0].LicenceSetType);
        
        Assert.Equal(2, licenceSets[0].Licences.Length);
        
        var licence =  licenceSets[0].Licences[0];
        Assert.Equal("2/27/22/265", licence.LicenceNumber!.Value);

        Assert.Null(licence.AbstractionLimits.Individual);
        Assert.NotNull(licence.LicenceSets);
        Assert.Single(licence.LicenceSets);
        Assert.Equal("LIM22722265-NE0270022043", licence.LicenceSets[0].LicenceSetId);
        Assert.Equal(LicenceSetType.LicencesGroupedByAbstractionLimits, licence.LicenceSets[0].LicenceSetType);

        Assert.NotNull(licence.AbstractionLimits.Aggregates);
        Assert.Equal(2, licence.AbstractionLimits.Aggregates.Length);
        Assert.Equal("22722265-LV20160630-LL-NE0270022043-6_1-C31034", licence.AbstractionLimits.Aggregates[0].Id);
        Assert.Equal("LIM22722265-NE0270022043", licence.AbstractionLimits.Aggregates[0].LicenceSetId);
        Assert.Equal("6.1", licence.AbstractionLimits.Aggregates[0].DocumentIdentifier);
        Assert.True(licence.AbstractionLimits.Aggregates[0].IsAsIssued);
        Assert.Equal("2/27/22/265", licence.AbstractionLimits.Aggregates[0].SourceLicenceNumber);
        Assert.NotNull(licence.AbstractionLimits.Aggregates[0].OtherLicenceViews);
        Assert.Single(licence.AbstractionLimits.Aggregates[0].OtherLicenceViews!);
        Assert.Equal("NE0270022043-LV20160630-LL-22722265-6_1-C31034", licence.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Id);
        Assert.Single(licence.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences);
        Assert.Equal(AggregateDifferenceName.DifferentOrderOnly, licence.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[0].Name);
        Assert.Single(licence.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[0].Details);
        Assert.Equal("Aggregates are the same (only different by the perspective of which licence they were found in)", licence.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[0].Details[0].Message);
        Assert.Null(licence.AbstractionLimits.Aggregates[0].Discrepancies);
        Assert.NotNull(licence.AbstractionLimits.Aggregates[0].ContainedIn);
        Assert.Single(licence.AbstractionLimits.Aggregates[0].ContainedIn!);
        Assert.Equal(4, licence.AbstractionLimits.Aggregates[0].ContainedIn![0].PageNumber);
        Assert.Equal("22722265-LV20160630-LL-NE0270022043-6_2-C4632", licence.AbstractionLimits.Aggregates[1].Id);
        Assert.Equal("LIM22722265-NE0270022043", licence.AbstractionLimits.Aggregates[1].LicenceSetId);
        Assert.Equal("6.2", licence.AbstractionLimits.Aggregates[1].DocumentIdentifier);
        Assert.Equal("2/27/22/265", licence.AbstractionLimits.Aggregates[1].SourceLicenceNumber);
        Assert.True(licence.AbstractionLimits.Aggregates[1].IsAsIssued);
        Assert.Null(licence.AbstractionLimits.Aggregates[1].Discrepancies);
        Assert.NotNull(licence.AbstractionLimits.Aggregates[1].OtherLicenceViews);
        Assert.Single(licence.AbstractionLimits.Aggregates[1].OtherLicenceViews!);
        Assert.Equal("NE0270022043-LV20160630-LL-22722265-6_2-C4632", licence.AbstractionLimits.Aggregates[1].OtherLicenceViews![0].Id);
        Assert.NotNull(licence.AbstractionLimits.Aggregates[1].ContainedIn);
        Assert.Single(licence.AbstractionLimits.Aggregates[1].ContainedIn!);
        Assert.Equal(4, licence.AbstractionLimits.Aggregates[1].ContainedIn![0].PageNumber);
        
        // Not a duplicate of 6.1: this is the clause whose co-licence the document misspells.
        var sixTwo = licence.AbstractionLimits.Aggregates!.Single(a => a.DocumentIdentifier == "6.2");
        Assert.Equal("22722265-LV20160630-LL-NE0270022043-6_2-C4632", sixTwo.Id);
        Assert.Equal(PrimaryType.LicenceToLicence, sixTwo.PrimaryType);
        Assert.Equal("2/27/22/265", sixTwo.SourceLicenceNumber);
        Assert.Equal(["NE/027/0022/043"], sixTwo.LinkedLicences);

        Assert.NotNull(licence.LinkedLicences);
        Assert.Single(licence.LinkedLicences);
    }
    
    [Fact]
    public async Task Missing_LicenceSetTest()
    {
        // Arrange
        var regionCode = 3;

        // NOTE - This also relies on ne0260034065__2eb897f3-8d88-42ae-82d4-07f6319e0523.pdf
        const string filename = "ne0260034067__b6b7d61b-526c-4dae-bf4b-8175701b76d7.pdf";

        // Act
        var resultFull = await GetMatchesAsync(filename, regionCode: regionCode);
        var resultList = resultFull.Matches!;

        // Assert
        Assert.Equal(31, resultList.Count);
        
        var config = await LookupConfigurationAsync(regionCode, TestConfig.PdfFolder);
        
        var licenceSets = await AbstractionLicenceSchemaConverter.ToLicenceSetsAsync(
            resultFull,
            _pdfDataExtractor,
            0,
            config,
            AbsLicCacheService,
            NaldDataLookupService);
        
        Assert.Equal(3, licenceSets.Count);
        Assert.Equal(LicenceSetType.LicencesGroupedByAbstractionLimits, licenceSets[0].LicenceSetType);
        Assert.Equal("LIMNE0260034065-NE0260034066-NE0260034067-NE0260034068", licenceSets[0].LicenceSetId);
        Assert.Equal(LicenceSetType.LicencesGroupedByOtherThenLimitsAndLineage, licenceSets[1].LicenceSetType);
        Assert.Equal("OTH22634095-NE0260034065-NE0260034068", licenceSets[1].LicenceSetId);
        Assert.Equal(LicenceSetType.LicencesGroupedByOtherThenLimitsAndLineage, licenceSets[2].LicenceSetType);
        Assert.Equal("OTH22634095-NE0260034067", licenceSets[2].LicenceSetId);

        Assert.Equal(4, licenceSets[0].Licences.Length);
        var licence =  licenceSets[0].Licences[2];
        Assert.Equal("NE/026/0034/067", licence.LicenceNumber!.Value);

        Assert.NotNull(licence.AbstractionLimits.Individual);
        Assert.Single(licence.AbstractionLimits.Individual);
        
        Assert.NotNull(licence.AbstractionLimits.Aggregates);
        Assert.Single(licence.AbstractionLimits.Aggregates);
        Assert.Equal("NE0260034065-LV2025122220370331-LL-NE0260034066-NE0260034067-NE0260034068-6_2-C23305", licence.AbstractionLimits.Aggregates[0].Id);
        Assert.Equal("LIMNE0260034065-NE0260034066-NE0260034067-NE0260034068", licence.AbstractionLimits.Aggregates[0].LicenceSetId);
        Assert.Equal("6.2", licence.AbstractionLimits.Aggregates[0].DocumentIdentifier);
        Assert.Equal("NE/026/0034/065", licence.AbstractionLimits.Aggregates[0].SourceLicenceNumber);
        Assert.NotNull(licence.AbstractionLimits.Aggregates[0].Discrepancies);
        Assert.Single(licence.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons);
        Assert.Equal(AggregateDifferenceName.AdditionalLinkedLicences, licence.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Name);
        Assert.Single(licence.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Details);
        Assert.Equal("There is 1 more licence (NE/026/0034/068) in aggregate {0} than in view {1}", licence.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Details[0].Message);
        Assert.Equal("NE0260034065-LV2025122220370331-LL-NE0260034066-NE0260034067-NE0260034068-6_2-C23305", licence.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Details[0].Arguments[0]);
        Assert.Equal("NE0260034067-LV2025122220370331-LL-NE0260034065-NE0260034066-6_2-C23305", licence.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Details[0].Arguments[1]);
        Assert.Null(licence.AbstractionLimits.Aggregates[0].OtherLicenceViews);
        Assert.NotNull(licence.AbstractionLimits.Aggregates[0].IssuedDocumentView);
        Assert.Equal("NE0260034067-LV2025122220370331-LL-NE0260034065-NE0260034066-6_2-C23305", licence.AbstractionLimits.Aggregates[0].IssuedDocumentView!.Id);
        Assert.NotNull(licence.AbstractionLimits.Aggregates[0].IssuedDocumentView!.Differences);
        Assert.Single(licence.AbstractionLimits.Aggregates[0].IssuedDocumentView!.Differences);
        Assert.Equal(AggregateDifferenceName.MissingLinkedLicences, licence.AbstractionLimits.Aggregates[0].IssuedDocumentView!.Differences[0].Name);
        Assert.Single(licence.AbstractionLimits.Aggregates[0].IssuedDocumentView!.Differences[0].Details);
        Assert.Equal("There is 1 more licence (NE/026/0034/068) in aggregate {0} than in view {1}", licence.AbstractionLimits.Aggregates[0].IssuedDocumentView!.Differences[0].Details[0].Message);
        Assert.NotNull(licence.AbstractionLimits.Aggregates[0].ContainedIn);
        Assert.Single(licence.AbstractionLimits.Aggregates[0].ContainedIn!);
        Assert.Equal(4, licence.AbstractionLimits.Aggregates[0].ContainedIn![0].PageNumber);
        
        Assert.NotNull(licence.LinkedLicences);
        Assert.Equal(4, licence.LinkedLicences.Length);
    }
    
    [Fact]
    public async Task WhenFixSomeSubSectionsNotBeingFound()
    {
        // Arrange
        var regionCode = 3;

        const string filename = "ne0270028068__b6895d2e-8bcb-41f0-b618-0197bb3f35f4.pdf";

        // Act
        var resultFull = await GetMatchesAsync(filename, regionCode: regionCode);
        var resultList = resultFull.Matches!;

        // Assert
        Assert.Equal(31, resultList.Count);
        
        var abstractionLimitsSection = resultList.FirstOrDefault(result => result.LabelGroupName == "AbstractionLimits");
        
        Assert.NotNull(abstractionLimitsSection);
        Assert.False(abstractionLimitsSection.IsOcr);
        Assert.Equal(21, abstractionLimitsSection.Text!.Count);

        Assert.Equal(5, abstractionLimitsSection.SubResults.Count);
        
        var abstractionLimitsPoint = abstractionLimitsSection.SubResults[0];
        Assert.Equal("AbstractionLimitPoint", abstractionLimitsPoint.MatchedLabel!.Name);
        Assert.Equal("6.1 25 cubic metres per hour", abstractionLimitsPoint.Text!.First().Text);
        Assert.Single(abstractionLimitsPoint.SubResults);
        
        abstractionLimitsPoint = abstractionLimitsSection.SubResults[1];
        Assert.Equal("AbstractionLimitPoint", abstractionLimitsPoint.MatchedLabel!.Name);
        Assert.Equal("6.2 For purpose 4.1", abstractionLimitsPoint.Text!.First().Text);
        Assert.Single(abstractionLimitsPoint.SubResults);
        
        abstractionLimitsPoint = abstractionLimitsSection.SubResults[2];
        Assert.Equal("AbstractionLimitPoint", abstractionLimitsPoint.MatchedLabel!.Name);
        Assert.Equal("6.3 For purpose 4.2", abstractionLimitsPoint.Text!.First().Text);
        Assert.Single(abstractionLimitsPoint.SubResults);
        
        abstractionLimitsPoint = abstractionLimitsSection.SubResults[3];
        Assert.Equal("AbstractionLimitPoint", abstractionLimitsPoint.MatchedLabel!.Name);
        Assert.Equal("6.4 25 cubic metres per hour", abstractionLimitsPoint.Text!.First().Text);
        Assert.Single(abstractionLimitsPoint.SubResults);
        
        abstractionLimitsPoint = abstractionLimitsSection.SubResults[4];
        Assert.Equal("AbstractionLimitPoint", abstractionLimitsPoint.MatchedLabel!.Name);
        Assert.StartsWith("6.5 The aggregate quantity of water", abstractionLimitsPoint.Text!.First().Text);
        Assert.Single(abstractionLimitsPoint.SubResults);
        
        var config = await LookupConfigurationAsync(regionCode, TestConfig.PdfFolder);
        
        var licenceSets = await AbstractionLicenceSchemaConverter.ToLicenceSetsAsync(
            resultFull,
            _pdfDataExtractor,
            0,
            config,
            AbsLicCacheService,
            NaldDataLookupService);
        
        Assert.Equal(2, licenceSets.Count);
        Assert.Equal(LicenceSetType.LicencesGroupedByLineage, licenceSets[0].LicenceSetType);
        Assert.Equal(LicenceSetType.LicencesGroupedByOtherThenLimitsAndLineage, licenceSets[1].LicenceSetType);
        
        Assert.Equal(2, licenceSets.Last().Licences.Length);
        var licence =  licenceSets.Last().Licences[1];
        Assert.Equal("NE/027/0028/068", licence.LicenceNumber!.Value);

        // 6.2 and 6.3 name their purpose, 4.1 and 4.2, so each is that purpose's own limit.
        // 6.1 repeats the figures 6.4 states as the aggregate and is one as well. 9.3 sits
        // outside condition 6 and was not part of the adjudication. Adjudicated by the business.
        Assert.NotNull(licence.AbstractionLimits.Individual);
        Assert.Equal(
            ["6.2", "6.3", "9.3"],
            licence.AbstractionLimits.Individual!
                .Select(i => i.DocumentIdentifier)
                .OrderBy(identifier => identifier)
                .ToArray());

        Assert.NotNull(licence.AbstractionLimits.Aggregates);
        Assert.Equal(
            ["6.1", "6.4", "6.5"],
            licence.AbstractionLimits.Aggregates!
                .Select(a => a.DocumentIdentifier)
                .OrderBy(identifier => identifier)
                .ToArray());
        
        Assert.NotNull(licence.LinkedLicences);
        Assert.NotEmpty(licence.LinkedLicences);
    }
    
    [Fact]
    public async Task When_DefinitionOfYearIsInAdditionalInformation_ThenItIsFound()
    {
        // Arrange
        const int regionCode = 1;

        // Section 6 has no year definition; it is in Additional Information > Important Notes >
        // Abstraction period details
        const string filename = "12505044__60331a5a-3bef-5e4f-4787-412521e086ca.pdf";

        // Act
        var resultFull = await GetMatchesAsync(filename, regionCode);

        var licenceSets = await AbstractionLicenceSchemaConverter.ToLicenceSetsAsync(
            resultFull,
            _pdfDataExtractor,
            0,
            await LookupConfigurationAsync(regionCode, TestConfig.PdfFolder),
            AbsLicCacheService,
            NaldDataLookupService);

        // Assert
        var licence = licenceSets
            .SelectMany(set => set.Licences)
            .First(l => l.LicenceNumber?.Value == "1/25/05/044");

        var definitionOfYear = licence.DefinitionOfYear;
        Assert.NotNull(definitionOfYear);
        Assert.Equal("1 April", definitionOfYear.StartDate);
        Assert.Equal("31 March", definitionOfYear.EndDate);
        Assert.True(definitionOfYear.Inclusive);
        Assert.Equal(AbstractionPeriodType.SetPeriod, definitionOfYear.PeriodType);

        var containedIn = Assert.Single(definitionOfYear.ContainedIn!);
        Assert.Equal("Additional", containedIn.SectionName);
        Assert.Equal(InformationSource.Document, containedIn.Source);
        Assert.NotNull(containedIn.PageNumber);
    }

    [Fact]
    public async Task When_SectionSixIsSplitByCutoffHeadings_ThenEachAggregateTakesTheHeadingAboveIt()
    {
        // Arrange
        const int regionCode = 3;

        // Section 6 is two blocks: "Up to and including 31 March 2025" heads 6.1-6.3, and
        // "From 1 April 2025" heads 6.4-6.6. Only 6.3 and 6.6 become aggregates.
        const string filename = "22634031__f97d504b-c1a4-4ee3-a1b1-705409318ac0.pdf";

        // Act
        var resultFull = await GetMatchesAsync(filename, regionCode);

        var licenceSets = await AbstractionLicenceSchemaConverter.ToLicenceSetsAsync(
            resultFull,
            _pdfDataExtractor,
            0,
            await LookupConfigurationAsync(regionCode, TestConfig.PdfFolder),
            AbsLicCacheService,
            NaldDataLookupService);

        // Assert
        var licence = licenceSets
            .SelectMany(set => set.Licences)
            .First(l => l.LicenceNumber?.Value == "2/26/34/031");

        var aggregates = licence.AbstractionLimits.Aggregates ?? [];

        var six3 = aggregates.FirstOrDefault(a => a.DocumentIdentifier == "6.3");
        var six6 = aggregates.FirstOrDefault(a => a.DocumentIdentifier == "6.6");

        Assert.NotNull(six3);
        Assert.NotNull(six6);

        Assert.Equal(CutoffType.Upto, six3.TimeCutoff?.CutoffType);
        Assert.Equal("31 March 2025", six3.TimeCutoff?.Date);

        Assert.Equal(CutoffType.From, six6.TimeCutoff?.CutoffType);
        Assert.Equal("1 April 2025", six6.TimeCutoff?.Date);
    }

    [Fact]
    public async Task When_TheCutoffIsTheParentClausesOwnText_ThenItsSubClausesTakeIt()
    {
        // Arrange
        const int regionCode = 3;

        // 6.1 and 6.2 are themselves the cutoff headings, and the aggregate 6.1.3 sits under
        // 6.1's with its siblings in between.
        const string filename = "22728177__6d5da0c9-e9dc-81c7-31d0-5d93bc113af4.pdf";

        // Act
        var resultFull = await GetMatchesAsync(filename, regionCode);

        var licenceSets = await AbstractionLicenceSchemaConverter.ToLicenceSetsAsync(
            resultFull,
            _pdfDataExtractor,
            0,
            await LookupConfigurationAsync(regionCode, TestConfig.PdfFolder),
            AbsLicCacheService,
            NaldDataLookupService);

        // Assert
        var licence = licenceSets
            .SelectMany(set => set.Licences)
            .First(l => l.LicenceNumber?.Value == "2/27/28/177");

        var aggregate = Assert.Single(
            licence.AbstractionLimits.Aggregates!.Where(a => a.DocumentIdentifier == "6.1.3"));

        Assert.Equal(CutoffType.Upto, aggregate.TimeCutoff?.CutoffType);
        Assert.Equal("31 March 2027", aggregate.TimeCutoff?.Date);
    }
}
