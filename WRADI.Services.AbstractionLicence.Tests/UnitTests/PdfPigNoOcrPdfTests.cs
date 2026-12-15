using System.Globalization;
using WALE.ProcessFile.Core.Configuration;
using WALE.ProcessFile.Core.Models;
using WALE.ProcessFile.Core.Models.Dms;
using WRADI.Core.AbstractionLicence.Enums;
using WRADI.Core.AbstractionLicence.Models;
using WRADI.DocumentType.AbstractionLicence.Configuration;
using WRADI.DocumentType.AbstractionLicence.Converters;
using WRADI.Services.AbstractionLicence.Tests.Helper;

namespace WRADI.Services.AbstractionLicence.Tests.UnitTests;

public class PdfPigNoOcrPdfTests
{
    [Fact]
    public async Task When2LicencesOnly1LinksToTheOther_ThenDiscrepanciesSetUpOkay()
    {
        var licence1MatchesResult = GetLicenceMatchesResult(
            "1/01/01/001",
            "30 cubic meters per day in aggregate with 1/01/01/002",
            "30",
            "cubic meters",
            ["1/01/01/002"]);
        
        var licence2MatchesResult = GetLicenceMatchesResult(
            "1/01/01/002",
            "30 cubic meters per day",
            "30",
            "cubic meters",
            []);
        
        var data = new Dictionary<string, MatchesResult>
        {
            { "1/01/01/002", licence2MatchesResult }
        };
        
        var lookupConfig = new LookupConfiguration(
            AbstractionLicenceLabelConfiguration.GetLabels(),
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

        var licenceSets = await AbstractionLicenceSchemaConverter.ToLicenceSetsAsync(
            licence1MatchesResult,
            new TestPdfDataExtractorService(data),
            -1,
            lookupConfig,
            null,
            new TestNaldDataLookupService(),
            dmsDataForFile: new DmsFileData());
        
        // Check aggregate sets in the big group1
        const string expectedLicenceSetId = "LIM10101001-10101002";
        
        Assert.NotNull(licenceSets);
        Assert.Single(licenceSets);
        Assert.Equal(expectedLicenceSetId, licenceSets[0].LicenceSetId);
        
        // Aggregate licence set group
        Assert.Equal(2, licenceSets[0].Licences.Length);

        // Check licence limits in the big group
        var licence1 = licenceSets[0].Licences[0];
        Assert.Equal("1/01/01/001", licence1.LicenceNumber!.Value);            
        
        Assert.Single(licence1.LinkedLicences);
        Assert.Equal("1/01/01/002", licence1.LinkedLicences[0].LicenceNumber);
        Assert.Single(licence1.LinkedLicences[0].ContainedIn!);
        Assert.Equal(InformationDirection.Outgoing, licence1.LinkedLicences[0].ContainedIn![0].Direction);
        
        Assert.NotNull(licence1.AbstractionLimits.Aggregates);
        Assert.Single(licence1.AbstractionLimits.Aggregates);
        Assert.NotNull(licence1.AbstractionLimits.Aggregates[0]);
        Assert.Equal("10101001-LVUNKNOWN-LL-10101002-C30", licence1.AbstractionLimits.Aggregates[0].Id);
        Assert.True(licence1.AbstractionLimits.Aggregates[0].IsAsIssued);
        Assert.NotNull(licence1.AbstractionLimits.Aggregates[0].Discrepancies);
        Assert.True(licence1.AbstractionLimits.Aggregates[0].Discrepancies!.HasDiscrepancies);
        Assert.Single(licence1.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons);
        Assert.Equal(AggregateDifferenceName.NoIncomingVersionOfAggregate, licence1.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Name);
        Assert.Single(licence1.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Detail);
        Assert.Equal("No accompanying incoming link from 1/01/01/002", licence1.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Detail[0]);
        Assert.Equal("LIM10101001-10101002", licence1.AbstractionLimits.Aggregates[0].LicenceSetId);
        Assert.False(licence1.AbstractionLimits.Aggregates[0].ContainsLegalText);
        Assert.NotNull(licence1.AbstractionLimits.Aggregates[0].LinkedLicences);
        Assert.Single(licence1.AbstractionLimits.Aggregates[0].LinkedLicences!);
        Assert.Equal("1/01/01/002", licence1.AbstractionLimits.Aggregates[0].LinkedLicences![0]);
        Assert.NotNull(licence1.AbstractionLimits.Aggregates[0].Limits);
        Assert.Single(licence1.AbstractionLimits.Aggregates[0].Limits);
        Assert.Equal("cubic meters", licence1.AbstractionLimits.Aggregates[0].Limits[0].Units);
        Assert.Equal(30, licence1.AbstractionLimits.Aggregates[0].Limits[0].Value);
        Assert.Null(licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews);
        Assert.Single(licence1.LicenceSets);
        Assert.Equal(expectedLicenceSetId, licence1.LicenceSets[0].LicenceSetId);
        Assert.Equal(LicenceSetType.LicencesGroupedByAbstractionLimits, licence1.LicenceSets[0].LicenceSetType);
        
        var licence2 = licenceSets[0].Licences[1];
        Assert.Equal("1/01/01/002", licence2.LicenceNumber!.Value);            
        
        Assert.Single(licence2.LinkedLicences);
        Assert.Equal("1/01/01/001", licence2.LinkedLicences[0].LicenceNumber);
        Assert.Single(licence2.LinkedLicences[0].ContainedIn!);
        Assert.Equal(InformationDirection.Incoming, licence2.LinkedLicences[0].ContainedIn![0].Direction);

        Assert.Equal("10101001-LVUNKNOWN-LL-10101002-C30", licence2.AbstractionLimits.Aggregates![0].Id);
        Assert.False(licence2.AbstractionLimits.Aggregates[0].IsAsIssued);
        Assert.Null(licence2.AbstractionLimits.Aggregates[0].IssuedDocumentView); // 002 doesn't have a written linked licence at all
        Assert.Equal("1/01/01/001", licence2.AbstractionLimits.Aggregates![0].SourceLicenceNumber);
        Assert.NotNull(licence2.AbstractionLimits.Aggregates![0].Discrepancies);
        Assert.True(licence2.AbstractionLimits.Aggregates[0].Discrepancies!.HasDiscrepancies);
        Assert.Single(licence2.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons);
        Assert.Equal(AggregateDifferenceName.NoOutgoingVersionOfAggregate, licence2.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Name);
        Assert.Single(licence2.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Detail);
        Assert.Single(licence2.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Detail);
        Assert.Equal("1/01/01/002 does not link out to 1/01/01/001", licence2.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Detail[0]);
        Assert.Null(licence2.AbstractionLimits.Aggregates![0].OtherLicenceViews);
        Assert.Equal(expectedLicenceSetId, licence2.LicenceSets[0].LicenceSetId);
        Assert.Equal(LicenceSetType.LicencesGroupedByAbstractionLimits, licence2.LicenceSets[0].LicenceSetType);
        
        // Check aggregate sets
        Assert.NotNull(licenceSets[0].AggregateSets!);
        Assert.Single(licenceSets[0].AggregateSets!);
        Assert.Single(licenceSets[0].AggregateSets!);
        Assert.Equal("10101001-LVUNKNOWN-LL-10101002-C30", licenceSets[0].AggregateSets![0].Id);
        Assert.Null(licenceSets[0].AggregateSets![0].LicenceSetId);
        Assert.Equal("1/01/01/001", licenceSets[0].AggregateSets![0].SourceLicenceNumber);
        Assert.Null(licenceSets[0].AggregateSets![0].IsAsIssued);
        Assert.Null(licenceSets[0].AggregateSets![0].IssuedDocumentView);
        Assert.NotNull(licenceSets[0].AggregateSets![0].Discrepancies);
        Assert.True(licenceSets[0].AggregateSets![0].Discrepancies!.HasDiscrepancies);
        Assert.Single(licenceSets[0].AggregateSets![0].Discrepancies!.Reasons);
        Assert.Equal(AggregateDifferenceName.NoIncomingVersionOfAggregate, licenceSets[0].AggregateSets![0].Discrepancies!.Reasons[0].Name);
        Assert.Single(licenceSets[0].AggregateSets![0].Discrepancies!.Reasons[0].Detail);
        Assert.Equal("No accompanying incoming link from 1/01/01/002", licenceSets[0].AggregateSets![0].Discrepancies!.Reasons[0].Detail[0]);
        Assert.Null(licenceSets[0].AggregateSets![0].OtherLicenceViews);
        Assert.Single(licenceSets[0].AggregateSets![0].LinkedLicences!);
        Assert.Single(licenceSets[0].AggregateSets![0].Limits);
        Assert.Equal(30, licenceSets[0].AggregateSets![0].Limits[0].Value);
    }
    
    [Theory]
    [InlineData(false, null, false)] // NO issue dates, legal text NOT SET
    [InlineData(true, null, false)]// NO issue dates, legal text IS SET
    [InlineData(false, "2026-01-01|2026-01-01|2026-01-01", false)] // All SAME issue dates, legal text NOT SET
    [InlineData(true, "2026-01-01|2026-01-01|2026-01-01", false)] // All SAME issue dates, legal text IS SET
    [InlineData(false, "2026-03-01|2026-02-01|2026-01-01", true)] // First issue date is newest, legal text NOT SET
    [InlineData(true, "2026-03-01|2026-02-01|2026-01-01", true)] // First issue date is newest, legal text IS SET
    public async Task When3LicencesEachLinkingToEachOther_SameLicences_AllValuesMatch_ThenAllGood(
        bool includeLegalText,
        string? issueDatesStr,
        bool expectedDiscrepancies)
    {
        var issueDates = issueDatesStr?.Split('|').Select(DateTime.Parse).ToArray();
        var expectedIssueDate1Str = issueDates?[0].ToString("yyyyMMdd") ?? "UNKNOWN";
        var expectedIssueDate2Str = issueDates?[1].ToString("yyyyMMdd") ?? "UNKNOWN";
        var expectedIssueDate3Str = issueDates?[2].ToString("yyyyMMdd") ?? "UNKNOWN";
        
        var licence1MatchesResult = GetLicenceMatchesResult(
            "1/01/01/001",
            "30 cubic meters per day in aggregate with 1/01/01/002 and 1/01/01/003",
            "30",
            "cubic meters",
            ["1/01/01/002", "1/01/01/003"],
            includeLegalText,
            issueDates?[0]);
        
        var licence2MatchesResult = GetLicenceMatchesResult(
            "1/01/01/002",
            "30 cubic meters per day in aggregate with 1/01/01/001 and 1/01/01/003",
            "30",
            "cubic meters",
            ["1/01/01/001", "1/01/01/003"],
            includeLegalText,
            issueDates?[1]);
        
        var licence3MatchesResult = GetLicenceMatchesResult(
            "1/01/01/003",
            "30 cubic meters per day in aggregate with 1/01/01/001 and 1/01/01/002",
            "30",
            "cubic meters",
            ["1/01/01/001", "1/01/01/002"],
            includeLegalText,
            issueDates?[2]);

        var data = new Dictionary<string, MatchesResult>
        {
            { "1/01/01/002", licence2MatchesResult },
            { "1/01/01/003", licence3MatchesResult }
        };
        
        var lookupConfig = new LookupConfiguration(
            AbstractionLicenceLabelConfiguration.GetLabels(),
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

        var licenceSets = await AbstractionLicenceSchemaConverter.ToLicenceSetsAsync(
            licence1MatchesResult,
            new TestPdfDataExtractorService(data),
            -1,
            lookupConfig,
            null,
            new TestNaldDataLookupService(),
            dmsDataForFile: new DmsFileData());
        
        // Check aggregate sets in the big group
        const string expectedLicenceSetId = "LIM10101001-10101002-10101003";
        
        Assert.NotNull(licenceSets);
        Assert.Single(licenceSets);
        Assert.Equal(expectedLicenceSetId, licenceSets[0].LicenceSetId);
        
        // Aggregate licence set group
        Assert.Equal(3, licenceSets[0].Licences.Length);

        // Check licence limits in the big group
        var licence1 = licenceSets[0].Licences[0];
        Assert.Equal("1/01/01/001", licence1.LicenceNumber!.Value);
        Assert.Equal(issueDates?[0], licence1.LicenceVersion.IssueDate);
        
        Assert.Equal(2, licence1.LinkedLicences.Length);
        Assert.Equal("1/01/01/002", licence1.LinkedLicences[0].LicenceNumber);
        Assert.Equal(2, licence1.LinkedLicences[0].ContainedIn!.Length);
        Assert.Equal(InformationDirection.Outgoing, licence1.LinkedLicences[0].ContainedIn![0].Direction);
        Assert.Equal(InformationDirection.Incoming, licence1.LinkedLicences[0].ContainedIn![1].Direction);
        Assert.Equal("1/01/01/003", licence1.LinkedLicences[1].LicenceNumber);
        Assert.Equal(2, licence1.LinkedLicences[1].ContainedIn!.Length);
        Assert.Equal(InformationDirection.Outgoing, licence1.LinkedLicences[1].ContainedIn![0].Direction);
        Assert.Equal(InformationDirection.Incoming, licence1.LinkedLicences[1].ContainedIn![1].Direction);
        
        Assert.NotNull(licence1.AbstractionLimits.Aggregates);
        Assert.Single(licence1.AbstractionLimits.Aggregates);
        Assert.NotNull(licence1.AbstractionLimits.Aggregates[0]);
        Assert.Equal($"10101001-LV{expectedIssueDate1Str}-LL-10101002-10101003-C30", licence1.AbstractionLimits.Aggregates[0].Id);
        Assert.Equal("LIM10101001-10101002-10101003", licence1.AbstractionLimits.Aggregates[0].LicenceSetId);
        Assert.Equal(includeLegalText, licence1.AbstractionLimits.Aggregates[0].ContainsLegalText);
        Assert.True(licence1.AbstractionLimits.Aggregates[0].IsAsIssued);
        Assert.Null(licence1.AbstractionLimits.Aggregates[0].IssuedDocumentView);
        Assert.Equal(issueDates?[0], licence1.AbstractionLimits.Aggregates[0].IssuedDate);
        Assert.NotNull(licence1.AbstractionLimits.Aggregates[0].LinkedLicences);
        Assert.Equal(2, licence1.AbstractionLimits.Aggregates[0].LinkedLicences!.Length);
        Assert.Equal("1/01/01/002", licence1.AbstractionLimits.Aggregates[0].LinkedLicences![0]);
        Assert.Equal("1/01/01/003", licence1.AbstractionLimits.Aggregates[0].LinkedLicences![1]);
        Assert.NotNull(licence1.AbstractionLimits.Aggregates[0].Limits);
        Assert.Single(licence1.AbstractionLimits.Aggregates[0].Limits);
        Assert.Equal("cubic meters", licence1.AbstractionLimits.Aggregates[0].Limits[0].Units);
        Assert.Equal(30, licence1.AbstractionLimits.Aggregates[0].Limits[0].Value);

        if (expectedDiscrepancies)
        {
            Assert.NotNull(licence1.AbstractionLimits.Aggregates[0].Discrepancies);
            Assert.Single(licence1.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons);
            Assert.Equal(AggregateDifferenceName.IsNewerButOtherwiseIdentical,
                licence1.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Name);
            Assert.Equal(2,
                licence1.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Detail.Length);
            Assert.Equal(
                "The aggregate is newer (01/03/2026) then view 10101002-LV20260201-LL-10101001-10101003-C30 (01/02/2026)",
                licence1.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Detail[0]);
            Assert.Equal(
                "The aggregate is newer (01/03/2026) then view 10101003-LV20260101-LL-10101001-10101002-C30 (01/01/2026)",
                licence1.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Detail[1]);
        }
        else
        {
            Assert.Null(licence1.AbstractionLimits.Aggregates[0].Discrepancies);
        }

        Assert.NotNull(licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews);
        Assert.Equal(2, licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews!.Length);
        Assert.Equal($"10101002-LV{expectedIssueDate2Str}-LL-10101001-10101003-C30", licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Id);
        Assert.Null(licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].IsAsIssued);
        Assert.Single(licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences);

        if (expectedDiscrepancies)
        {
            Assert.Equal(AggregateDifferenceName.IsOlderButOtherwiseIdentical,
                licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[0].Name);
            Assert.Single(licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[0].Detail);
            Assert.Equal(
                "The view is older (01/02/2026) then the aggregate (01/03/2026)",
                licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[0].Detail[0]);
        }
        else
        {
            Assert.Equal(AggregateDifferenceName.DifferentOrderOnly,
                licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[0].Name);
            Assert.Single(licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[0].Detail);
            Assert.Equal(
                "Aggregates are the same (only different by the perspective of which licence they were found in)",
                licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[0].Detail[0]);
        }

        Assert.Equal(100, licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].PercentageSimilarity);
        Assert.Equal($"10101003-LV{expectedIssueDate3Str}-LL-10101001-10101002-C30", licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].Id);
        Assert.Null(licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].IsAsIssued);
        
        Assert.Single(licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].Differences);

        if (expectedDiscrepancies)
        {
            Assert.Equal(AggregateDifferenceName.IsOlderButOtherwiseIdentical,
                licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].Differences[0].Name);
            Assert.Equal(
                "The view is older (01/01/2026) then the aggregate (01/03/2026)",
                licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].Differences[0].Detail[0]);
        }
        else
        {
            Assert.Equal(AggregateDifferenceName.DifferentOrderOnly,
                licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].Differences[0].Name);
            Assert.Equal(
                "Aggregates are the same (only different by the perspective of which licence they were found in)",
                licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].Differences[0].Detail[0]);
        }

        Assert.Equal(100, licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].PercentageSimilarity);
        Assert.Single(licence1.LicenceSets);
        Assert.Equal(expectedLicenceSetId, licence1.LicenceSets[0].LicenceSetId);
        Assert.Equal(LicenceSetType.LicencesGroupedByAbstractionLimits, licence1.LicenceSets[0].LicenceSetType);
        
        var licence2 = licenceSets[0].Licences[1];
        Assert.Equal("1/01/01/002", licence2.LicenceNumber!.Value);            
        
        Assert.Equal(2, licence2.LinkedLicences.Length);
        Assert.Equal("1/01/01/001", licence2.LinkedLicences[0].LicenceNumber);
        Assert.Equal(2, licence2.LinkedLicences[0].ContainedIn!.Length);
        Assert.Equal(InformationDirection.Outgoing, licence2.LinkedLicences[0].ContainedIn![0].Direction);
        Assert.Equal(InformationDirection.Incoming, licence2.LinkedLicences[0].ContainedIn![1].Direction);
        Assert.Equal("1/01/01/003", licence2.LinkedLicences[1].LicenceNumber);
        Assert.Equal(2, licence2.LinkedLicences[1].ContainedIn!.Length);
        Assert.Equal(InformationDirection.Outgoing, licence2.LinkedLicences[1].ContainedIn![0].Direction);
        Assert.Equal(InformationDirection.Incoming, licence2.LinkedLicences[1].ContainedIn![1].Direction);
        
        Assert.NotNull(licence2.AbstractionLimits.Aggregates);
        Assert.Single(licence2.AbstractionLimits.Aggregates);
        Assert.NotNull(licence2.AbstractionLimits.Aggregates[0]);
        Assert.Equal($"10101002-LV{expectedIssueDate2Str}-LL-10101001-10101003-C30", licence2.AbstractionLimits.Aggregates[0].Id);
        Assert.True(licence2.AbstractionLimits.Aggregates[0].IsAsIssued);
        Assert.Null(licence2.AbstractionLimits.Aggregates[0].IssuedDocumentView);
        Assert.Equal(includeLegalText, licence2.AbstractionLimits.Aggregates[0].ContainsLegalText);
        Assert.Equal(issueDates?[1], licence2.AbstractionLimits.Aggregates[0].IssuedDate);
        Assert.NotNull(licence2.AbstractionLimits.Aggregates[0].LinkedLicences);
        Assert.Equal(2, licence2.AbstractionLimits.Aggregates[0].LinkedLicences!.Length);
        Assert.Equal("1/01/01/001", licence2.AbstractionLimits.Aggregates[0].LinkedLicences![0]);
        Assert.Equal("1/01/01/003", licence2.AbstractionLimits.Aggregates[0].LinkedLicences![1]);
        Assert.NotNull(licence2.AbstractionLimits.Aggregates[0].Limits);
        Assert.Single(licence2.AbstractionLimits.Aggregates[0].Limits);
        Assert.Equal("cubic meters", licence2.AbstractionLimits.Aggregates[0].Limits[0].Units);
        Assert.Equal(30, licence2.AbstractionLimits.Aggregates[0].Limits[0].Value);

        if (expectedDiscrepancies)
        {
            Assert.NotNull(licence2.AbstractionLimits.Aggregates[0].Discrepancies);
            Assert.Equal(2, licence2.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons.Length);
            Assert.Equal(AggregateDifferenceName.IsOlderButOtherwiseIdentical,
                licence2.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Name);
            Assert.Single(licence2.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Detail);
            Assert.Equal(
                "The aggregate is older (01/02/2026) then view 10101001-LV20260301-LL-10101002-10101003-C30 (01/03/2026)",
                licence2.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Detail[0]);
        }
        else
        {
            Assert.Null(licence2.AbstractionLimits.Aggregates[0].Discrepancies);            
        }
        
        Assert.NotNull(licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews);
        Assert.Equal(2, licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews!.Length);
        Assert.Equal($"10101001-LV{expectedIssueDate1Str}-LL-10101002-10101003-C30", licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Id);
        Assert.Null(licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].IsAsIssued);
        Assert.Single(licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences);

        if (expectedDiscrepancies)
        {
            Assert.Equal(AggregateDifferenceName.IsNewerButOtherwiseIdentical,
                licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[0].Name);
            Assert.Equal(
                "The view is newer (01/03/2026) then the aggregate (01/02/2026)",
                licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[0].Detail[0]);
        }
        else
        {
            Assert.Equal(AggregateDifferenceName.DifferentOrderOnly, licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[0].Name);
            Assert.Single(licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[0].Detail);
            Assert.Equal("Aggregates are the same (only different by the perspective of which licence they were found in)", licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[0].Detail[0]);
        }
        
        Assert.Equal(100, licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].PercentageSimilarity);
        Assert.Equal($"10101003-LV{expectedIssueDate3Str}-LL-10101001-10101002-C30", licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].Id);
        Assert.Null(licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].IsAsIssued);

        if (expectedDiscrepancies)
        {
            Assert.Equal(AggregateDifferenceName.IsOlderButOtherwiseIdentical,
                licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].Differences[0].Name);
            Assert.Equal(
                "The view is older (01/01/2026) then the aggregate (01/02/2026)",
                licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].Differences[0].Detail[0]);
        }
        else
        {
            Assert.Equal(AggregateDifferenceName.DifferentOrderOnly, licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].Differences[0].Name);
            Assert.Single(licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].Differences[0].Detail);
            Assert.Equal("Aggregates are the same (only different by the perspective of which licence they were found in)", licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].Differences[0].Detail[0]);
        }
        
        Assert.Equal(100, licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].PercentageSimilarity);        
        Assert.Equal(expectedLicenceSetId, licence2.LicenceSets[0].LicenceSetId);
        Assert.Equal(LicenceSetType.LicencesGroupedByAbstractionLimits, licence2.LicenceSets[0].LicenceSetType);
        
        var licence3 = licenceSets[0].Licences[2];
        Assert.Equal("1/01/01/003", licence3.LicenceNumber!.Value);            
        
        Assert.Equal(2, licence3.LinkedLicences.Length);
        Assert.Equal("1/01/01/001", licence3.LinkedLicences[0].LicenceNumber);
        Assert.Equal(2, licence3.LinkedLicences[0].ContainedIn!.Length);
        Assert.Equal(InformationDirection.Outgoing, licence3.LinkedLicences[0].ContainedIn![0].Direction);
        Assert.Equal(InformationDirection.Incoming, licence3.LinkedLicences[0].ContainedIn![1].Direction);
        Assert.Equal("1/01/01/002", licence3.LinkedLicences[1].LicenceNumber);
        Assert.Equal(2, licence3.LinkedLicences[0].ContainedIn!.Length);
        Assert.Equal(InformationDirection.Outgoing, licence3.LinkedLicences[1].ContainedIn![0].Direction);
        Assert.Equal(InformationDirection.Incoming, licence3.LinkedLicences[1].ContainedIn![1].Direction);

        Assert.NotNull(licence3.AbstractionLimits.Aggregates);
        Assert.Single(licence3.AbstractionLimits.Aggregates);
        Assert.NotNull(licence3.AbstractionLimits.Aggregates[0]);
        Assert.Equal($"10101003-LV{expectedIssueDate3Str}-LL-10101001-10101002-C30", licence3.AbstractionLimits.Aggregates[0].Id);
        Assert.True(licence3.AbstractionLimits.Aggregates[0].IsAsIssued);
        Assert.Null(licence3.AbstractionLimits.Aggregates[0].IssuedDocumentView);
        Assert.Equal(includeLegalText, licence3.AbstractionLimits.Aggregates[0].ContainsLegalText);
        Assert.Equal(issueDates?[2], licence3.AbstractionLimits.Aggregates[0].IssuedDate);
        Assert.NotNull(licence3.AbstractionLimits.Aggregates[0].LinkedLicences);
        Assert.Equal(2, licence3.AbstractionLimits.Aggregates[0].LinkedLicences!.Length);
        Assert.Equal("1/01/01/001", licence3.AbstractionLimits.Aggregates[0].LinkedLicences![0]);
        Assert.Equal("1/01/01/002", licence3.AbstractionLimits.Aggregates[0].LinkedLicences![1]);
        Assert.NotNull(licence3.AbstractionLimits.Aggregates[0].Limits);
        Assert.Single(licence3.AbstractionLimits.Aggregates[0].Limits);
        Assert.Equal("cubic meters", licence3.AbstractionLimits.Aggregates[0].Limits[0].Units);
        Assert.Equal(30, licence3.AbstractionLimits.Aggregates[0].Limits[0].Value);

        if (expectedDiscrepancies)
        {
            Assert.NotNull(licence3.AbstractionLimits.Aggregates[0].Discrepancies);
        }
        else
        {
            Assert.Null(licence3.AbstractionLimits.Aggregates[0].Discrepancies);            
        }
        
        Assert.NotNull(licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews);
        Assert.Equal(2, licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews!.Length);
        Assert.Equal($"10101001-LV{expectedIssueDate1Str}-LL-10101002-10101003-C30", licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Id);
        Assert.Null(licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].IsAsIssued);

        if (expectedDiscrepancies)
        {
            Assert.Equal(AggregateDifferenceName.IsNewerButOtherwiseIdentical,
                licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[0].Name);
            Assert.Equal(
                "The view is newer (01/03/2026) then the aggregate (01/01/2026)",
                licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[0].Detail[0]);
        }
        else
        {
            Assert.Equal(AggregateDifferenceName.DifferentOrderOnly,
                licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[0].Name);
            Assert.Single(licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[0].Detail);
            Assert.Equal(
                "Aggregates are the same (only different by the perspective of which licence they were found in)",
                licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[0].Detail[0]);
        }

        Assert.Equal(100, licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].PercentageSimilarity);
        Assert.Equal($"10101002-LV{expectedIssueDate2Str}-LL-10101001-10101003-C30", licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].Id);
        Assert.Null(licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].IsAsIssued);

        if (expectedDiscrepancies)
        {
            Assert.Equal(AggregateDifferenceName.IsNewerButOtherwiseIdentical,
                licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].Differences[0].Name);
            Assert.Equal(
                "The view is newer (01/02/2026) then the aggregate (01/01/2026)",
                licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].Differences[0].Detail[0]);
        }
        else
        {
            Assert.Equal(AggregateDifferenceName.DifferentOrderOnly,
                licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].Differences[0].Name);
            Assert.Single(licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].Differences[0].Detail);
            Assert.Equal(
                "Aggregates are the same (only different by the perspective of which licence they were found in)",
                licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].Differences[0].Detail[0]);
        }

        Assert.Equal(100, licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].PercentageSimilarity);
        Assert.Equal(expectedLicenceSetId, licence3.LicenceSets[0].LicenceSetId);
        Assert.Equal(LicenceSetType.LicencesGroupedByAbstractionLimits, licence3.LicenceSets[0].LicenceSetType);
        
        // Check aggregate sets
        Assert.NotNull(licenceSets[0].AggregateSets!);
        Assert.Single(licenceSets[0].AggregateSets!);
        Assert.Single(licenceSets[0].AggregateSets!);
        Assert.Equal($"10101001-LV{expectedIssueDate1Str}-LL-10101002-10101003-C30", licenceSets[0].AggregateSets![0].Id);
        Assert.Null(licenceSets[0].AggregateSets![0].LicenceSetId);
        Assert.Equal("1/01/01/001", licenceSets[0].AggregateSets![0].SourceLicenceNumber);

        if (expectedDiscrepancies)
        {
            Assert.NotNull(licenceSets[0].AggregateSets![0].Discrepancies);
        }
        else
        {
            Assert.Null(licenceSets[0].AggregateSets![0].Discrepancies);
        }
        
        Assert.Null(licenceSets[0].AggregateSets![0].IssuedDocumentView);
        Assert.Null(licenceSets[0].AggregateSets![0].IsAsIssued);
        Assert.NotNull(licenceSets[0].AggregateSets![0].OtherLicenceViews);
        Assert.Equal(2, licenceSets[0].AggregateSets![0].OtherLicenceViews!.Length);
        Assert.Equal($"10101002-LV{expectedIssueDate2Str}-LL-10101001-10101003-C30", licenceSets[0].AggregateSets![0].OtherLicenceViews![0].Id);
        Assert.Null(licenceSets[0].AggregateSets![0].OtherLicenceViews![0].IsAsIssued);
        Assert.Single(licenceSets[0].AggregateSets![0].OtherLicenceViews![0].Differences);

        if (expectedDiscrepancies)
        {
            Assert.Equal(AggregateDifferenceName.IsOlderButOtherwiseIdentical,
                licenceSets[0].AggregateSets![0].OtherLicenceViews![0].Differences[0].Name);
            Assert.Equal(
                "The view is older (01/02/2026) then the aggregate (01/03/2026)",
                licenceSets[0].AggregateSets![0].OtherLicenceViews![0].Differences[0].Detail[0]);
        }
        else
        {
            Assert.Equal(AggregateDifferenceName.DifferentOrderOnly,
                licenceSets[0].AggregateSets![0].OtherLicenceViews![0].Differences[0].Name);
            Assert.Single(licenceSets[0].AggregateSets![0].OtherLicenceViews![0].Differences[0].Detail);
            Assert.Equal(
                "Aggregates are the same (only different by the perspective of which licence they were found in)",
                licenceSets[0].AggregateSets![0].OtherLicenceViews![0].Differences[0].Detail[0]);
        }

        Assert.Equal("1/01/01/002", licenceSets[0].AggregateSets![0].OtherLicenceViews![0].SourceLicenceNumber);
        Assert.Equal(2, licenceSets[0].AggregateSets![0].OtherLicenceViews![0].LinkedLicences!.Length);
        Assert.Single(licenceSets[0].AggregateSets![0].OtherLicenceViews![0].Limits);
        Assert.Equal(30, licenceSets[0].AggregateSets![0].OtherLicenceViews![0].Limits[0].Value);
        Assert.Equal($"10101003-LV{expectedIssueDate3Str}-LL-10101001-10101002-C30", licenceSets[0].AggregateSets![0].OtherLicenceViews![1].Id);
        Assert.Null(licenceSets[0].AggregateSets![0].OtherLicenceViews![1].IsAsIssued);
        Assert.Single(licenceSets[0].AggregateSets![0].OtherLicenceViews![1].Differences);

        if (expectedDiscrepancies)
        {
            Assert.Equal(AggregateDifferenceName.IsOlderButOtherwiseIdentical,
                licenceSets[0].AggregateSets![0].OtherLicenceViews![1].Differences[0].Name);
            Assert.Equal(
                "The view is older (01/01/2026) then the aggregate (01/03/2026)",
                licenceSets[0].AggregateSets![0].OtherLicenceViews![1].Differences[0].Detail[0]);
        }
        else
        {
            Assert.Equal(AggregateDifferenceName.DifferentOrderOnly,
                licenceSets[0].AggregateSets![0].OtherLicenceViews![1].Differences[0].Name);
            Assert.Single(licenceSets[0].AggregateSets![0].OtherLicenceViews![1].Differences[0].Detail);
            Assert.Equal(
                "Aggregates are the same (only different by the perspective of which licence they were found in)",
                licenceSets[0].AggregateSets![0].OtherLicenceViews![1].Differences[0].Detail[0]);
        }

        Assert.Equal("1/01/01/003", licenceSets[0].AggregateSets![0].OtherLicenceViews![1].SourceLicenceNumber);
        Assert.Equal(includeLegalText, licenceSets[0].AggregateSets![0].OtherLicenceViews![1].ContainsLegalText);
        Assert.Equal(2, licenceSets[0].AggregateSets![0].OtherLicenceViews![1].LinkedLicences!.Length);
        Assert.Single(licenceSets[0].AggregateSets![0].OtherLicenceViews![1].Limits);
        Assert.Equal(30, licenceSets[0].AggregateSets![0].OtherLicenceViews![1].Limits[0].Value);
        Assert.Equal(2, licenceSets[0].AggregateSets![0].LinkedLicences!.Length);
        Assert.Single(licenceSets[0].AggregateSets![0].Limits);
        Assert.Equal(30, licenceSets[0].AggregateSets![0].Limits[0].Value);
    }
    
    [Theory]
    [InlineData(false, "2026-01-01|2026-03-01|2026-02-01")] // Second issue date is newest, legal text NOT SET
    [InlineData(true, "2026-01-01|2026-03-01|2026-02-01")] // Second issue date is newest, legal text IS SET
    public async Task When3LicencesEachLinkingToEachOther_SameLicences_AllValuesMatch_SecondIsNewestThenAllGood(
        bool includeLegalText,
        string? issueDatesStr)
    {
        var issueDates = issueDatesStr?.Split('|').Select(DateTime.Parse).ToArray();
        var expectedIssueDate1Str = issueDates?[0].ToString("yyyyMMdd") ?? "UNKNOWN";
        var expectedIssueDate2Str = issueDates?[1].ToString("yyyyMMdd") ?? "UNKNOWN";
        var expectedIssueDate3Str = issueDates?[2].ToString("yyyyMMdd") ?? "UNKNOWN";
        
        var licence1MatchesResult = GetLicenceMatchesResult(
            "1/01/01/001",
            "30 cubic meters per day in aggregate with 1/01/01/002 and 1/01/01/003",
            "30",
            "cubic meters",
            ["1/01/01/002", "1/01/01/003"],
            includeLegalText,
            issueDates?[0]);
        
        var licence2MatchesResult = GetLicenceMatchesResult(
            "1/01/01/002",
            "30 cubic meters per day in aggregate with 1/01/01/001 and 1/01/01/003",
            "30",
            "cubic meters",
            ["1/01/01/001", "1/01/01/003"],
            includeLegalText,
            issueDates?[1]);
        
        var licence3MatchesResult = GetLicenceMatchesResult(
            "1/01/01/003",
            "30 cubic meters per day in aggregate with 1/01/01/001 and 1/01/01/002",
            "30",
            "cubic meters",
            ["1/01/01/001", "1/01/01/002"],
            includeLegalText,
            issueDates?[2]);

        var data = new Dictionary<string, MatchesResult>
        {
            { "1/01/01/002", licence2MatchesResult },
            { "1/01/01/003", licence3MatchesResult }
        };
        
        var lookupConfig = new LookupConfiguration(
            AbstractionLicenceLabelConfiguration.GetLabels(),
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

        var licenceSets = await AbstractionLicenceSchemaConverter.ToLicenceSetsAsync(
            licence1MatchesResult,
            new TestPdfDataExtractorService(data),
            -1,
            lookupConfig,
            null,
            new TestNaldDataLookupService(),
            dmsDataForFile: new DmsFileData());
        
        // Check aggregate sets in the big group
        const string expectedLicenceSetId = "LIM10101001-10101002-10101003";
        
        Assert.NotNull(licenceSets);
        Assert.Single(licenceSets);
        Assert.Equal(expectedLicenceSetId, licenceSets[0].LicenceSetId);
        
        // Aggregate licence set group
        Assert.Equal(3, licenceSets[0].Licences.Length);

        // Check licence limits in the big group
        var licence1 = licenceSets[0].Licences[0];
        Assert.Equal("1/01/01/001", licence1.LicenceNumber!.Value);
        Assert.Equal(issueDates?[0], licence1.LicenceVersion.IssueDate);
        
        Assert.Equal(2, licence1.LinkedLicences.Length);
        Assert.Equal("1/01/01/002", licence1.LinkedLicences[0].LicenceNumber);
        Assert.Equal(2, licence1.LinkedLicences[0].ContainedIn!.Length);
        Assert.Equal(InformationDirection.Outgoing, licence1.LinkedLicences[0].ContainedIn![0].Direction);
        Assert.Equal(InformationDirection.Incoming, licence1.LinkedLicences[0].ContainedIn![1].Direction);
        Assert.Equal("1/01/01/003", licence1.LinkedLicences[1].LicenceNumber);
        Assert.Equal(2, licence1.LinkedLicences[1].ContainedIn!.Length);
        Assert.Equal(InformationDirection.Outgoing, licence1.LinkedLicences[1].ContainedIn![0].Direction);
        Assert.Equal(InformationDirection.Incoming, licence1.LinkedLicences[1].ContainedIn![1].Direction);
        
        Assert.NotNull(licence1.AbstractionLimits.Aggregates);
        Assert.Single(licence1.AbstractionLimits.Aggregates);
        Assert.NotNull(licence1.AbstractionLimits.Aggregates[0]);
        Assert.Equal($"10101001-LV{expectedIssueDate1Str}-LL-10101002-10101003-C30", licence1.AbstractionLimits.Aggregates[0].Id);
        Assert.Equal("LIM10101001-10101002-10101003", licence1.AbstractionLimits.Aggregates[0].LicenceSetId);
        Assert.True(licence1.AbstractionLimits.Aggregates[0].IsAsIssued);
        Assert.Null(licence1.AbstractionLimits.Aggregates[0].IssuedDocumentView);
        Assert.Equal(includeLegalText, licence1.AbstractionLimits.Aggregates[0].ContainsLegalText);
        Assert.Equal(issueDates?[0], licence1.AbstractionLimits.Aggregates[0].IssuedDate);
        Assert.NotNull(licence1.AbstractionLimits.Aggregates[0].LinkedLicences);
        Assert.Equal(2, licence1.AbstractionLimits.Aggregates[0].LinkedLicences!.Length);
        Assert.Equal("1/01/01/002", licence1.AbstractionLimits.Aggregates[0].LinkedLicences![0]);
        Assert.Equal("1/01/01/003", licence1.AbstractionLimits.Aggregates[0].LinkedLicences![1]);
        Assert.NotNull(licence1.AbstractionLimits.Aggregates[0].Limits);
        Assert.Single(licence1.AbstractionLimits.Aggregates[0].Limits);
        Assert.Equal("cubic meters", licence1.AbstractionLimits.Aggregates[0].Limits[0].Units);
        Assert.Equal(30, licence1.AbstractionLimits.Aggregates[0].Limits[0].Value);

        Assert.NotNull(licence1.AbstractionLimits.Aggregates[0].Discrepancies);
        Assert.Single(licence1.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons);
        Assert.Equal(AggregateDifferenceName.IsOlderButOtherwiseIdentical,
            licence1.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Name);
        Assert.Equal(2,
            licence1.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Detail.Length);
        Assert.Equal(
            "The aggregate is older (01/01/2026) then view 10101002-LV20260301-LL-10101001-10101003-C30 (01/03/2026)",
            licence1.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Detail[0]);
        Assert.Equal(
            "The aggregate is older (01/01/2026) then view 10101003-LV20260201-LL-10101001-10101002-C30 (01/02/2026)",
            licence1.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Detail[1]);

        Assert.NotNull(licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews);
        Assert.Equal(2, licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews!.Length);
        Assert.Equal($"10101002-LV{expectedIssueDate2Str}-LL-10101001-10101003-C30", licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Id);
        Assert.Null(licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].IsAsIssued);
        Assert.Single(licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences);

        Assert.Equal(AggregateDifferenceName.IsNewerButOtherwiseIdentical,
            licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[0].Name);
        Assert.Single(licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[0].Detail);
        Assert.Equal(
            "The view is newer (01/03/2026) then the aggregate (01/01/2026)",
            licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[0].Detail[0]);

        Assert.Equal(100, licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].PercentageSimilarity);
        Assert.Equal($"10101003-LV{expectedIssueDate3Str}-LL-10101001-10101002-C30", licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].Id);
        Assert.Null(licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].IsAsIssued);
        
        Assert.Single(licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].Differences);

        Assert.Equal(AggregateDifferenceName.IsNewerButOtherwiseIdentical,
            licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].Differences[0].Name);
        Assert.Equal(
            "The view is newer (01/02/2026) then the aggregate (01/01/2026)",
            licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].Differences[0].Detail[0]);

        Assert.Equal(100, licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].PercentageSimilarity);
        Assert.Single(licence1.LicenceSets);
        Assert.Equal(expectedLicenceSetId, licence1.LicenceSets[0].LicenceSetId);
        Assert.Equal(LicenceSetType.LicencesGroupedByAbstractionLimits, licence1.LicenceSets[0].LicenceSetType);
        
        var licence2 = licenceSets[0].Licences[1];
        Assert.Equal("1/01/01/002", licence2.LicenceNumber!.Value);            
        
        Assert.Equal(2, licence2.LinkedLicences.Length);
        Assert.Equal("1/01/01/001", licence2.LinkedLicences[0].LicenceNumber);
        Assert.Equal(2, licence2.LinkedLicences[0].ContainedIn!.Length);
        Assert.Equal(InformationDirection.Outgoing, licence2.LinkedLicences[0].ContainedIn![0].Direction);
        Assert.Equal(InformationDirection.Incoming, licence2.LinkedLicences[0].ContainedIn![1].Direction);
        Assert.Equal("1/01/01/003", licence2.LinkedLicences[1].LicenceNumber);
        Assert.Equal(2, licence2.LinkedLicences[1].ContainedIn!.Length);
        Assert.Equal(InformationDirection.Outgoing, licence2.LinkedLicences[1].ContainedIn![0].Direction);
        Assert.Equal(InformationDirection.Incoming, licence2.LinkedLicences[1].ContainedIn![1].Direction);
        
        Assert.NotNull(licence2.AbstractionLimits.Aggregates);
        Assert.Single(licence2.AbstractionLimits.Aggregates);
        Assert.NotNull(licence2.AbstractionLimits.Aggregates[0]);
        Assert.Equal($"10101002-LV{expectedIssueDate2Str}-LL-10101001-10101003-C30", licence2.AbstractionLimits.Aggregates[0].Id);
        Assert.True(licence2.AbstractionLimits.Aggregates[0].IsAsIssued);
        Assert.Null(licence2.AbstractionLimits.Aggregates[0].IssuedDocumentView);
        Assert.Equal(includeLegalText, licence2.AbstractionLimits.Aggregates[0].ContainsLegalText);
        Assert.Equal(issueDates?[1], licence2.AbstractionLimits.Aggregates[0].IssuedDate);
        Assert.NotNull(licence2.AbstractionLimits.Aggregates[0].LinkedLicences);
        Assert.Equal(2, licence2.AbstractionLimits.Aggregates[0].LinkedLicences!.Length);
        Assert.Equal("1/01/01/001", licence2.AbstractionLimits.Aggregates[0].LinkedLicences![0]);
        Assert.Equal("1/01/01/003", licence2.AbstractionLimits.Aggregates[0].LinkedLicences![1]);
        Assert.NotNull(licence2.AbstractionLimits.Aggregates[0].Limits);
        Assert.Single(licence2.AbstractionLimits.Aggregates[0].Limits);
        Assert.Equal("cubic meters", licence2.AbstractionLimits.Aggregates[0].Limits[0].Units);
        Assert.Equal(30, licence2.AbstractionLimits.Aggregates[0].Limits[0].Value);

        Assert.NotNull(licence2.AbstractionLimits.Aggregates[0].Discrepancies);
        Assert.Single(licence2.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons);
        Assert.Equal(AggregateDifferenceName.IsNewerButOtherwiseIdentical,
            licence2.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Name);
        Assert.Equal(2, licence2.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Detail.Length);
        Assert.Equal(
            "The aggregate is newer (01/03/2026) then view 10101001-LV20260101-LL-10101002-10101003-C30 (01/01/2026)",
            licence2.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Detail[0]);
        Assert.Equal(
            "The aggregate is newer (01/03/2026) then view 10101003-LV20260201-LL-10101001-10101002-C30 (01/02/2026)",
            licence2.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Detail[1]);
        
        Assert.NotNull(licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews);
        Assert.Equal(2, licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews!.Length);
        Assert.Equal($"10101001-LV{expectedIssueDate1Str}-LL-10101002-10101003-C30", licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Id);
        Assert.Null(licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].IsAsIssued);
        Assert.Single(licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences);

        Assert.Equal(AggregateDifferenceName.IsOlderButOtherwiseIdentical,
            licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[0].Name);
        Assert.Equal(
            "The view is older (01/01/2026) then the aggregate (01/03/2026)",
            licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[0].Detail[0]);
        
        Assert.Equal(100, licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].PercentageSimilarity);
        Assert.Equal($"10101003-LV{expectedIssueDate3Str}-LL-10101001-10101002-C30", licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].Id);
        Assert.Null(licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].IsAsIssued);

        Assert.Equal(AggregateDifferenceName.IsOlderButOtherwiseIdentical,
            licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].Differences[0].Name);
        Assert.Equal(
            "The view is older (01/02/2026) then the aggregate (01/03/2026)",
            licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].Differences[0].Detail[0]);
        
        Assert.Equal(100, licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].PercentageSimilarity);        
        Assert.Equal(expectedLicenceSetId, licence2.LicenceSets[0].LicenceSetId);
        Assert.Equal(LicenceSetType.LicencesGroupedByAbstractionLimits, licence2.LicenceSets[0].LicenceSetType);
        
        var licence3 = licenceSets[0].Licences[2];
        Assert.Equal("1/01/01/003", licence3.LicenceNumber!.Value);            
        
        Assert.Equal(2, licence3.LinkedLicences.Length);
        Assert.Equal("1/01/01/001", licence3.LinkedLicences[0].LicenceNumber);
        Assert.Equal(2, licence3.LinkedLicences[0].ContainedIn!.Length);
        Assert.Equal(InformationDirection.Outgoing, licence3.LinkedLicences[0].ContainedIn![0].Direction);
        Assert.Equal(InformationDirection.Incoming, licence3.LinkedLicences[0].ContainedIn![1].Direction);
        Assert.Equal("1/01/01/002", licence3.LinkedLicences[1].LicenceNumber);
        Assert.Equal(2, licence3.LinkedLicences[0].ContainedIn!.Length);
        Assert.Equal(InformationDirection.Outgoing, licence3.LinkedLicences[1].ContainedIn![0].Direction);
        Assert.Equal(InformationDirection.Incoming, licence3.LinkedLicences[1].ContainedIn![1].Direction);

        Assert.NotNull(licence3.AbstractionLimits.Aggregates);
        Assert.Single(licence3.AbstractionLimits.Aggregates);
        Assert.NotNull(licence3.AbstractionLimits.Aggregates[0]);
        Assert.Equal($"10101003-LV{expectedIssueDate3Str}-LL-10101001-10101002-C30", licence3.AbstractionLimits.Aggregates[0].Id);
        Assert.True(licence3.AbstractionLimits.Aggregates[0].IsAsIssued);
        Assert.Null(licence3.AbstractionLimits.Aggregates[0].IssuedDocumentView);
        Assert.Equal(includeLegalText, licence3.AbstractionLimits.Aggregates[0].ContainsLegalText);
        Assert.Equal(issueDates?[2], licence3.AbstractionLimits.Aggregates[0].IssuedDate);
        Assert.NotNull(licence3.AbstractionLimits.Aggregates[0].LinkedLicences);
        Assert.Equal(2, licence3.AbstractionLimits.Aggregates[0].LinkedLicences!.Length);
        Assert.Equal("1/01/01/001", licence3.AbstractionLimits.Aggregates[0].LinkedLicences![0]);
        Assert.Equal("1/01/01/002", licence3.AbstractionLimits.Aggregates[0].LinkedLicences![1]);
        Assert.NotNull(licence3.AbstractionLimits.Aggregates[0].Limits);
        Assert.Single(licence3.AbstractionLimits.Aggregates[0].Limits);
        Assert.Equal("cubic meters", licence3.AbstractionLimits.Aggregates[0].Limits[0].Units);
        Assert.Equal(30, licence3.AbstractionLimits.Aggregates[0].Limits[0].Value);

        {
            Assert.NotNull(licence3.AbstractionLimits.Aggregates[0].Discrepancies);
        }
        
        Assert.NotNull(licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews);
        Assert.Equal(2, licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews!.Length);
        Assert.Equal($"10101001-LV{expectedIssueDate1Str}-LL-10101002-10101003-C30", licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Id);
        Assert.Null(licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].IsAsIssued);

        Assert.Equal(AggregateDifferenceName.IsOlderButOtherwiseIdentical,
            licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[0].Name);
        Assert.Equal(
            "The view is older (01/01/2026) then the aggregate (01/02/2026)",
            licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[0].Detail[0]);

        Assert.Equal(100, licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].PercentageSimilarity);
        Assert.Equal($"10101002-LV{expectedIssueDate2Str}-LL-10101001-10101003-C30", licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].Id);
        Assert.Null(licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].IsAsIssued);

        Assert.Equal(AggregateDifferenceName.IsNewerButOtherwiseIdentical,
            licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].Differences[0].Name);
        Assert.Equal(
            "The view is newer (01/03/2026) then the aggregate (01/02/2026)",
            licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].Differences[0].Detail[0]);

        Assert.Equal(100, licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].PercentageSimilarity);
        Assert.Equal(expectedLicenceSetId, licence3.LicenceSets[0].LicenceSetId);
        Assert.Equal(LicenceSetType.LicencesGroupedByAbstractionLimits, licence3.LicenceSets[0].LicenceSetType);
        
        // Check aggregate sets
        Assert.NotNull(licenceSets[0].AggregateSets!);
        Assert.Single(licenceSets[0].AggregateSets!);
        Assert.Single(licenceSets[0].AggregateSets!);
        Assert.Equal($"10101002-LV{expectedIssueDate2Str}-LL-10101001-10101003-C30", licenceSets[0].AggregateSets![0].Id);
        Assert.Null(licenceSets[0].AggregateSets![0].LicenceSetId);
        Assert.Equal("1/01/01/002", licenceSets[0].AggregateSets![0].SourceLicenceNumber);

        Assert.NotNull(licenceSets[0].AggregateSets![0].Discrepancies);
        Assert.Single(licenceSets[0].AggregateSets![0].Discrepancies!.Reasons);
        Assert.Equal(AggregateDifferenceName.IsNewerButOtherwiseIdentical, licenceSets[0].AggregateSets![0].Discrepancies!.Reasons[0].Name);
        Assert.Equal(2, licenceSets[0].AggregateSets![0].Discrepancies!.Reasons[0].Detail.Length);
        Assert.Equal("The aggregate is newer (01/03/2026) then view 10101001-LV20260101-LL-10101002-10101003-C30 (01/01/2026)", licenceSets[0].AggregateSets![0].Discrepancies!.Reasons[0].Detail[0]);
        Assert.Equal("The aggregate is newer (01/03/2026) then view 10101003-LV20260201-LL-10101001-10101002-C30 (01/02/2026)", licenceSets[0].AggregateSets![0].Discrepancies!.Reasons[0].Detail[1]);
        
        Assert.NotNull(licenceSets[0].AggregateSets![0].OtherLicenceViews);
        Assert.Equal(2, licenceSets[0].AggregateSets![0].OtherLicenceViews!.Length);
        Assert.Equal($"10101001-LV{expectedIssueDate1Str}-LL-10101002-10101003-C30", licenceSets[0].AggregateSets![0].OtherLicenceViews![0].Id);
        Assert.Null(licenceSets[0].AggregateSets![0].OtherLicenceViews![0].IsAsIssued);
        Assert.Null(licenceSets[0].AggregateSets![0].OtherLicenceViews![0].IssuedDocumentView);
        Assert.Single(licenceSets[0].AggregateSets![0].OtherLicenceViews![0].Differences);

        Assert.Equal(AggregateDifferenceName.IsOlderButOtherwiseIdentical,
            licenceSets[0].AggregateSets![0].OtherLicenceViews![0].Differences[0].Name);
        Assert.Equal(
            "The view is older (01/01/2026) then the aggregate (01/03/2026)",
            licenceSets[0].AggregateSets![0].OtherLicenceViews![0].Differences[0].Detail[0]);

        Assert.Equal("1/01/01/001", licenceSets[0].AggregateSets![0].OtherLicenceViews![0].SourceLicenceNumber);
        Assert.Equal(2, licenceSets[0].AggregateSets![0].OtherLicenceViews![0].LinkedLicences!.Length);
        Assert.Single(licenceSets[0].AggregateSets![0].OtherLicenceViews![0].Limits);
        Assert.Equal(30, licenceSets[0].AggregateSets![0].OtherLicenceViews![0].Limits[0].Value);
        Assert.Equal($"10101003-LV{expectedIssueDate3Str}-LL-10101001-10101002-C30", licenceSets[0].AggregateSets![0].OtherLicenceViews![1].Id);
        Assert.Null(licenceSets[0].AggregateSets![0].OtherLicenceViews![1].IsAsIssued);
        Assert.Null(licenceSets[0].AggregateSets![0].OtherLicenceViews![1].IssuedDocumentView);
        Assert.Single(licenceSets[0].AggregateSets![0].OtherLicenceViews![1].Differences);

        Assert.Equal(AggregateDifferenceName.IsOlderButOtherwiseIdentical,
            licenceSets[0].AggregateSets![0].OtherLicenceViews![1].Differences[0].Name);
        Assert.Equal(
            "The view is older (01/02/2026) then the aggregate (01/03/2026)",
            licenceSets[0].AggregateSets![0].OtherLicenceViews![1].Differences[0].Detail[0]);

        Assert.Equal("1/01/01/003", licenceSets[0].AggregateSets![0].OtherLicenceViews![1].SourceLicenceNumber);
        Assert.Null(licenceSets[0].AggregateSets![0].OtherLicenceViews![1].IsAsIssued);
        Assert.Equal(includeLegalText, licenceSets[0].AggregateSets![0].OtherLicenceViews![1].ContainsLegalText);
        Assert.Equal(2, licenceSets[0].AggregateSets![0].OtherLicenceViews![1].LinkedLicences!.Length);
        Assert.Single(licenceSets[0].AggregateSets![0].OtherLicenceViews![1].Limits);
        Assert.Equal(30, licenceSets[0].AggregateSets![0].OtherLicenceViews![1].Limits[0].Value);
        Assert.Equal(2, licenceSets[0].AggregateSets![0].LinkedLicences!.Length);
        Assert.Single(licenceSets[0].AggregateSets![0].Limits);
        Assert.Equal(30, licenceSets[0].AggregateSets![0].Limits[0].Value);
    }
    
    [Fact]
    public async Task When3LicencesEachLinkingToEachOther_SameLicences_1ValueDoesNotMatchWhichIsAlsoNewest_ThenSingleLicenceSetWithSingleAggregateSetAnd2ViewsMade_HasDiscrepancyPropertySet()
    {
        var licence1MatchesResult = GetLicenceMatchesResult(
            "1/01/01/001",
            "30 cubic meters per day in aggregate with 1/01/01/002 and 1/01/01/003",
            "30",
            "cubic meters",
            ["1/01/01/002", "1/01/01/003"],
            issueDate: new DateTime(2026, 2, 1));
        
        var licence2MatchesResult = GetLicenceMatchesResult(
            "1/01/01/002",
            "30 cubic meters per day in aggregate with 1/01/01/001 and 1/01/01/003",
            "30",
            "cubic meters",
            ["1/01/01/001", "1/01/01/003"]
            ,
            issueDate: new DateTime(2026, 1, 1));
        
        var licence3MatchesResult = GetLicenceMatchesResult(
            "1/01/01/003",
            "60 cubic meters per day in aggregate with 1/01/01/001 and 1/01/01/002",
            "60",
            "cubic meters",
            ["1/01/01/001", "1/01/01/002"],
            issueDate: new DateTime(2026, 3, 1));

        var data = new Dictionary<string, MatchesResult>
        {
            { "1/01/01/002", licence2MatchesResult },
            { "1/01/01/003", licence3MatchesResult }
        };
        
        var lookupConfig = new LookupConfiguration(
            AbstractionLicenceLabelConfiguration.GetLabels(),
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

        var licenceSets = await AbstractionLicenceSchemaConverter.ToLicenceSetsAsync(
            licence1MatchesResult,
            new TestPdfDataExtractorService(data),
            -1,
            lookupConfig,
            null,
            new TestNaldDataLookupService(),
            dmsDataForFile: new DmsFileData());

        const string expectedLicenceSetId = "LIM10101001-10101002-10101003";
        
        // Check aggregate sets in the big group
        Assert.NotNull(licenceSets);
        Assert.Single(licenceSets);
        Assert.Equal(expectedLicenceSetId, licenceSets[0].LicenceSetId);

        Assert.Equal(3, licenceSets[0].Licences.Length); // Aggregate licence set group

        var licence1 = licenceSets[0].Licences[0];
        Assert.Equal("1/01/01/001", licence1.LicenceNumber!.Value);
        
        Assert.Equal(2, licence1.LinkedLicences.Length);
        Assert.Equal("1/01/01/002", licence1.LinkedLicences[0].LicenceNumber);
        Assert.Equal(2, licence1.LinkedLicences[0].ContainedIn!.Length);
        Assert.Equal(InformationDirection.Outgoing, licence1.LinkedLicences[0].ContainedIn![0].Direction);
        Assert.Equal(InformationDirection.Incoming, licence1.LinkedLicences[0].ContainedIn![1].Direction);
        Assert.Equal("1/01/01/003", licence1.LinkedLicences[1].LicenceNumber);
        Assert.Equal(2, licence1.LinkedLicences[1].ContainedIn!.Length);
        Assert.Equal(InformationDirection.Outgoing, licence1.LinkedLicences[1].ContainedIn![0].Direction);
        Assert.Equal(InformationDirection.Incoming, licence1.LinkedLicences[1].ContainedIn![1].Direction);
        
        Assert.NotNull(licence1.AbstractionLimits.Aggregates);
        Assert.Single(licence1.AbstractionLimits.Aggregates);
        Assert.NotNull(licence1.AbstractionLimits.Aggregates[0]);
        Assert.Equal("10101003-LV20260301-LL-10101001-10101002-C60", licence1.AbstractionLimits.Aggregates[0].Id);
        Assert.NotNull(licence1.AbstractionLimits.Aggregates[0].Discrepancies);
        Assert.True(licence1.AbstractionLimits.Aggregates[0].Discrepancies!.HasDiscrepancies);
        Assert.Equal(3, licence1.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons.Length);
        Assert.Equal(AggregateDifferenceName.LimitHasDifferentValue,
            licence1.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Name);
        Assert.Equal(2, licence1.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Detail.Length);
        Assert.Equal("The limit for PerDay (cubic meters) is 60 in the aggregate but 30 in view 10101001-LV20260201-LL-10101002-10101003-C30",
            licence1.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Detail[0]);
        Assert.Equal("The limit for PerDay (cubic meters) is 60 in the aggregate but 30 in view 10101002-LV20260101-LL-10101001-10101003-C30",
            licence1.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Detail[1]);
        Assert.Equal(AggregateDifferenceName.CombinedTotalDifferent,
            licence1.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[1].Name);
        Assert.Equal(2, licence1.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[1].Detail.Length);
        Assert.Equal("The combined total for the aggregate is 60, where as the combined total for view 10101001-LV20260201-LL-10101002-10101003-C30 is 30",
            licence1.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[1].Detail[0]);
        Assert.Equal("The combined total for the aggregate is 60, where as the combined total for view 10101002-LV20260101-LL-10101001-10101003-C30 is 30",
            licence1.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[1].Detail[1]);   
        Assert.Equal(AggregateDifferenceName.IsNewer,
            licence1.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[2].Name);
        Assert.Equal(2, licence1.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[2].Detail.Length);
        Assert.Equal("The aggregate is newer (01/03/2026) then view 10101001-LV20260201-LL-10101002-10101003-C30 (01/02/2026)",
            licence1.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[2].Detail[0]);
        Assert.Equal("The aggregate is newer (01/03/2026) then view 10101002-LV20260101-LL-10101001-10101003-C30 (01/01/2026)",
            licence1.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[2].Detail[1]);
        Assert.False(licence1.AbstractionLimits.Aggregates[0].IsAsIssued);
        Assert.NotNull(licence1.AbstractionLimits.Aggregates[0].IssuedDocumentView);
        Assert.Equal("10101001-LV20260201-LL-10101002-10101003-C30", licence1.AbstractionLimits.Aggregates[0].IssuedDocumentView!.Id);
        Assert.Equal(AggregateDifferenceName.LimitHasDifferentValue, licence1.AbstractionLimits.Aggregates[0].IssuedDocumentView!.Differences[0].Name);
        Assert.Single(licence1.AbstractionLimits.Aggregates[0].IssuedDocumentView!.Differences[0].Detail);
        Assert.Equal("The limit for PerDay (cubic meters) is 60 in the aggregate but 30 in this view", licence1.AbstractionLimits.Aggregates[0].IssuedDocumentView!.Differences[0].Detail[0]);
        Assert.Equal(90, licence1.AbstractionLimits.Aggregates[0].IssuedDocumentView!.PercentageSimilarity);
        Assert.NotNull(licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews);
        Assert.Single(licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews!);
        Assert.Equal("10101002-LV20260101-LL-10101001-10101003-C30", licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Id);
        Assert.Null(licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].IsAsIssued);
        Assert.Null(licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].IssuedDocumentView);
        Assert.Equal(3, licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences.Length);
        Assert.Equal(AggregateDifferenceName.LimitHasDifferentValue, licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[0].Name);
        Assert.Single(licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[0].Detail);
        Assert.Equal("The limit for PerDay (cubic meters) is 60 in the aggregate but 30 in this view", licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[0].Detail[0]);
        Assert.Equal(AggregateDifferenceName.CombinedTotalDifferent, licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[1].Name);
        Assert.Single(licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[1].Detail);
        Assert.Equal("The combined total for the aggregate is 60, where as the combined total for this view is 30", licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[1].Detail[0]);
        Assert.Equal(AggregateDifferenceName.IsOlder, licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[2].Name);
        Assert.Single(licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[2].Detail);
        Assert.Equal("The view is older (01/01/2026) then the aggregate (01/03/2026)", licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[2].Detail[0]);        
        Assert.Equal(90, licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].PercentageSimilarity);
        Assert.False(licence1.AbstractionLimits.Aggregates[0].ContainsLegalText);
        Assert.NotNull(licence1.AbstractionLimits.Aggregates[0].LinkedLicences);
        Assert.Equal(2, licence1.AbstractionLimits.Aggregates[0].LinkedLicences!.Length);
        Assert.Equal("1/01/01/001", licence1.AbstractionLimits.Aggregates[0].LinkedLicences![0]);
        Assert.Equal("1/01/01/002", licence1.AbstractionLimits.Aggregates[0].LinkedLicences![1]);
        Assert.NotNull(licence1.AbstractionLimits.Aggregates[0].Limits);
        Assert.Single(licence1.AbstractionLimits.Aggregates[0].Limits);
        Assert.Equal("cubic meters", licence1.AbstractionLimits.Aggregates[0].Limits[0].Units);
        Assert.Equal(60, licence1.AbstractionLimits.Aggregates[0].Limits[0].Value);
        Assert.Single(licence1.LicenceSets);
        Assert.Equal(expectedLicenceSetId, licence1.LicenceSets[0].LicenceSetId);
        Assert.Equal(LicenceSetType.LicencesGroupedByAbstractionLimits, licence1.LicenceSets[0].LicenceSetType);
        
        var licence2 = licenceSets[0].Licences[1];
        Assert.Equal("1/01/01/002", licence2.LicenceNumber!.Value);
        
        Assert.Equal(2, licence2.LinkedLicences.Length);
        Assert.Equal("1/01/01/001", licence2.LinkedLicences[0].LicenceNumber);
        Assert.Equal(2, licence2.LinkedLicences[0].ContainedIn!.Length);
        Assert.Equal(InformationDirection.Outgoing, licence2.LinkedLicences[0].ContainedIn![0].Direction);
        Assert.Equal(InformationDirection.Incoming, licence2.LinkedLicences[0].ContainedIn![1].Direction);
        Assert.Equal("1/01/01/003", licence2.LinkedLicences[1].LicenceNumber);
        Assert.Equal(2, licence2.LinkedLicences[1].ContainedIn!.Length);
        Assert.Equal(InformationDirection.Outgoing, licence2.LinkedLicences[1].ContainedIn![0].Direction);
        Assert.Equal(InformationDirection.Incoming, licence2.LinkedLicences[1].ContainedIn![1].Direction);

        Assert.NotNull(licence2.AbstractionLimits.Aggregates);
        Assert.Single(licence2.AbstractionLimits.Aggregates);
        Assert.NotNull(licence2.AbstractionLimits.Aggregates[0]);
        Assert.Equal("10101003-LV20260301-LL-10101001-10101002-C60", licence2.AbstractionLimits.Aggregates[0].Id);
        Assert.False(licence2.AbstractionLimits.Aggregates[0].IsAsIssued);
        Assert.NotNull(licence2.AbstractionLimits.Aggregates[0].IssuedDocumentView);
        Assert.Equal("10101002-LV20260101-LL-10101001-10101003-C30", licence2.AbstractionLimits.Aggregates[0].IssuedDocumentView!.Id);
        Assert.NotNull(licence2.AbstractionLimits.Aggregates[0].LinkedLicences);
        Assert.Equal(2, licence2.AbstractionLimits.Aggregates[0].LinkedLicences!.Length);
        Assert.Equal("1/01/01/001", licence2.AbstractionLimits.Aggregates[0].LinkedLicences![0]);
        Assert.Equal("1/01/01/002", licence2.AbstractionLimits.Aggregates[0].LinkedLicences![1]);
        Assert.NotNull(licence2.AbstractionLimits.Aggregates[0].Limits);
        Assert.Single(licence2.AbstractionLimits.Aggregates[0].Limits);
        Assert.Equal("cubic meters", licence2.AbstractionLimits.Aggregates[0].Limits[0].Units);
        Assert.Equal(60, licence2.AbstractionLimits.Aggregates[0].Limits[0].Value);
        Assert.NotNull(licence2.AbstractionLimits.Aggregates[0].Discrepancies);
        Assert.True(licence2.AbstractionLimits.Aggregates[0].Discrepancies!.HasDiscrepancies);
        Assert.Equal(3, licence1.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons.Length);
        Assert.Equal(AggregateDifferenceName.LimitHasDifferentValue,
            licence1.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Name);
        Assert.Equal(2, licence2.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Detail.Length);
        Assert.Equal("The limit for PerDay (cubic meters) is 60 in the aggregate but 30 in view 10101001-LV20260201-LL-10101002-10101003-C30",
            licence2.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Detail[0]);
        Assert.Equal("The limit for PerDay (cubic meters) is 60 in the aggregate but 30 in view 10101002-LV20260101-LL-10101001-10101003-C30",
            licence2.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Detail[1]);
        Assert.Equal(AggregateDifferenceName.CombinedTotalDifferent,
            licence1.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[1].Name);
        Assert.Equal(2, licence2.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[1].Detail.Length);
        Assert.Equal("The combined total for the aggregate is 60, where as the combined total for view 10101001-LV20260201-LL-10101002-10101003-C30 is 30",
            licence2.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[1].Detail[0]);
        Assert.Equal("The combined total for the aggregate is 60, where as the combined total for view 10101002-LV20260101-LL-10101001-10101003-C30 is 30",
            licence2.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[1].Detail[1]);
        Assert.Equal(AggregateDifferenceName.IsNewer,
            licence1.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[2].Name);
        Assert.Equal(2, licence2.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[2].Detail.Length);
        Assert.Equal("The aggregate is newer (01/03/2026) then view 10101001-LV20260201-LL-10101002-10101003-C30 (01/02/2026)",
            licence2.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[2].Detail[0]);
        Assert.Equal("The aggregate is newer (01/03/2026) then view 10101002-LV20260101-LL-10101001-10101003-C30 (01/01/2026)",
            licence2.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[2].Detail[1]);
        Assert.Single(licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews!);
        Assert.Equal("10101001-LV20260201-LL-10101002-10101003-C30", licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Id);
        Assert.Null(licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].IsAsIssued);
        Assert.Null(licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].IssuedDocumentView);
        Assert.Equal(AggregateDifferenceName.LimitHasDifferentValue, licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[0].Name);
        Assert.Single(licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[0].Detail);
        Assert.Equal("The limit for PerDay (cubic meters) is 60 in the aggregate but 30 in this view", licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[0].Detail[0]);
        Assert.Equal(90, licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].PercentageSimilarity);
        Assert.Single(licence2.LicenceSets);
        Assert.Equal(expectedLicenceSetId, licence2.LicenceSets[0].LicenceSetId);
        Assert.Equal(LicenceSetType.LicencesGroupedByAbstractionLimits, licence2.LicenceSets[0].LicenceSetType);
        
        var licence3 = licenceSets[0].Licences[2];
        Assert.Equal("1/01/01/003", licence3.LicenceNumber!.Value);            
        
        Assert.Equal(2, licence3.LinkedLicences.Length);
        Assert.Equal("1/01/01/001", licence3.LinkedLicences[0].LicenceNumber);
        Assert.Equal(2, licence3.LinkedLicences[0].ContainedIn!.Length);
        Assert.Equal(InformationDirection.Outgoing, licence3.LinkedLicences[0].ContainedIn![0].Direction);
        Assert.Equal(InformationDirection.Incoming, licence3.LinkedLicences[0].ContainedIn![1].Direction);
        Assert.Equal("1/01/01/002", licence3.LinkedLicences[1].LicenceNumber);
        Assert.Equal(2, licence3.LinkedLicences[0].ContainedIn!.Length);
        Assert.Equal(InformationDirection.Outgoing, licence3.LinkedLicences[0].ContainedIn![0].Direction);
        Assert.Equal(InformationDirection.Incoming, licence3.LinkedLicences[0].ContainedIn![1].Direction);

        Assert.NotNull(licence3.AbstractionLimits.Aggregates);
        Assert.Single(licence3.AbstractionLimits.Aggregates);
        Assert.NotNull(licence3.AbstractionLimits.Aggregates[0]);
        Assert.Equal("10101003-LV20260301-LL-10101001-10101002-C60", licence3.AbstractionLimits.Aggregates[0].Id);
        Assert.True(licence3.AbstractionLimits.Aggregates[0].IsAsIssued);
        Assert.Null(licence3.AbstractionLimits.Aggregates[0].IssuedDocumentView);
        Assert.NotNull(licence3.AbstractionLimits.Aggregates[0].LinkedLicences);
        Assert.Equal(2, licence3.AbstractionLimits.Aggregates[0].LinkedLicences!.Length);
        Assert.Equal("1/01/01/001", licence3.AbstractionLimits.Aggregates[0].LinkedLicences![0]);
        Assert.Equal("1/01/01/002", licence3.AbstractionLimits.Aggregates[0].LinkedLicences![1]);
        Assert.NotNull(licence3.AbstractionLimits.Aggregates[0].Limits);
        Assert.Single(licence3.AbstractionLimits.Aggregates[0].Limits);
        Assert.Equal("cubic meters", licence3.AbstractionLimits.Aggregates[0].Limits[0].Units);
        Assert.Equal(60, licence3.AbstractionLimits.Aggregates[0].Limits[0].Value);
        Assert.True(licence3.AbstractionLimits.Aggregates![0].Discrepancies!.HasDiscrepancies);
        Assert.Equal(3, licence3.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons.Length);
        Assert.Equal(AggregateDifferenceName.LimitHasDifferentValue, licence3.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Name);
        Assert.Equal(2, licence3.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Detail.Length);
        Assert.Equal("The limit for PerDay (cubic meters) is 60 in the aggregate but 30 in view 10101001-LV20260201-LL-10101002-10101003-C30", licence3.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Detail[0]);
        Assert.Equal("The limit for PerDay (cubic meters) is 60 in the aggregate but 30 in view 10101002-LV20260101-LL-10101001-10101003-C30", licence3.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Detail[1]);
        Assert.Equal(AggregateDifferenceName.CombinedTotalDifferent, licence3.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[1].Name);
        Assert.Equal(2, licence3.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[1].Detail.Length);
        Assert.Equal("The combined total for the aggregate is 60, where as the combined total for view 10101001-LV20260201-LL-10101002-10101003-C30 is 30", licence3.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[1].Detail[0]);
        Assert.Equal("The combined total for the aggregate is 60, where as the combined total for view 10101002-LV20260101-LL-10101001-10101003-C30 is 30", licence3.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[1].Detail[1]);
        Assert.Equal("10101001-LV20260201-LL-10101002-10101003-C30", licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Id);
        Assert.Null(licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].IsAsIssued);
        Assert.Null(licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].IssuedDocumentView);
        Assert.Equal(3, licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences.Length);
        Assert.Equal(AggregateDifferenceName.LimitHasDifferentValue, licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[0].Name);
        Assert.Single(licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[0].Detail);
        Assert.Equal("The limit for PerDay (cubic meters) is 60 in the aggregate but 30 in this view", licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[0].Detail[0]);
        Assert.Equal(AggregateDifferenceName.CombinedTotalDifferent, licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[1].Name);
        Assert.Single(licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[1].Detail);
        Assert.Equal("The combined total for the aggregate is 60, where as the combined total for this view is 30", licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[1].Detail[0]);
        Assert.Equal(AggregateDifferenceName.IsOlder, licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[2].Name);
        Assert.Single(licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[2].Detail);
        Assert.Equal("The view is older (01/02/2026) then the aggregate (01/03/2026)", licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[2].Detail[0]);
        Assert.Equal(90, licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].PercentageSimilarity);
        Assert.Equal("10101002-LV20260101-LL-10101001-10101003-C30", licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].Id);
        Assert.Null(licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].IsAsIssued);
        Assert.Null(licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].IssuedDocumentView);
        Assert.Equal(3, licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].Differences.Length);
        Assert.Equal(AggregateDifferenceName.LimitHasDifferentValue, licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].Differences[0].Name);
        Assert.Single(licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].Differences[0].Detail);
        Assert.Equal("The limit for PerDay (cubic meters) is 60 in the aggregate but 30 in this view", licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].Differences[0].Detail[0]);
        Assert.Equal(AggregateDifferenceName.CombinedTotalDifferent, licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].Differences[1].Name);
        Assert.Single(licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].Differences[1].Detail);
        Assert.Equal("The combined total for the aggregate is 60, where as the combined total for this view is 30", licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].Differences[1].Detail[0]);
        Assert.Equal(AggregateDifferenceName.IsOlder, licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].Differences[2].Name);
        Assert.Single(licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].Differences[2].Detail);
        Assert.Equal("The view is older (01/01/2026) then the aggregate (01/03/2026)", licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].Differences[2].Detail[0]);        
        Assert.Equal(90, licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].PercentageSimilarity);
        Assert.Single(licence3.LicenceSets);
        Assert.Equal(expectedLicenceSetId, licence3.LicenceSets[0].LicenceSetId);
        Assert.Equal(LicenceSetType.LicencesGroupedByAbstractionLimits, licence3.LicenceSets[0].LicenceSetType);
        
        // Check aggregate sets
        Assert.NotNull(licenceSets[0].AggregateSets!);
        Assert.Single(licenceSets[0].AggregateSets!);
        Assert.Equal("10101003-LV20260301-LL-10101001-10101002-C60", licenceSets[0].AggregateSets![0].Id);
        Assert.Equal("1/01/01/003", licenceSets[0].AggregateSets![0].SourceLicenceNumber);
        Assert.Null(licenceSets[0].AggregateSets![0].IsAsIssued);
        Assert.Null(licenceSets[0].AggregateSets![0].IssuedDocumentView);
        Assert.Equal(2, licenceSets[0].AggregateSets![0].LinkedLicences!.Length);
        Assert.True(licenceSets[0].AggregateSets![0].Discrepancies!.HasDiscrepancies);
        Assert.Equal(3, licenceSets[0].AggregateSets![0].Discrepancies!.Reasons.Length);
        Assert.Equal(AggregateDifferenceName.LimitHasDifferentValue, licenceSets[0].AggregateSets![0].Discrepancies!.Reasons[0].Name);
        Assert.NotNull(licenceSets[0].AggregateSets![0].OtherLicenceViews);
        Assert.Equal(2, licenceSets[0].AggregateSets![0].OtherLicenceViews!.Length);
        Assert.Equal("10101001-LV20260201-LL-10101002-10101003-C30", licenceSets[0].AggregateSets![0].OtherLicenceViews![0].Id);
        Assert.Equal("1/01/01/001", licenceSets[0].AggregateSets![0].OtherLicenceViews![0].SourceLicenceNumber);
        Assert.Equal(2, licenceSets[0].AggregateSets![0].OtherLicenceViews![0].LinkedLicences!.Length);
        Assert.Equal(3, licenceSets[0].AggregateSets![0].OtherLicenceViews![0].Differences.Length);
        Assert.Equal(AggregateDifferenceName.LimitHasDifferentValue, licenceSets[0].AggregateSets![0].OtherLicenceViews![0].Differences[0].Name);
        Assert.Single(licenceSets[0].AggregateSets![0].OtherLicenceViews![0].Differences[0].Detail);
        Assert.Equal("The limit for PerDay (cubic meters) is 60 in the aggregate but 30 in this view", licenceSets[0].AggregateSets![0].OtherLicenceViews![0].Differences[0].Detail[0]);
        Assert.Equal(AggregateDifferenceName.CombinedTotalDifferent, licenceSets[0].AggregateSets![0].OtherLicenceViews![0].Differences[1].Name);
        Assert.Single(licenceSets[0].AggregateSets![0].OtherLicenceViews![0].Differences[1].Detail);
        Assert.Equal("The combined total for the aggregate is 60, where as the combined total for this view is 30", licenceSets[0].AggregateSets![0].OtherLicenceViews![0].Differences[1].Detail[0]);
        Assert.Equal(AggregateDifferenceName.IsOlder, licenceSets[0].AggregateSets![0].OtherLicenceViews![0].Differences[2].Name);
        Assert.Single(licenceSets[0].AggregateSets![0].OtherLicenceViews![0].Differences[2].Detail);
        Assert.Equal("The view is older (01/02/2026) then the aggregate (01/03/2026)", licenceSets[0].AggregateSets![0].OtherLicenceViews![0].Differences[2].Detail[0]);
        
        Assert.Equal(90, licenceSets[0].AggregateSets![0].OtherLicenceViews![0].PercentageSimilarity);
        Assert.Single(licenceSets[0].AggregateSets![0].OtherLicenceViews![0].Limits);
        Assert.Equal(30, licenceSets[0].AggregateSets![0].OtherLicenceViews![0].Limits[0].Value);
        Assert.Equal("10101002-LV20260101-LL-10101001-10101003-C30", licenceSets[0].AggregateSets![0].OtherLicenceViews![1].Id);
        Assert.Equal("1/01/01/002", licenceSets[0].AggregateSets![0].OtherLicenceViews![1].SourceLicenceNumber);
        Assert.Equal(3, licenceSets[0].AggregateSets![0].OtherLicenceViews![1].Differences.Length);
        Assert.Equal(AggregateDifferenceName.LimitHasDifferentValue, licenceSets[0].AggregateSets![0].OtherLicenceViews![1].Differences[0].Name);
        Assert.Single(licenceSets[0].AggregateSets![0].OtherLicenceViews![1].Differences[0].Detail);
        Assert.Equal("The limit for PerDay (cubic meters) is 60 in the aggregate but 30 in this view", licenceSets[0].AggregateSets![0].OtherLicenceViews![1].Differences[0].Detail[0]);
        Assert.Equal(AggregateDifferenceName.CombinedTotalDifferent, licenceSets[0].AggregateSets![0].OtherLicenceViews![1].Differences[1].Name);
        Assert.Single(licenceSets[0].AggregateSets![0].OtherLicenceViews![1].Differences[1].Detail);
        Assert.Equal("The combined total for the aggregate is 60, where as the combined total for this view is 30", licenceSets[0].AggregateSets![0].OtherLicenceViews![1].Differences[1].Detail[0]);
        Assert.Equal(90, licenceSets[0].AggregateSets![0].OtherLicenceViews![1].PercentageSimilarity);
        Assert.Equal(AggregateDifferenceName.IsOlder, licenceSets[0].AggregateSets![0].OtherLicenceViews![1].Differences[2].Name);
        Assert.Single(licenceSets[0].AggregateSets![0].OtherLicenceViews![1].Differences[2].Detail);
        Assert.Equal("The view is older (01/01/2026) then the aggregate (01/03/2026)", licenceSets[0].AggregateSets![0].OtherLicenceViews![1].Differences[2].Detail[0]);
        Assert.Equal(2, licenceSets[0].AggregateSets![0].OtherLicenceViews![1].LinkedLicences!.Length);
        Assert.Single(licenceSets[0].AggregateSets![0].OtherLicenceViews![1].Limits);
        Assert.Equal(30, licenceSets[0].AggregateSets![0].OtherLicenceViews![1].Limits[0].Value);
        Assert.Single(licenceSets[0].AggregateSets![0].Limits);
        Assert.Equal(60, licenceSets[0].AggregateSets![0].Limits[0].Value);
    }
    
    [Fact]
    public async Task When3LicencesEachLinkingToEachOther_1HasAnExtraLicence_ValuesMatch_ThenSupersetGroupIsUsedWithViews()
    {
        var licence1MatchesResult = GetLicenceMatchesResult(
            "1/01/01/001",
            "30 cubic meters per day in aggregate with 1/01/01/002 and 1/01/01/003",
            "30",
            "cubic meters",
            ["1/01/01/002", "1/01/01/003"],
            true);
        
        var licence2MatchesResult = GetLicenceMatchesResult(
            "1/01/01/002",
            "30 cubic meters per day in aggregate with 1/01/01/001 and 1/01/01/003",
            "30",
            "cubic meters",
            ["1/01/01/001", "1/01/01/003"],
            true);
        
        var licence3MatchesResult = GetLicenceMatchesResult(
            "1/01/01/003",
            "30 cubic meters per day in aggregate with 1/01/01/001, 1/01/01/002 and 1/01/01/004",
            "30",
            "cubic meters",
            ["1/01/01/001", "1/01/01/002", "1/01/01/004"],
            true);
        
        var licence4MatchesResult = GetLicenceMatchesResult(
            "1/01/01/004",
            null,
            null,
            null,
            []);

        var data = new Dictionary<string, MatchesResult>
        {
            { "1/01/01/002", licence2MatchesResult },
            { "1/01/01/003", licence3MatchesResult },
            { "1/01/01/004", licence4MatchesResult }
        };
        
        var lookupConfig = new LookupConfiguration(
            AbstractionLicenceLabelConfiguration.GetLabels(),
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

        var licenceSets = await AbstractionLicenceSchemaConverter.ToLicenceSetsAsync(
            licence1MatchesResult,
            new TestPdfDataExtractorService(data),
            -1,
            lookupConfig,
            null,
            new TestNaldDataLookupService(),
            dmsDataForFile: new DmsFileData());
        
        const string expectedLicenceSetId = "LIM10101001-10101002-10101003-10101004";
        
        Assert.NotNull(licenceSets);
        Assert.Single(licenceSets);
        Assert.Equal(expectedLicenceSetId, licenceSets[0].LicenceSetId);
        
        Assert.Equal(LicenceSetType.LicencesGroupedByAbstractionLimits, licenceSets[0].LicenceSetType);
        Assert.Equal(4, licenceSets[0].Licences.Length);
        
        var licence1 = licenceSets[0].Licences[1];
        Assert.Equal("1/01/01/001", licence1.LicenceNumber!.Value);            
        
        Assert.Equal(3, licence1.LinkedLicences.Length);
        Assert.Equal("1/01/01/002", licence1.LinkedLicences[0].LicenceNumber);
        Assert.Equal(2, licence1.LinkedLicences[0].ContainedIn!.Length);
        Assert.Equal(InformationDirection.Outgoing, licence1.LinkedLicences[0].ContainedIn![0].Direction);
        Assert.Equal(InformationDirection.Incoming, licence1.LinkedLicences[0].ContainedIn![1].Direction);
        Assert.Equal("1/01/01/003", licence1.LinkedLicences[1].LicenceNumber);
        Assert.Equal(2, licence1.LinkedLicences[1].ContainedIn!.Length);
        Assert.Equal(InformationDirection.Outgoing, licence1.LinkedLicences[1].ContainedIn![0].Direction);
        Assert.Equal(InformationDirection.Incoming, licence1.LinkedLicences[1].ContainedIn![1].Direction);
        Assert.Equal("1/01/01/004", licence1.LinkedLicences[2].LicenceNumber);
        Assert.Single(licence1.LinkedLicences[2].ContainedIn!);
        Assert.Equal(InformationDirection.ReferencedAlongside, licence1.LinkedLicences[2].ContainedIn![0].Direction);

        Assert.NotNull(licence1.AbstractionLimits.Aggregates);
        Assert.Single(licence1.AbstractionLimits.Aggregates);
        Assert.NotNull(licence1.AbstractionLimits.Aggregates[0]);
        Assert.Equal("10101003-LVUNKNOWN-LL-10101001-10101002-10101004-C30", licence1.AbstractionLimits.Aggregates[0].Id);
        Assert.True(licence1.AbstractionLimits.Aggregates![0].Discrepancies!.HasDiscrepancies);
        Assert.Equal(2, licence1.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons.Length);
        Assert.Equal(AggregateDifferenceName.IsSuperset, licence1.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Name);
        Assert.Single(licence1.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Detail);
        Assert.Equal("10101003-LVUNKNOWN-LL-10101001-10101002-10101004-C30 is a superset of its views", licence1.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Detail[0]);
        Assert.Equal(AggregateDifferenceName.AdditionalLinkedLicences, licence1.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[1].Name);
        Assert.Equal(2, licence1.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[1].Detail.Length);
        Assert.Equal("There is 1 more licence (1/01/01/004) in the aggregate than in view 10101001-LVUNKNOWN-LL-10101002-10101003-C30", licence1.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[1].Detail[0]);
        Assert.Equal("There is 1 more licence (1/01/01/004) in the aggregate than in view 10101002-LVUNKNOWN-LL-10101001-10101003-C30", licence1.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[1].Detail[1]);

        Assert.False(licence1.AbstractionLimits.Aggregates[0].IsAsIssued);
        Assert.NotNull(licence1.AbstractionLimits.Aggregates[0].IssuedDocumentView);
        Assert.Equal("10101001-LVUNKNOWN-LL-10101002-10101003-C30", licence1.AbstractionLimits.Aggregates[0].IssuedDocumentView!.Id);
        Assert.Single(licence1.AbstractionLimits.Aggregates[0].IssuedDocumentView!.Differences);
        Assert.Equal(AggregateDifferenceName.MissingLinkedLicences, licence1.AbstractionLimits.Aggregates[0].IssuedDocumentView!.Differences[0].Name); 
        Assert.Single(licence1.AbstractionLimits.Aggregates[0].IssuedDocumentView!.Differences[0].Detail);
        Assert.Equal("There is 1 more licence (1/01/01/004) in the aggregate than in this view", licence1.AbstractionLimits.Aggregates[0].IssuedDocumentView!.Differences[0].Detail[0]);
        Assert.Equal(95, licence1.AbstractionLimits.Aggregates[0].IssuedDocumentView!.PercentageSimilarity);
        Assert.NotNull(licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews);
        Assert.Single(licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews!);
        Assert.Equal("10101002-LVUNKNOWN-LL-10101001-10101003-C30", licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Id);
        Assert.Null(licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].IsAsIssued);
        Assert.Null(licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].IssuedDocumentView);
        Assert.Single(licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences);
        Assert.Equal(AggregateDifferenceName.MissingLinkedLicences, licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[0].Name); 
        Assert.Single(licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[0].Detail);
        Assert.Equal("There is 1 more licence (1/01/01/004) in the aggregate than in this view", licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[0].Detail[0]);
        Assert.Equal(95, licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].PercentageSimilarity);        
        Assert.True(licence1.AbstractionLimits.Aggregates[0].ContainsLegalText);
        Assert.NotNull(licence1.AbstractionLimits.Aggregates[0].LinkedLicences);
        Assert.Equal(3, licence1.AbstractionLimits.Aggregates[0].LinkedLicences!.Length);
        Assert.Equal("1/01/01/001", licence1.AbstractionLimits.Aggregates[0].LinkedLicences![0]);
        Assert.Equal("1/01/01/002", licence1.AbstractionLimits.Aggregates[0].LinkedLicences![1]);
        Assert.Equal("1/01/01/004", licence1.AbstractionLimits.Aggregates[0].LinkedLicences![2]);
        Assert.NotNull(licence1.AbstractionLimits.Aggregates[0].Limits);
        Assert.Single(licence1.AbstractionLimits.Aggregates[0].Limits);
        Assert.Equal("cubic meters", licence1.AbstractionLimits.Aggregates[0].Limits[0].Units);
        Assert.Equal(30, licence1.AbstractionLimits.Aggregates[0].Limits[0].Value);
        Assert.Single(licence1.LicenceSets);
        Assert.Equal(expectedLicenceSetId, licence1.LicenceSets[0].LicenceSetId);
        Assert.Equal(LicenceSetType.LicencesGroupedByAbstractionLimits, licence1.LicenceSets[0].LicenceSetType);
        
        var licence2 = licenceSets[0].Licences[2];
        Assert.Equal("1/01/01/002", licence2.LicenceNumber!.Value);            
        
        Assert.Equal(3, licence2.LinkedLicences.Length);
        Assert.Equal("1/01/01/001", licence2.LinkedLicences[0].LicenceNumber);
        Assert.Equal(2, licence2.LinkedLicences[0].ContainedIn!.Length);
        Assert.Equal(InformationDirection.Outgoing, licence2.LinkedLicences[0].ContainedIn![0].Direction);
        Assert.Equal(InformationDirection.Incoming, licence2.LinkedLicences[0].ContainedIn![1].Direction);
        Assert.Equal("1/01/01/003", licence2.LinkedLicences[1].LicenceNumber);
        Assert.Equal(2, licence2.LinkedLicences[1].ContainedIn!.Length);
        Assert.Equal(InformationDirection.Outgoing, licence2.LinkedLicences[1].ContainedIn![0].Direction);
        Assert.Equal(InformationDirection.Incoming, licence2.LinkedLicences[1].ContainedIn![1].Direction);
        Assert.Equal("1/01/01/004", licence2.LinkedLicences[2].LicenceNumber);
        Assert.Single(licence2.LinkedLicences[2].ContainedIn!);
        Assert.Equal(InformationDirection.ReferencedAlongside, licence2.LinkedLicences[2].ContainedIn![0].Direction);

        Assert.NotNull(licence2.AbstractionLimits.Aggregates);
        Assert.Single(licence2.AbstractionLimits.Aggregates);
        Assert.NotNull(licence2.AbstractionLimits.Aggregates[0]);
        Assert.Equal("10101003-LVUNKNOWN-LL-10101001-10101002-10101004-C30", licence2.AbstractionLimits.Aggregates[0].Id);
        Assert.True(licence2.AbstractionLimits.Aggregates[0].Discrepancies!.HasDiscrepancies);
        Assert.Equal(AggregateDifferenceName.IsSuperset, licence2.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Name);
        Assert.Single(licence2.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Detail);
        Assert.Equal("10101003-LVUNKNOWN-LL-10101001-10101002-10101004-C30 is a superset of its views", licence2.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Detail[0]);
        Assert.False(licence2.AbstractionLimits.Aggregates[0].IsAsIssued);
        Assert.NotNull(licence2.AbstractionLimits.Aggregates[0].IssuedDocumentView);
        Assert.Equal("10101002-LVUNKNOWN-LL-10101001-10101003-C30", licence2.AbstractionLimits.Aggregates[0].IssuedDocumentView!.Id);
        Assert.Equal(AggregateDifferenceName.MissingLinkedLicences, licence2.AbstractionLimits.Aggregates[0].IssuedDocumentView!.Differences[0].Name);
        Assert.Single(licence2.AbstractionLimits.Aggregates[0].IssuedDocumentView!.Differences[0].Detail);
        Assert.Equal("There is 1 more licence (1/01/01/004) in the aggregate than in this view", licence2.AbstractionLimits.Aggregates[0].IssuedDocumentView!.Differences[0].Detail[0]);
        Assert.NotNull(licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews);
        Assert.Single(licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews!);
        Assert.Equal("10101001-LVUNKNOWN-LL-10101002-10101003-C30", licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Id);
        Assert.Single(licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences);
        Assert.Equal(AggregateDifferenceName.MissingLinkedLicences, licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[0].Name);
        Assert.Single(licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[0].Detail);
        Assert.Equal("There is 1 more licence (1/01/01/004) in the aggregate than in this view", licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[0].Detail[0]);
        Assert.Equal(95, licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].PercentageSimilarity);
        Assert.Equal("1/01/01/003", licence2.AbstractionLimits.Aggregates[0].SourceLicenceNumber);
        Assert.NotNull(licence2.AbstractionLimits.Aggregates[0].LinkedLicences);
        Assert.Equal(3, licence2.AbstractionLimits.Aggregates[0].LinkedLicences!.Length);
        Assert.Equal("1/01/01/001", licence2.AbstractionLimits.Aggregates[0].LinkedLicences![0]);
        Assert.Equal("1/01/01/002", licence2.AbstractionLimits.Aggregates[0].LinkedLicences![1]);
        Assert.Equal("1/01/01/004", licence2.AbstractionLimits.Aggregates[0].LinkedLicences![2]);
        Assert.NotNull(licence2.AbstractionLimits.Aggregates[0].Limits);
        Assert.Single(licence2.AbstractionLimits.Aggregates[0].Limits);
        Assert.Equal("cubic meters", licence2.AbstractionLimits.Aggregates[0].Limits[0].Units);
        Assert.Equal(30, licence2.AbstractionLimits.Aggregates[0].Limits[0].Value);
        Assert.Single(licence2.LicenceSets);
        Assert.Equal(expectedLicenceSetId, licence2.LicenceSets[0].LicenceSetId);
        Assert.Equal(LicenceSetType.LicencesGroupedByAbstractionLimits, licence2.LicenceSets[0].LicenceSetType);
        
        var licence3 = licenceSets[0].Licences[0];
        Assert.Equal("1/01/01/003", licence3.LicenceNumber!.Value);            
        
        Assert.Equal(3, licence3.LinkedLicences.Length);
        Assert.Equal("1/01/01/001", licence3.LinkedLicences[0].LicenceNumber);
        Assert.Equal(2, licence3.LinkedLicences[0].ContainedIn!.Length);
        Assert.Equal(InformationDirection.Outgoing, licence3.LinkedLicences[0].ContainedIn![0].Direction);
        Assert.Equal(InformationDirection.Incoming, licence3.LinkedLicences[0].ContainedIn![1].Direction);
        Assert.Equal("1/01/01/002", licence3.LinkedLicences[1].LicenceNumber);
        Assert.Equal(2, licence3.LinkedLicences[1].ContainedIn!.Length);
        Assert.Equal(InformationDirection.Outgoing, licence3.LinkedLicences[1].ContainedIn![0].Direction);
        Assert.Equal(InformationDirection.Incoming, licence3.LinkedLicences[1].ContainedIn![1].Direction);
        Assert.Equal("1/01/01/004", licence3.LinkedLicences[2].LicenceNumber);
        Assert.Single(licence3.LinkedLicences[2].ContainedIn!);
        Assert.Equal(InformationDirection.Outgoing, licence3.LinkedLicences[2].ContainedIn![0].Direction);

        Assert.NotNull(licence3.AbstractionLimits.Aggregates);
        Assert.Single(licence3.AbstractionLimits.Aggregates);
        Assert.NotNull(licence3.AbstractionLimits.Aggregates[0]);
        Assert.Equal("10101003-LVUNKNOWN-LL-10101001-10101002-10101004-C30", licence3.AbstractionLimits.Aggregates[0].Id);
        Assert.True(licence3.AbstractionLimits.Aggregates[0].IsAsIssued);
        Assert.Null(licence3.AbstractionLimits.Aggregates[0].IssuedDocumentView);
        Assert.True(licence3.AbstractionLimits.Aggregates[0].Discrepancies!.HasDiscrepancies);
        Assert.Equal(2, licence3.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons.Length);
        Assert.Equal(AggregateDifferenceName.IsSuperset, licence3.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Name);
        Assert.Single(licence3.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Detail);
        Assert.Equal("10101003-LVUNKNOWN-LL-10101001-10101002-10101004-C30 is a superset of its views", licence3.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Detail[0]);
        Assert.Equal(AggregateDifferenceName.AdditionalLinkedLicences, licence3.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[1].Name);
        Assert.Equal(2, licence3.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[1].Detail.Length);
        Assert.Equal("There is 1 more licence (1/01/01/004) in the aggregate than in view 10101001-LVUNKNOWN-LL-10101002-10101003-C30", licence3.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[1].Detail[0]);
        Assert.Equal("There is 1 more licence (1/01/01/004) in the aggregate than in view 10101002-LVUNKNOWN-LL-10101001-10101003-C30", licence3.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[1].Detail[1]);        
        Assert.NotNull(licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews);
        Assert.Equal(2, licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews!.Length);
        Assert.Equal("10101001-LVUNKNOWN-LL-10101002-10101003-C30", licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Id);
        Assert.Single(licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences);
        Assert.Equal(AggregateDifferenceName.MissingLinkedLicences, licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[0].Name);
        Assert.Single(licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[0].Detail);
        Assert.Equal("There is 1 more licence (1/01/01/004) in the aggregate than in this view", licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[0].Detail[0]);
        Assert.Equal(95, licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].PercentageSimilarity);
        Assert.Equal("10101002-LVUNKNOWN-LL-10101001-10101003-C30", licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].Id);
        Assert.Single(licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].Differences);
        Assert.Equal(AggregateDifferenceName.MissingLinkedLicences, licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].Differences[0].Name);
        Assert.Single(licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].Differences[0].Detail);
        Assert.Equal("There is 1 more licence (1/01/01/004) in the aggregate than in this view", licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].Differences[0].Detail[0]);
        Assert.Equal(95, licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].PercentageSimilarity);
        
        Assert.NotNull(licence3.AbstractionLimits.Aggregates[0].LinkedLicences);
        Assert.Equal(3, licence3.AbstractionLimits.Aggregates[0].LinkedLicences!.Length);
        Assert.Equal("1/01/01/001", licence3.AbstractionLimits.Aggregates[0].LinkedLicences![0]);
        Assert.Equal("1/01/01/002", licence3.AbstractionLimits.Aggregates[0].LinkedLicences![1]);
        Assert.Equal("1/01/01/004", licence3.AbstractionLimits.Aggregates[0].LinkedLicences![2]);
        Assert.NotNull(licence3.AbstractionLimits.Aggregates[0].Limits);
        Assert.Single(licence3.AbstractionLimits.Aggregates[0].Limits);
        Assert.Equal("cubic meters", licence3.AbstractionLimits.Aggregates[0].Limits[0].Units);
        Assert.Equal(30, licence3.AbstractionLimits.Aggregates[0].Limits[0].Value);
        Assert.Single(licence3.LicenceSets);
        Assert.Equal(expectedLicenceSetId, licence3.LicenceSets[0].LicenceSetId);
        Assert.Equal(LicenceSetType.LicencesGroupedByAbstractionLimits, licence3.LicenceSets[0].LicenceSetType);
        
        // Check aggregate sets
        Assert.NotNull(licenceSets[0].AggregateSets!);
        Assert.Single(licenceSets[0].AggregateSets!);
        Assert.Equal("10101003-LVUNKNOWN-LL-10101001-10101002-10101004-C30", licenceSets[0].AggregateSets![0].Id);
        Assert.Null(licenceSets[0].AggregateSets![0].IsAsIssued);
        Assert.Null(licenceSets[0].AggregateSets![0].IssuedDocumentView);
        Assert.True(licenceSets[0].AggregateSets![0].Discrepancies!.HasDiscrepancies);
        Assert.Equal(2, licenceSets[0].AggregateSets![0].Discrepancies!.Reasons.Length);
        Assert.Equal(AggregateDifferenceName.IsSuperset, licenceSets[0].AggregateSets![0].Discrepancies!.Reasons[0].Name);
        Assert.Single(licenceSets[0].AggregateSets![0].Discrepancies!.Reasons[0].Detail);
        Assert.Equal("10101003-LVUNKNOWN-LL-10101001-10101002-10101004-C30 is a superset of its views", licenceSets[0].AggregateSets![0].Discrepancies!.Reasons[0].Detail[0]);
        Assert.True(licenceSets[0].AggregateSets![0].ContainsLegalText);
        Assert.Equal("1/01/01/003", licenceSets[0].AggregateSets![0].SourceLicenceNumber);
        Assert.Equal(3, licenceSets[0].AggregateSets![0].LinkedLicences!.Length);
        Assert.Single(licenceSets[0].AggregateSets![0].Limits);
        Assert.Equal(30, licenceSets[0].AggregateSets![0].Limits[0].Value);
        Assert.NotNull(licenceSets[0].AggregateSets![0].OtherLicenceViews);
        Assert.Equal(2, licenceSets[0].AggregateSets![0].OtherLicenceViews!.Length);
        Assert.Equal("10101001-LVUNKNOWN-LL-10101002-10101003-C30", licenceSets[0].AggregateSets![0].OtherLicenceViews![0].Id);
        Assert.Equal("1/01/01/001", licenceSets[0].AggregateSets![0].OtherLicenceViews![0].SourceLicenceNumber);
        Assert.Null(licenceSets[0].AggregateSets![0].OtherLicenceViews![0].IssuedDocumentView);
        Assert.Null(licenceSets[0].AggregateSets![0].OtherLicenceViews![0].IsAsIssued);
        Assert.True(licenceSets[0].AggregateSets![0].OtherLicenceViews![0].ContainsLegalText);
        Assert.Equal(2, licenceSets[0].AggregateSets![0].OtherLicenceViews![0].LinkedLicences!.Length);
        Assert.Single(licenceSets[0].AggregateSets![0].OtherLicenceViews![0].Limits);
        Assert.Equal(30, licenceSets[0].AggregateSets![0].OtherLicenceViews![0].Limits[0].Value);
        Assert.NotNull(licenceSets[0].AggregateSets![0].OtherLicenceViews);
        Assert.Equal(2, licenceSets[0].AggregateSets![0].OtherLicenceViews!.Length);
        Assert.Single(licenceSets[0].AggregateSets![0].OtherLicenceViews![0].Differences);
        Assert.Equal(AggregateDifferenceName.MissingLinkedLicences, licenceSets[0].AggregateSets![0].OtherLicenceViews![0].Differences[0].Name);
        Assert.Single(licenceSets[0].AggregateSets![0].OtherLicenceViews![0].Differences[0].Detail);
        Assert.Equal("There is 1 more licence (1/01/01/004) in the aggregate than in this view", licenceSets[0].AggregateSets![0].OtherLicenceViews![0].Differences[0].Detail[0]);
        Assert.Equal(95, licenceSets[0].AggregateSets![0].OtherLicenceViews![0].PercentageSimilarity);
        
        Assert.Equal("10101002-LVUNKNOWN-LL-10101001-10101003-C30", licenceSets[0].AggregateSets![0].OtherLicenceViews![1].Id);
        Assert.Equal("1/01/01/002", licenceSets[0].AggregateSets![0].OtherLicenceViews![1].SourceLicenceNumber);
        Assert.Null(licenceSets[0].AggregateSets![0].OtherLicenceViews![1].IssuedDocumentView);
        Assert.Null(licenceSets[0].AggregateSets![0].OtherLicenceViews![1].IsAsIssued);
        Assert.True(licenceSets[0].AggregateSets![0].OtherLicenceViews![1].ContainsLegalText);
        Assert.Equal(2, licenceSets[0].AggregateSets![0].OtherLicenceViews![1].LinkedLicences!.Length);
        Assert.Single(licenceSets[0].AggregateSets![0].OtherLicenceViews![1].Limits);
        Assert.Equal(30, licenceSets[0].AggregateSets![0].OtherLicenceViews![1].Limits[0].Value);
    }
    
    [Fact]
    public async Task When3LicencesEachLinkingToEachOther_1HasAnExtraLicenceThatThenAlsoHasAnExtraLicence_ValuesMatch_ThenSupersetGroupIsUsedWithViews()
    {
        var licence1MatchesResult = GetLicenceMatchesResult(
            "1/01/01/001",
            "30 cubic meters per day in aggregate with 1/01/01/002 and 1/01/01/003",
            "30",
            "cubic meters",
            ["1/01/01/002", "1/01/01/003"],
            true);
        
        var licence2MatchesResult = GetLicenceMatchesResult(
            "1/01/01/002",
            "30 cubic meters per day in aggregate with 1/01/01/001 and 1/01/01/003",
            "30",
            "cubic meters",
            ["1/01/01/001", "1/01/01/003"],
            true);
        
        var licence3MatchesResult = GetLicenceMatchesResult(
            "1/01/01/003",
            "30 cubic meters per day in aggregate with 1/01/01/001, 1/01/01/002 and 1/01/01/004",
            "30",
            "cubic meters",
            ["1/01/01/001", "1/01/01/002", "1/01/01/004"],
            true);
        
        var licence4MatchesResult = GetLicenceMatchesResult(
            "1/01/01/004",
            "30 cubic meters per day in aggregate with 1/01/01/001, 1/01/01/002, 1/01/01/003 and 1/01/01/005",
            "30",
            "cubic meters",
            ["1/01/01/001", "1/01/01/002", "1/01/01/003", "1/01/01/005"],
            true);

        /*var licence5MatchesResult = GetLicenceMatchesResult(
            "1/01/01/005",
            null,
            null,
            null,
            []);*/
        
        var data = new Dictionary<string, MatchesResult>
        {
            { "1/01/01/002", licence2MatchesResult },
            { "1/01/01/003", licence3MatchesResult },
            { "1/01/01/004", licence4MatchesResult },
            //{ "1/01/01/005", licence5MatchesResult }
        };
        
        var lookupConfig = new LookupConfiguration(
            AbstractionLicenceLabelConfiguration.GetLabels(),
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

        var licenceSets = await AbstractionLicenceSchemaConverter.ToLicenceSetsAsync(
            licence1MatchesResult,
            new TestPdfDataExtractorService(data),
            -1,
            lookupConfig,
            null,
            new TestNaldDataLookupService(),
            dmsDataForFile: new DmsFileData());
        
        const string expectedLicenceSetId = "LIM10101001-10101002-10101003-10101004-10101005";
        
        Assert.NotNull(licenceSets);
        Assert.Single(licenceSets);
        Assert.Equal(expectedLicenceSetId, licenceSets[0].LicenceSetId);
        
        Assert.Equal(LicenceSetType.LicencesGroupedByAbstractionLimits, licenceSets[0].LicenceSetType);
        Assert.Equal(5, licenceSets[0].Licences.Length);
        
        var licence1 = licenceSets[0].Licences[1];
        Assert.Equal("1/01/01/001", licence1.LicenceNumber!.Value);            
        
        Assert.Equal(4, licence1.LinkedLicences.Length);
        Assert.Equal("1/01/01/002", licence1.LinkedLicences[0].LicenceNumber);
        Assert.Equal(2, licence1.LinkedLicences[0].ContainedIn!.Length);
        Assert.Equal(InformationDirection.Outgoing, licence1.LinkedLicences[0].ContainedIn![0].Direction);
        Assert.Equal(InformationDirection.Incoming, licence1.LinkedLicences[0].ContainedIn![1].Direction);
        Assert.Equal("1/01/01/003", licence1.LinkedLicences[1].LicenceNumber);
        Assert.Equal(2, licence1.LinkedLicences[1].ContainedIn!.Length);
        Assert.Equal(InformationDirection.Outgoing, licence1.LinkedLicences[1].ContainedIn![0].Direction);
        Assert.Equal(InformationDirection.Incoming, licence1.LinkedLicences[1].ContainedIn![1].Direction);
        Assert.Equal("1/01/01/004", licence1.LinkedLicences[2].LicenceNumber);
        Assert.Single(licence1.LinkedLicences[2].ContainedIn!);
        Assert.Equal(InformationDirection.Incoming, licence1.LinkedLicences[2].ContainedIn![0].Direction);
        Assert.Equal("1/01/01/005", licence1.LinkedLicences[3].LicenceNumber);
        Assert.Single(licence1.LinkedLicences[3].ContainedIn!);
        Assert.Equal(InformationDirection.ReferencedAlongside, licence1.LinkedLicences[3].ContainedIn![0].Direction);        

        Assert.NotNull(licence1.AbstractionLimits.Aggregates);
        Assert.Single(licence1.AbstractionLimits.Aggregates);
        Assert.NotNull(licence1.AbstractionLimits.Aggregates[0]);
        Assert.Equal("10101004-LVUNKNOWN-LL-10101001-10101002-10101003-10101005-C30", licence1.AbstractionLimits.Aggregates[0].Id);
        Assert.False(licence1.AbstractionLimits.Aggregates[0].IsAsIssued);
        Assert.NotNull(licence1.AbstractionLimits.Aggregates[0].IssuedDocumentView);
        Assert.Equal("10101001-LVUNKNOWN-LL-10101002-10101003-C30", licence1.AbstractionLimits.Aggregates[0].IssuedDocumentView!.Id);
        Assert.True(licence1.AbstractionLimits.Aggregates[0].Discrepancies!.HasDiscrepancies);
        Assert.Equal(2, licence1.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons.Length);
        Assert.Equal(AggregateDifferenceName.IsSuperset, licence1.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Name);
        Assert.Single(licence1.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Detail);
        Assert.Equal("10101004-LVUNKNOWN-LL-10101001-10101002-10101003-10101005-C30 is a superset of its views", licence1.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Detail[0]);
        Assert.Equal(AggregateDifferenceName.AdditionalLinkedLicences, licence1.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[1].Name);
        Assert.Equal(3, licence1.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[1].Detail.Length);
        Assert.Equal("There are 2 more licences (1/01/01/005, 1/01/01/004) in the aggregate than in view 10101001-LVUNKNOWN-LL-10101002-10101003-C30", licence1.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[1].Detail[0]);
        Assert.Equal("There are 2 more licences (1/01/01/005, 1/01/01/004) in the aggregate than in view 10101002-LVUNKNOWN-LL-10101001-10101003-C30", licence1.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[1].Detail[1]);
        Assert.Equal("There is 1 more licence (1/01/01/005) in the aggregate than in view 10101003-LVUNKNOWN-LL-10101001-10101002-10101004-C30", licence1.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[1].Detail[2]);
        Assert.Equal("1/01/01/004", licence1.AbstractionLimits.Aggregates[0].SourceLicenceNumber);
        Assert.True(licence1.AbstractionLimits.Aggregates[0].ContainsLegalText);
        Assert.NotNull(licence1.AbstractionLimits.Aggregates[0].LinkedLicences);
        Assert.Equal(4, licence1.AbstractionLimits.Aggregates[0].LinkedLicences!.Length);
        Assert.Equal("1/01/01/001", licence1.AbstractionLimits.Aggregates[0].LinkedLicences![0]);
        Assert.Equal("1/01/01/002", licence1.AbstractionLimits.Aggregates[0].LinkedLicences![1]);
        Assert.Equal("1/01/01/003", licence1.AbstractionLimits.Aggregates[0].LinkedLicences![2]);
        Assert.Equal("1/01/01/005", licence1.AbstractionLimits.Aggregates[0].LinkedLicences![3]);
        Assert.NotNull(licence1.AbstractionLimits.Aggregates[0].Limits);
        Assert.Single(licence1.AbstractionLimits.Aggregates[0].Limits);
        Assert.Equal("cubic meters", licence1.AbstractionLimits.Aggregates[0].Limits[0].Units);
        Assert.Equal(30, licence1.AbstractionLimits.Aggregates[0].Limits[0].Value);

        Assert.NotNull(licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews);
        Assert.Equal(2, licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews!.Length);
        Assert.Equal("10101002-LVUNKNOWN-LL-10101001-10101003-C30", licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Id);
        Assert.Equal("10101003-LVUNKNOWN-LL-10101001-10101002-10101004-C30", licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].Id);
        Assert.Single(licence1.LicenceSets);
        Assert.Equal(expectedLicenceSetId, licence1.LicenceSets[0].LicenceSetId);
        Assert.Equal(LicenceSetType.LicencesGroupedByAbstractionLimits, licence1.LicenceSets[0].LicenceSetType);
        
        var licence2 = licenceSets[0].Licences[2];
        Assert.Equal("1/01/01/002", licence2.LicenceNumber!.Value);            
        
        Assert.Equal(4, licence2.LinkedLicences.Length);
        Assert.Equal("1/01/01/001", licence2.LinkedLicences[0].LicenceNumber);
        Assert.Equal(2, licence2.LinkedLicences[0].ContainedIn!.Length);
        Assert.Equal(InformationDirection.Outgoing, licence2.LinkedLicences[0].ContainedIn![0].Direction);
        Assert.Equal(InformationDirection.Incoming, licence2.LinkedLicences[0].ContainedIn![1].Direction);
        Assert.Equal("1/01/01/003", licence2.LinkedLicences[1].LicenceNumber);
        Assert.Equal(2, licence2.LinkedLicences[1].ContainedIn!.Length);
        Assert.Equal(InformationDirection.Outgoing, licence2.LinkedLicences[1].ContainedIn![0].Direction);
        Assert.Equal(InformationDirection.Incoming, licence2.LinkedLicences[1].ContainedIn![1].Direction);
        Assert.Equal("1/01/01/004", licence2.LinkedLicences[2].LicenceNumber);
        Assert.Single(licence2.LinkedLicences[2].ContainedIn!);
        Assert.Equal(InformationDirection.Incoming, licence2.LinkedLicences[2].ContainedIn![0].Direction);
        Assert.Equal("1/01/01/005", licence2.LinkedLicences[3].LicenceNumber);
        Assert.Single(licence2.LinkedLicences[3].ContainedIn!);
        Assert.Equal(InformationDirection.ReferencedAlongside, licence2.LinkedLicences[3].ContainedIn![0].Direction);

        Assert.NotNull(licence2.AbstractionLimits.Aggregates);
        Assert.Single(licence2.AbstractionLimits.Aggregates);
        Assert.NotNull(licence2.AbstractionLimits.Aggregates[0]);
        Assert.Equal("10101004-LVUNKNOWN-LL-10101001-10101002-10101003-10101005-C30", licence2.AbstractionLimits.Aggregates[0].Id);
        Assert.False(licence2.AbstractionLimits.Aggregates[0].IsAsIssued);
        Assert.NotNull(licence2.AbstractionLimits.Aggregates[0].IssuedDocumentView);
        Assert.Equal("10101002-LVUNKNOWN-LL-10101001-10101003-C30", licence2.AbstractionLimits.Aggregates[0].IssuedDocumentView!.Id);
        Assert.True(licence2.AbstractionLimits.Aggregates[0].Discrepancies!.HasDiscrepancies);
        Assert.Equal(2, licence2.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons.Length);
        Assert.Equal(AggregateDifferenceName.IsSuperset, licence2.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Name);
        Assert.Single(licence2.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Detail);
        Assert.Equal("10101004-LVUNKNOWN-LL-10101001-10101002-10101003-10101005-C30 is a superset of its views", licence2.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Detail[0]);
        Assert.Equal(AggregateDifferenceName.AdditionalLinkedLicences, licence2.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[1].Name);
        Assert.Equal(3, licence2.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[1].Detail.Length);
        Assert.Equal("There are 2 more licences (1/01/01/005, 1/01/01/004) in the aggregate than in view 10101001-LVUNKNOWN-LL-10101002-10101003-C30", licence2.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[1].Detail[0]);
        Assert.Equal("There are 2 more licences (1/01/01/005, 1/01/01/004) in the aggregate than in view 10101002-LVUNKNOWN-LL-10101001-10101003-C30", licence2.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[1].Detail[1]);
        Assert.Equal("There is 1 more licence (1/01/01/005) in the aggregate than in view 10101003-LVUNKNOWN-LL-10101001-10101002-10101004-C30", licence2.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[1].Detail[2]);
        Assert.NotNull(licence2.AbstractionLimits.Aggregates[0].LinkedLicences);
        Assert.Equal(4, licence2.AbstractionLimits.Aggregates[0].LinkedLicences!.Length);
        Assert.Equal("1/01/01/001", licence2.AbstractionLimits.Aggregates[0].LinkedLicences![0]);
        Assert.Equal("1/01/01/002", licence2.AbstractionLimits.Aggregates[0].LinkedLicences![1]);
        Assert.Equal("1/01/01/003", licence2.AbstractionLimits.Aggregates[0].LinkedLicences![2]);
        Assert.Equal("1/01/01/005", licence2.AbstractionLimits.Aggregates[0].LinkedLicences![3]);
        Assert.NotNull(licence2.AbstractionLimits.Aggregates[0].Limits);
        Assert.Single(licence2.AbstractionLimits.Aggregates[0].Limits);
        Assert.Equal("cubic meters", licence2.AbstractionLimits.Aggregates[0].Limits[0].Units);
        Assert.Equal(30, licence2.AbstractionLimits.Aggregates[0].Limits[0].Value);
        Assert.NotNull(licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews);
        Assert.Equal(2, licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews!.Length);
        Assert.Equal("10101001-LVUNKNOWN-LL-10101002-10101003-C30", licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Id);
        Assert.Equal("10101003-LVUNKNOWN-LL-10101001-10101002-10101004-C30", licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].Id);
        Assert.Single(licence2.LicenceSets);
        Assert.Equal(expectedLicenceSetId, licence2.LicenceSets[0].LicenceSetId);
        Assert.Equal(LicenceSetType.LicencesGroupedByAbstractionLimits, licence2.LicenceSets[0].LicenceSetType);
        
        var licence3 = licenceSets[0].Licences[3];
        Assert.Equal("1/01/01/003", licence3.LicenceNumber!.Value);            
        
        Assert.Equal(4, licence3.LinkedLicences.Length);
        Assert.Equal("1/01/01/001", licence3.LinkedLicences[0].LicenceNumber);
        Assert.Equal(2, licence3.LinkedLicences[0].ContainedIn!.Length);
        Assert.Equal(InformationDirection.Outgoing, licence3.LinkedLicences[0].ContainedIn![0].Direction);
        Assert.Equal(InformationDirection.Incoming, licence3.LinkedLicences[0].ContainedIn![1].Direction);
        Assert.Equal("1/01/01/002", licence3.LinkedLicences[1].LicenceNumber);
        Assert.Equal(2, licence3.LinkedLicences[1].ContainedIn!.Length);
        Assert.Equal(InformationDirection.Outgoing, licence3.LinkedLicences[1].ContainedIn![0].Direction);
        Assert.Equal(InformationDirection.Incoming, licence3.LinkedLicences[1].ContainedIn![1].Direction);
        Assert.Equal("1/01/01/004", licence3.LinkedLicences[2].LicenceNumber);
        Assert.Equal(2, licence3.LinkedLicences[2].ContainedIn!.Length);
        Assert.Equal(InformationDirection.Outgoing, licence3.LinkedLicences[2].ContainedIn![0].Direction);
        Assert.Equal(InformationDirection.Incoming, licence3.LinkedLicences[2].ContainedIn![1].Direction);
        Assert.Equal("1/01/01/005", licence3.LinkedLicences[3].LicenceNumber);
        Assert.Single(licence3.LinkedLicences[3].ContainedIn!);
        Assert.Equal(InformationDirection.ReferencedAlongside, licence3.LinkedLicences[3].ContainedIn![0].Direction);        

        Assert.NotNull(licence3.AbstractionLimits.Aggregates);
        Assert.Single(licence3.AbstractionLimits.Aggregates);
        Assert.NotNull(licence3.AbstractionLimits.Aggregates[0]);
        Assert.Equal("10101004-LVUNKNOWN-LL-10101001-10101002-10101003-10101005-C30", licence3.AbstractionLimits.Aggregates[0].Id);
        Assert.False(licence3.AbstractionLimits.Aggregates[0].IsAsIssued);
        Assert.NotNull(licence3.AbstractionLimits.Aggregates[0].IssuedDocumentView);
        Assert.Equal("10101003-LVUNKNOWN-LL-10101001-10101002-10101004-C30", licence3.AbstractionLimits.Aggregates[0].IssuedDocumentView!.Id);
        Assert.True(licence3.AbstractionLimits.Aggregates[0].Discrepancies!.HasDiscrepancies);
        Assert.Equal(2, licence3.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons.Length);
        Assert.Equal(AggregateDifferenceName.IsSuperset, licence3.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Name);
        Assert.Single(licence3.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Detail);
        Assert.Equal("10101004-LVUNKNOWN-LL-10101001-10101002-10101003-10101005-C30 is a superset of its views", licence3.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Detail[0]);
        Assert.Equal(AggregateDifferenceName.AdditionalLinkedLicences, licence3.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[1].Name);
        Assert.Equal(3, licence3.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[1].Detail.Length);
        Assert.Equal("There are 2 more licences (1/01/01/005, 1/01/01/004) in the aggregate than in view 10101001-LVUNKNOWN-LL-10101002-10101003-C30", licence3.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[1].Detail[0]);
        Assert.Equal("There are 2 more licences (1/01/01/005, 1/01/01/004) in the aggregate than in view 10101002-LVUNKNOWN-LL-10101001-10101003-C30", licence3.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[1].Detail[1]);
        Assert.Equal("There is 1 more licence (1/01/01/005) in the aggregate than in view 10101003-LVUNKNOWN-LL-10101001-10101002-10101004-C30", licence3.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[1].Detail[2]);
        Assert.NotNull(licence3.AbstractionLimits.Aggregates[0].LinkedLicences);
        Assert.Equal(4, licence3.AbstractionLimits.Aggregates[0].LinkedLicences!.Length);
        Assert.Equal("1/01/01/001", licence3.AbstractionLimits.Aggregates[0].LinkedLicences![0]);
        Assert.Equal("1/01/01/002", licence3.AbstractionLimits.Aggregates[0].LinkedLicences![1]);
        Assert.Equal("1/01/01/003", licence3.AbstractionLimits.Aggregates[0].LinkedLicences![2]);
        Assert.Equal("1/01/01/005", licence3.AbstractionLimits.Aggregates[0].LinkedLicences![3]);
        Assert.NotNull(licence3.AbstractionLimits.Aggregates[0].Limits);
        Assert.Single(licence3.AbstractionLimits.Aggregates[0].Limits);
        Assert.Equal("cubic meters", licence3.AbstractionLimits.Aggregates[0].Limits[0].Units);
        Assert.Equal(30, licence3.AbstractionLimits.Aggregates[0].Limits[0].Value);
        Assert.NotNull(licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews);
        Assert.Equal(2, licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews!.Length);
        Assert.Equal("10101001-LVUNKNOWN-LL-10101002-10101003-C30", licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Id);
        Assert.Equal("10101002-LVUNKNOWN-LL-10101001-10101003-C30", licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].Id);
        Assert.Single(licence3.LicenceSets);
        Assert.Equal(expectedLicenceSetId, licence3.LicenceSets[0].LicenceSetId);
        Assert.Equal(LicenceSetType.LicencesGroupedByAbstractionLimits, licence3.LicenceSets[0].LicenceSetType);
        
        // Check aggregate sets
        Assert.NotNull(licenceSets[0].AggregateSets!);
        Assert.Single(licenceSets[0].AggregateSets!);
        Assert.Equal("10101004-LVUNKNOWN-LL-10101001-10101002-10101003-10101005-C30", licenceSets[0].AggregateSets![0].Id);
        Assert.Null(licenceSets[0].AggregateSets![0].IsAsIssued);
        Assert.Null(licenceSets[0].AggregateSets![0].IssuedDocumentView);
        Assert.True(licenceSets[0].AggregateSets![0].Discrepancies!.HasDiscrepancies);
        Assert.Equal(2, licenceSets[0].AggregateSets![0].Discrepancies!.Reasons.Length);
        Assert.Equal(AggregateDifferenceName.IsSuperset,licenceSets[0].AggregateSets![0].Discrepancies!.Reasons[0].Name);
        Assert.Single(licenceSets[0].AggregateSets![0].Discrepancies!.Reasons[0].Detail);
        Assert.Equal("10101004-LVUNKNOWN-LL-10101001-10101002-10101003-10101005-C30 is a superset of its views", licenceSets[0].AggregateSets![0].Discrepancies!.Reasons[0].Detail[0]);
        Assert.Equal(AggregateDifferenceName.AdditionalLinkedLicences, licenceSets[0].AggregateSets![0].Discrepancies!.Reasons[1].Name);
        Assert.Equal(3, licenceSets[0].AggregateSets![0].Discrepancies!.Reasons[1].Detail.Length);
        Assert.Equal("There are 2 more licences (1/01/01/005, 1/01/01/004) in the aggregate than in view 10101001-LVUNKNOWN-LL-10101002-10101003-C30", licenceSets[0].AggregateSets![0].Discrepancies!.Reasons[1].Detail[0]);
        Assert.Equal("There are 2 more licences (1/01/01/005, 1/01/01/004) in the aggregate than in view 10101002-LVUNKNOWN-LL-10101001-10101003-C30", licenceSets[0].AggregateSets![0].Discrepancies!.Reasons[1].Detail[1]);
        Assert.Equal("There is 1 more licence (1/01/01/005) in the aggregate than in view 10101003-LVUNKNOWN-LL-10101001-10101002-10101004-C30", licenceSets[0].AggregateSets![0].Discrepancies!.Reasons[1].Detail[2]);
        Assert.True(licenceSets[0].AggregateSets![0].ContainsLegalText);
        Assert.Equal("1/01/01/004", licenceSets[0].AggregateSets![0].SourceLicenceNumber);
        Assert.Equal(4, licenceSets[0].AggregateSets![0].LinkedLicences!.Length);
        Assert.Single(licenceSets[0].AggregateSets![0].Limits);
        Assert.Equal(30, licenceSets[0].AggregateSets![0].Limits[0].Value);
        Assert.NotNull(licenceSets[0].AggregateSets![0].OtherLicenceViews);
        Assert.Equal(3, licenceSets[0].AggregateSets![0].OtherLicenceViews!.Length);
        Assert.Equal("10101001-LVUNKNOWN-LL-10101002-10101003-C30", licenceSets[0].AggregateSets![0].OtherLicenceViews![0].Id);
        Assert.Equal("1/01/01/001", licenceSets[0].AggregateSets![0].OtherLicenceViews![0].SourceLicenceNumber);
        Assert.True(licenceSets[0].AggregateSets![0].OtherLicenceViews![0].ContainsLegalText);
        Assert.Equal(2, licenceSets[0].AggregateSets![0].OtherLicenceViews![0].LinkedLicences!.Length);
        Assert.Single(licenceSets[0].AggregateSets![0].OtherLicenceViews![0].Limits);
        Assert.Equal(30, licenceSets[0].AggregateSets![0].OtherLicenceViews![0].Limits[0].Value);
        Assert.Equal("10101002-LVUNKNOWN-LL-10101001-10101003-C30", licenceSets[0].AggregateSets![0].OtherLicenceViews![1].Id);
        Assert.Equal("1/01/01/002", licenceSets[0].AggregateSets![0].OtherLicenceViews![1].SourceLicenceNumber);
        Assert.True(licenceSets[0].AggregateSets![0].OtherLicenceViews![1].ContainsLegalText);
        Assert.Equal(2, licenceSets[0].AggregateSets![0].OtherLicenceViews![1].LinkedLicences!.Length);
        Assert.Single(licenceSets[0].AggregateSets![0].OtherLicenceViews![1].Limits);
        Assert.Equal(30, licenceSets[0].AggregateSets![0].OtherLicenceViews![1].Limits[0].Value);
        Assert.Equal("10101003-LVUNKNOWN-LL-10101001-10101002-10101004-C30", licenceSets[0].AggregateSets![0].OtherLicenceViews![2].Id);
        Assert.Equal("1/01/01/003", licenceSets[0].AggregateSets![0].OtherLicenceViews![2].SourceLicenceNumber);
        Assert.True(licenceSets[0].AggregateSets![0].OtherLicenceViews![2].ContainsLegalText);
        Assert.Equal(3, licenceSets[0].AggregateSets![0].OtherLicenceViews![2].LinkedLicences!.Length);
        Assert.Single(licenceSets[0].AggregateSets![0].OtherLicenceViews![2].Limits);
        Assert.Equal(30, licenceSets[0].AggregateSets![0].OtherLicenceViews![2].Limits[0].Value);
    }
    
    [Fact]
    public async Task When2GroupsOf3LicencesEachLinkingToEachOther_Then2SeperateAggregateSetsMade()
    {
        var licence1MatchesResultPartA = GetLicenceMatchesResult(
            "1/01/01/001",
            "30 cubic meters per day in aggregate with 1/01/01/002 and 1/01/01/003",
            "30",
            "cubic meters",
            ["1/01/01/002", "1/01/01/003"],
            true);
        
        var licence1MatchesResultPartB = GetLicenceMatchesResult(
            "1/01/01/001",
            "60 cubic meters per day in aggregate with 1/01/01/004 and 1/01/01/005",
            "60",
            "cubic meters",
            ["1/01/01/004", "1/01/01/005"],
            true);

        var licence1Matches = licence1MatchesResultPartA.Matches!.ToList();
        var combinedLimitsSubResults = licence1Matches
            .Single(x => x.LabelGroupName == "AbstractionLimits")
            .SubResults
            .ToList();

        var newAbstractionLimits = licence1MatchesResultPartB
            .Matches!
            .Single(x => x.LabelGroupName == "AbstractionLimits");
        
        var newSubResults = newAbstractionLimits.SubResults;
        combinedLimitsSubResults.AddRange(newSubResults);
        
        var licence1AbstractionLimits = licence1Matches
            .Single(x => x.LabelGroupName == "AbstractionLimits");
            
        licence1AbstractionLimits.SubResults = combinedLimitsSubResults;

        var combinedText = licence1AbstractionLimits.Text!.ToList();
        combinedText.AddRange(newAbstractionLimits.Text!);

        licence1AbstractionLimits.Text = combinedText;
        
        var licence1MatchesResult = new MatchesResult
        {
            Matches = licence1Matches
        };

        var licence2MatchesResult = GetLicenceMatchesResult(
            "1/01/01/002",
            "30 cubic meters per day in aggregate with 1/01/01/001 and 1/01/01/003",
            "30",
            "cubic meters",
            ["1/01/01/001", "1/01/01/003"],
            true);
        
        var licence3MatchesResult = GetLicenceMatchesResult(
            "1/01/01/003",
            "30 cubic meters per day in aggregate with 1/01/01/001 and 1/01/01/002",
            "30",
            "cubic meters",
            ["1/01/01/001", "1/01/01/002"],
            true);
        
        var licence4MatchesResult = GetLicenceMatchesResult(
            "1/01/01/004",
            "60 cubic meters per day in aggregate with 1/01/01/001 and 1/01/01/005",
            "60",
            "cubic meters",
            ["1/01/01/001", "1/01/01/005"],
            true);
        
        var licence5MatchesResult = GetLicenceMatchesResult(
            "1/01/01/005",
            "60 cubic meters per day in aggregate with 1/01/01/001 and 1/01/01/004",
            "60",
            "cubic meters",
            ["1/01/01/001", "1/01/01/004"],
            true);

        var data = new Dictionary<string, MatchesResult>
        {
            { "1/01/01/002", licence2MatchesResult },
            { "1/01/01/003", licence3MatchesResult },
            { "1/01/01/004", licence4MatchesResult },
            { "1/01/01/005", licence5MatchesResult }
        };
        
        var lookupConfig = new LookupConfiguration(
            AbstractionLicenceLabelConfiguration.GetLabels(),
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

        var licenceSets = await AbstractionLicenceSchemaConverter.ToLicenceSetsAsync(
            licence1MatchesResult,
            new TestPdfDataExtractorService(data),
            -1,
            lookupConfig,
            null,
            new TestNaldDataLookupService(),
            dmsDataForFile: new DmsFileData());
        
        Assert.NotNull(licenceSets);
        Assert.Equal(2, licenceSets.Count);
        
        Assert.Equal(LicenceSetType.LicencesGroupedByAbstractionLimits, licenceSets[0].LicenceSetType);
        Assert.Equal("LIM10101001-10101002-10101003", licenceSets[0].LicenceSetId);
        Assert.Equal(3, licenceSets[0].Licences.Length);
        
        Assert.Equal(LicenceSetType.LicencesGroupedByAbstractionLimits, licenceSets[1].LicenceSetType);
        Assert.Equal("LIM10101001-10101004-10101005", licenceSets[1].LicenceSetId);
        Assert.Equal(3, licenceSets[1].Licences.Length);
        
        var licence1 = licenceSets[0].Licences[0];
        Assert.Equal("1/01/01/001", licence1.LicenceNumber!.Value);            
        
        Assert.Equal(4, licence1.LinkedLicences.Length);
        Assert.Equal("1/01/01/002", licence1.LinkedLicences[0].LicenceNumber);
        Assert.Equal(2, licence1.LinkedLicences[0].ContainedIn!.Length);
        Assert.Equal(InformationDirection.Outgoing, licence1.LinkedLicences[0].ContainedIn![0].Direction);
        Assert.Equal(InformationDirection.Incoming, licence1.LinkedLicences[0].ContainedIn![1].Direction);
        Assert.Equal("1/01/01/003", licence1.LinkedLicences[1].LicenceNumber);
        Assert.Equal(2, licence1.LinkedLicences[1].ContainedIn!.Length);
        Assert.Equal(InformationDirection.Outgoing, licence1.LinkedLicences[1].ContainedIn![0].Direction);
        Assert.Equal(InformationDirection.Incoming, licence1.LinkedLicences[1].ContainedIn![1].Direction);
        Assert.Equal("1/01/01/004", licence1.LinkedLicences[2].LicenceNumber);
        Assert.Equal(2, licence1.LinkedLicences[2].ContainedIn!.Length);
        Assert.Equal(InformationDirection.Outgoing, licence1.LinkedLicences[2].ContainedIn![0].Direction);
        Assert.Equal(InformationDirection.Incoming, licence1.LinkedLicences[2].ContainedIn![1].Direction);
        Assert.Equal("1/01/01/005", licence1.LinkedLicences[3].LicenceNumber);
        Assert.Equal(2, licence1.LinkedLicences[3].ContainedIn!.Length);
        Assert.Equal(InformationDirection.Outgoing, licence1.LinkedLicences[3].ContainedIn![0].Direction);
        Assert.Equal(InformationDirection.Incoming, licence1.LinkedLicences[3].ContainedIn![1].Direction);

        Assert.NotNull(licence1.AbstractionLimits.Aggregates);
        Assert.Equal(2, licence1.AbstractionLimits.Aggregates.Length);
        Assert.NotNull(licence1.AbstractionLimits.Aggregates[0]);
        Assert.Equal("10101001-LVUNKNOWN-LL-10101002-10101003-C30", licence1.AbstractionLimits.Aggregates[0].Id);
        Assert.True(licence1.AbstractionLimits.Aggregates[0].IsAsIssued);
        Assert.Null(licence1.AbstractionLimits.Aggregates[0].IssuedDocumentView);
        Assert.Null(licence1.AbstractionLimits.Aggregates[0].Discrepancies);
        Assert.True(licence1.AbstractionLimits.Aggregates[0].ContainsLegalText);
        Assert.NotNull(licence1.AbstractionLimits.Aggregates[0].LinkedLicences);
        Assert.Equal(2, licence1.AbstractionLimits.Aggregates[0].LinkedLicences!.Length);
        Assert.Equal("1/01/01/002", licence1.AbstractionLimits.Aggregates[0].LinkedLicences![0]);
        Assert.Equal("1/01/01/003", licence1.AbstractionLimits.Aggregates[0].LinkedLicences![1]);
        Assert.NotNull(licence1.AbstractionLimits.Aggregates[0].Limits);
        Assert.Single(licence1.AbstractionLimits.Aggregates[0].Limits);
        Assert.Equal("cubic meters", licence1.AbstractionLimits.Aggregates[0].Limits[0].Units);
        Assert.Equal(30, licence1.AbstractionLimits.Aggregates[0].Limits[0].Value);
        Assert.NotNull(licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews);
        Assert.Equal(2, licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews!.Length);
        Assert.Equal("10101002-LVUNKNOWN-LL-10101001-10101003-C30", licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Id);
        Assert.Null(licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].IsAsIssued);
        Assert.Null(licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].IssuedDocumentView);
        Assert.Single(licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences);
        Assert.Equal(AggregateDifferenceName.DifferentOrderOnly, licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[0].Name);
        Assert.Equal("10101003-LVUNKNOWN-LL-10101001-10101002-C30", licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].Id);
        Assert.Null(licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].IsAsIssued);
        Assert.Null(licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].IssuedDocumentView);
        Assert.Single(licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].Differences);
        Assert.Equal(AggregateDifferenceName.DifferentOrderOnly, licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].Differences[0].Name);
        Assert.NotNull(licence1.AbstractionLimits.Aggregates[1]);
        Assert.Equal("10101001-LVUNKNOWN-LL-10101004-10101005-C60", licence1.AbstractionLimits.Aggregates[1].Id);
        Assert.True(licence1.AbstractionLimits.Aggregates[1].IsAsIssued);
        Assert.Null(licence1.AbstractionLimits.Aggregates[1].IssuedDocumentView);
        Assert.Null(licence1.AbstractionLimits.Aggregates[1].Discrepancies);
        Assert.True(licence1.AbstractionLimits.Aggregates[1].ContainsLegalText);
        Assert.NotNull(licence1.AbstractionLimits.Aggregates[1].LinkedLicences);
        Assert.Equal(2, licence1.AbstractionLimits.Aggregates[1].LinkedLicences!.Length);
        Assert.Equal("1/01/01/004", licence1.AbstractionLimits.Aggregates[1].LinkedLicences![0]);
        Assert.Equal("1/01/01/005", licence1.AbstractionLimits.Aggregates[1].LinkedLicences![1]);
        Assert.NotNull(licence1.AbstractionLimits.Aggregates[1].Limits);
        Assert.Single(licence1.AbstractionLimits.Aggregates[1].Limits);
        Assert.Equal("cubic meters", licence1.AbstractionLimits.Aggregates[1].Limits[0].Units);
        Assert.Equal(60, licence1.AbstractionLimits.Aggregates[1].Limits[0].Value);
        Assert.NotNull(licence1.AbstractionLimits.Aggregates[1].OtherLicenceViews);
        Assert.Equal(2, licence1.AbstractionLimits.Aggregates[1].OtherLicenceViews!.Length);
        Assert.Equal("10101004-LVUNKNOWN-LL-10101001-10101005-C60", licence1.AbstractionLimits.Aggregates[1].OtherLicenceViews![0].Id);
        Assert.Null(licence1.AbstractionLimits.Aggregates[1].OtherLicenceViews![0].IsAsIssued);
        Assert.Null(licence1.AbstractionLimits.Aggregates[1].OtherLicenceViews![0].IssuedDocumentView);
        Assert.Equal("10101005-LVUNKNOWN-LL-10101001-10101004-C60", licence1.AbstractionLimits.Aggregates[1].OtherLicenceViews![1].Id);
        Assert.Null(licence1.AbstractionLimits.Aggregates[1].OtherLicenceViews![1].IsAsIssued);
        Assert.Null(licence1.AbstractionLimits.Aggregates[1].OtherLicenceViews![1].IssuedDocumentView);
        Assert.Equal(2, licence1.LicenceSets.Length);
        Assert.Equal("LIM10101001-10101002-10101003", licence1.LicenceSets[0].LicenceSetId);
        Assert.Equal(LicenceSetType.LicencesGroupedByAbstractionLimits, licence1.LicenceSets[0].LicenceSetType);
        Assert.Equal("LIM10101001-10101004-10101005", licence1.LicenceSets[1].LicenceSetId);
        Assert.Equal(LicenceSetType.LicencesGroupedByAbstractionLimits, licence1.LicenceSets[1].LicenceSetType);
        
        var licence2 = licenceSets[0].Licences[1];
        Assert.Equal("1/01/01/002", licence2.LicenceNumber!.Value);            
        
        Assert.Equal(2, licence2.LinkedLicences.Length);
        Assert.Equal("1/01/01/001", licence2.LinkedLicences[0].LicenceNumber);
        Assert.Equal(2, licence2.LinkedLicences[0].ContainedIn!.Length);
        Assert.Equal(InformationDirection.Outgoing, licence2.LinkedLicences[0].ContainedIn![0].Direction);
        Assert.Equal(InformationDirection.Incoming, licence2.LinkedLicences[0].ContainedIn![1].Direction);
        Assert.Equal("1/01/01/003", licence2.LinkedLicences[1].LicenceNumber);
        Assert.Equal(2, licence2.LinkedLicences[1].ContainedIn!.Length);
        Assert.Equal(InformationDirection.Outgoing, licence2.LinkedLicences[1].ContainedIn![0].Direction);
        Assert.Equal(InformationDirection.Incoming, licence2.LinkedLicences[1].ContainedIn![1].Direction);

        Assert.NotNull(licence2.AbstractionLimits.Aggregates);
        Assert.Single(licence2.AbstractionLimits.Aggregates);
        Assert.NotNull(licence2.AbstractionLimits.Aggregates[0]);
        Assert.Equal("10101002-LVUNKNOWN-LL-10101001-10101003-C30", licence2.AbstractionLimits.Aggregates[0].Id);
        Assert.True(licence2.AbstractionLimits.Aggregates[0].IsAsIssued);
        Assert.Null(licence2.AbstractionLimits.Aggregates[0].IssuedDocumentView);
        Assert.Null(licence2.AbstractionLimits.Aggregates[0].Discrepancies);
        Assert.NotNull(licence2.AbstractionLimits.Aggregates[0].LinkedLicences);
        Assert.Equal(2, licence2.AbstractionLimits.Aggregates[0].LinkedLicences!.Length);
        Assert.Equal("1/01/01/001", licence2.AbstractionLimits.Aggregates[0].LinkedLicences![0]);
        Assert.Equal("1/01/01/003", licence2.AbstractionLimits.Aggregates[0].LinkedLicences![1]);
        Assert.NotNull(licence2.AbstractionLimits.Aggregates[0].Limits);
        Assert.Single(licence2.AbstractionLimits.Aggregates[0].Limits);
        Assert.Equal("cubic meters", licence2.AbstractionLimits.Aggregates[0].Limits[0].Units);
        Assert.Equal(30, licence2.AbstractionLimits.Aggregates[0].Limits[0].Value);
        Assert.NotNull(licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews);
        Assert.Equal(2, licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews!.Length);
        Assert.Equal("10101001-LVUNKNOWN-LL-10101002-10101003-C30", licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Id);
        Assert.Null(licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].IsAsIssued);
        Assert.Null(licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].IssuedDocumentView);
        Assert.Equal("10101003-LVUNKNOWN-LL-10101001-10101002-C30", licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].Id);
        Assert.Null(licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].IsAsIssued);
        Assert.Null(licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].IssuedDocumentView);
        Assert.Single(licence2.LicenceSets);
        Assert.Equal("LIM10101001-10101002-10101003", licence2.LicenceSets[0].LicenceSetId);
        Assert.Equal(LicenceSetType.LicencesGroupedByAbstractionLimits, licence2.LicenceSets[0].LicenceSetType);
        
        var licence3 = licenceSets[0].Licences[2];
        Assert.Equal("1/01/01/003", licence3.LicenceNumber!.Value);            
        
        Assert.Equal(2, licence3.LinkedLicences.Length);
        Assert.Equal("1/01/01/001", licence3.LinkedLicences[0].LicenceNumber);
        Assert.Equal(2, licence3.LinkedLicences[0].ContainedIn!.Length);
        Assert.Equal(InformationDirection.Outgoing, licence3.LinkedLicences[0].ContainedIn![0].Direction);
        Assert.Equal(InformationDirection.Incoming, licence3.LinkedLicences[0].ContainedIn![1].Direction);
        Assert.Equal("1/01/01/002", licence3.LinkedLicences[1].LicenceNumber);
        Assert.Equal(2, licence3.LinkedLicences[1].ContainedIn!.Length);
        Assert.Equal(InformationDirection.Outgoing, licence3.LinkedLicences[1].ContainedIn![0].Direction);
        Assert.Equal(InformationDirection.Incoming, licence3.LinkedLicences[1].ContainedIn![1].Direction);

        Assert.NotNull(licence3.AbstractionLimits.Aggregates);
        Assert.Single(licence3.AbstractionLimits.Aggregates);
        Assert.NotNull(licence3.AbstractionLimits.Aggregates[0]);
        Assert.Equal("10101003-LVUNKNOWN-LL-10101001-10101002-C30", licence3.AbstractionLimits.Aggregates[0].Id);
        Assert.True(licence3.AbstractionLimits.Aggregates[0].IsAsIssued);
        Assert.Null(licence3.AbstractionLimits.Aggregates[0].IssuedDocumentView);
        Assert.Null(licence3.AbstractionLimits.Aggregates[0].Discrepancies);
        Assert.NotNull(licence3.AbstractionLimits.Aggregates[0].LinkedLicences);
        Assert.Equal(2, licence3.AbstractionLimits.Aggregates[0].LinkedLicences!.Length);
        Assert.Equal("1/01/01/001", licence3.AbstractionLimits.Aggregates[0].LinkedLicences![0]);
        Assert.Equal("1/01/01/002", licence3.AbstractionLimits.Aggregates[0].LinkedLicences![1]);
        Assert.NotNull(licence3.AbstractionLimits.Aggregates[0].Limits);
        Assert.Single(licence3.AbstractionLimits.Aggregates[0].Limits);
        Assert.Equal("cubic meters", licence3.AbstractionLimits.Aggregates[0].Limits[0].Units);
        Assert.Equal(30, licence3.AbstractionLimits.Aggregates[0].Limits[0].Value);
        Assert.Single(licence3.LicenceSets);
        Assert.Equal("LIM10101001-10101002-10101003", licence3.LicenceSets[0].LicenceSetId);
        Assert.Equal(LicenceSetType.LicencesGroupedByAbstractionLimits, licence3.LicenceSets[0].LicenceSetType);
        
        // Check aggregate sets
        Assert.Equal(2, licenceSets.Count);
        Assert.NotNull(licenceSets[0].AggregateSets);
        Assert.Single(licenceSets[0].AggregateSets!);
        Assert.Equal("10101001-LVUNKNOWN-LL-10101002-10101003-C30", licenceSets[0].AggregateSets![0].Id);
        Assert.Null(licenceSets[0].AggregateSets![0].IsAsIssued);
        Assert.Null(licenceSets[0].AggregateSets![0].IssuedDocumentView);
        Assert.Null(licenceSets[0].AggregateSets![0].Discrepancies);
        Assert.True(licenceSets[0].AggregateSets![0].ContainsLegalText);
        Assert.Equal("1/01/01/001", licenceSets[0].AggregateSets![0].SourceLicenceNumber);
        Assert.Equal(2, licenceSets[0].AggregateSets![0].LinkedLicences!.Length);
        Assert.Single(licenceSets[0].AggregateSets![0].Limits);
        Assert.Equal(30, licenceSets[0].AggregateSets![0].Limits[0].Value);
        Assert.NotNull(licenceSets[0].AggregateSets![0].OtherLicenceViews);
        Assert.Equal(2, licenceSets[0].AggregateSets![0].OtherLicenceViews!.Length);
        Assert.Equal("10101002-LVUNKNOWN-LL-10101001-10101003-C30", licenceSets[0].AggregateSets![0].OtherLicenceViews![0].Id);
        Assert.Null(licenceSets[0].AggregateSets![0].OtherLicenceViews![0].IsAsIssued);
        Assert.Null(licenceSets[0].AggregateSets![0].OtherLicenceViews![0].IssuedDocumentView);
        Assert.Equal("1/01/01/002", licenceSets[0].AggregateSets![0].OtherLicenceViews![0].SourceLicenceNumber);
        Assert.True(licenceSets[0].AggregateSets![0].OtherLicenceViews![0].ContainsLegalText);
        Assert.Equal(2, licenceSets[0].AggregateSets![0].OtherLicenceViews![0].LinkedLicences!.Length);
        Assert.Single(licenceSets[0].AggregateSets![0].OtherLicenceViews![0].Limits);
        Assert.Equal(30, licenceSets[0].AggregateSets![0].OtherLicenceViews![0].Limits[0].Value);
        Assert.Equal("10101003-LVUNKNOWN-LL-10101001-10101002-C30", licenceSets[0].AggregateSets![0].OtherLicenceViews![1].Id);
        Assert.Null(licenceSets[0].AggregateSets![0].OtherLicenceViews![1].IsAsIssued);
        Assert.Null(licenceSets[0].AggregateSets![0].OtherLicenceViews![1].IssuedDocumentView);        
        Assert.Equal("1/01/01/003", licenceSets[0].AggregateSets![0].OtherLicenceViews![1].SourceLicenceNumber);
        Assert.True(licenceSets[0].AggregateSets![0].OtherLicenceViews![1].ContainsLegalText);
        Assert.Equal(2, licenceSets[0].AggregateSets![0].OtherLicenceViews![1].LinkedLicences!.Length);
        Assert.Single(licenceSets[0].AggregateSets![0].OtherLicenceViews![1].Limits);
        Assert.Equal(30, licenceSets[0].AggregateSets![0].OtherLicenceViews![1].Limits[0].Value);
        
        Assert.NotNull(licenceSets[1].AggregateSets);
        Assert.Single(licenceSets[1].AggregateSets!);
        Assert.Equal("10101001-LVUNKNOWN-LL-10101004-10101005-C60", licenceSets[1].AggregateSets![0].Id);
        Assert.Null(licenceSets[1].AggregateSets![0].IsAsIssued);
        Assert.Null(licenceSets[1].AggregateSets![0].IssuedDocumentView);
        Assert.Null(licenceSets[1].AggregateSets![0].Discrepancies);
        Assert.True(licenceSets[1].AggregateSets![0].ContainsLegalText);
        Assert.Equal("1/01/01/001", licenceSets[1].AggregateSets![0].SourceLicenceNumber);
        Assert.Equal(2, licenceSets[1].AggregateSets![0].LinkedLicences!.Length);
        Assert.Single(licenceSets[1].AggregateSets![0].Limits);
        Assert.Equal(60, licenceSets[1].AggregateSets![0].Limits[0].Value);
        Assert.NotNull(licenceSets[1].AggregateSets![0].OtherLicenceViews);
        Assert.Equal(2, licenceSets[1].AggregateSets![0].OtherLicenceViews!.Length);
        Assert.Equal("10101004-LVUNKNOWN-LL-10101001-10101005-C60", licenceSets[1].AggregateSets![0].OtherLicenceViews![0].Id);
        Assert.Null(licenceSets[1].AggregateSets![0].OtherLicenceViews![0].IsAsIssued);
        Assert.Null(licenceSets[1].AggregateSets![0].OtherLicenceViews![0].IssuedDocumentView);
        Assert.Equal("1/01/01/004", licenceSets[1].AggregateSets![0].OtherLicenceViews![0].SourceLicenceNumber);
        Assert.True(licenceSets[1].AggregateSets![0].OtherLicenceViews![0].ContainsLegalText);
        Assert.Equal(2, licenceSets[1].AggregateSets![0].OtherLicenceViews![0].LinkedLicences!.Length);
        Assert.Single(licenceSets[1].AggregateSets![0].OtherLicenceViews![0].Limits);
        Assert.Equal(60, licenceSets[1].AggregateSets![0].OtherLicenceViews![0].Limits[0].Value);
        Assert.Equal("10101005-LVUNKNOWN-LL-10101001-10101004-C60", licenceSets[1].AggregateSets![0].OtherLicenceViews![1].Id);
        Assert.Null(licenceSets[1].AggregateSets![0].OtherLicenceViews![1].IsAsIssued);
        Assert.Null(licenceSets[1].AggregateSets![0].OtherLicenceViews![1].IssuedDocumentView);
        Assert.Equal("1/01/01/005", licenceSets[1].AggregateSets![0].OtherLicenceViews![1].SourceLicenceNumber);
        Assert.True(licenceSets[1].AggregateSets![0].OtherLicenceViews![1].ContainsLegalText);
        Assert.Equal(2, licenceSets[1].AggregateSets![0].OtherLicenceViews![1].LinkedLicences!.Length);
        Assert.Single(licenceSets[1].AggregateSets![0].OtherLicenceViews![1].Limits);
        Assert.Equal(60, licenceSets[1].AggregateSets![0].OtherLicenceViews![1].Limits[0].Value);
    }
    
    [Fact]
    public async Task When2GroupsOf3LicencesEachLinkingToEachSeperateScrapes_Then2SeperateAggregateSetsMade()
    {
        var licence1MatchesResult = GetLicenceMatchesResult(
            "1/01/01/001",
            "30 cubic meters per day in aggregate with 1/01/01/002 and 1/01/01/003",
            "30",
            "cubic meters",
            ["1/01/01/002", "1/01/01/003"],
            true);
        
        var licence2MatchesResult = GetLicenceMatchesResult(
            "1/01/01/002",
            "30 cubic meters per day in aggregate with 1/01/01/001 and 1/01/01/003",
            "30",
            "cubic meters",
            ["1/01/01/001", "1/01/01/003"],
            true);
        
        var licence3MatchesResult = GetLicenceMatchesResult(
            "1/01/01/003",
            "30 cubic meters per day in aggregate with 1/01/01/001 and 1/01/01/002",
            "30",
            "cubic meters",
            ["1/01/01/001", "1/01/01/002"],
            true);
        
        var data1 = new Dictionary<string, MatchesResult>
        {
            { "1/01/01/002", licence2MatchesResult },
            { "1/01/01/003", licence3MatchesResult }
        };
        
        var lookupConfig = new LookupConfiguration(
            AbstractionLicenceLabelConfiguration.GetLabels(),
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

        var licenceSets1 = await AbstractionLicenceSchemaConverter.ToLicenceSetsAsync(
            licence1MatchesResult,
            new TestPdfDataExtractorService(data1),
            -1,
            lookupConfig,
            null,
            new TestNaldDataLookupService(),
            dmsDataForFile: new DmsFileData());

        var licence4MatchesResult = GetLicenceMatchesResult(
            "1/01/01/004",
            "60 cubic meters per day in aggregate with 1/01/01/001 and 1/01/01/005",
            "60",
            "cubic meters",
            ["1/01/01/001", "1/01/01/005"],
            true);
        
        var licence5MatchesResult = GetLicenceMatchesResult(
            "1/01/01/005",
            "60 cubic meters per day in aggregate with 1/01/01/001 and 1/01/01/004",
            "60",
            "cubic meters",
            ["1/01/01/001", "1/01/01/004"],
            true);
        
        var data2 = new Dictionary<string, MatchesResult>
        {
            { "1/01/01/001", licence1MatchesResult }, // TODO do the condition where this isnt here
            { "1/01/01/005", licence5MatchesResult }
        };
        
        var licenceSets2 = await AbstractionLicenceSchemaConverter.ToLicenceSetsAsync(
            licence4MatchesResult,
            new TestPdfDataExtractorService(data2),
            -1,
            lookupConfig,
            null,
            new TestNaldDataLookupService(),
            dmsDataForFile: new DmsFileData());
        
        var licenceSetGroups = new List<IReadOnlyList<LicenceSet>>
        {
            licenceSets1,
            licenceSets2
        };

        var allLicenceSets = await AbstractionLicenceSchemaConverter.AddAdditionalLicenceSetsAsync(
            licenceSetGroups,
            lookupConfig,
            new TestNaldDataLookupService());
        
        AbstractionLicenceSchemaConverter.CalculateCombinedAggregates(allLicenceSets);
        
        // TODO add a test where its the 3rd party that mentions these licences
        
        Assert.NotNull(allLicenceSets);
        Assert.Equal(2, allLicenceSets.Count);
        
        Assert.Equal(LicenceSetType.LicencesGroupedByAbstractionLimits, allLicenceSets[0].LicenceSetType);
        Assert.Equal("LIM10101001-10101002-10101003", allLicenceSets[0].LicenceSetId);
        Assert.Equal(3, allLicenceSets[0].Licences.Length);
        
        var licence1 = allLicenceSets[0].Licences[0];
        Assert.Equal("1/01/01/001", licence1.LicenceNumber!.Value);
        
        Assert.Equal(4, licence1.LinkedLicences.Length);
        Assert.Equal("1/01/01/002", licence1.LinkedLicences[0].LicenceNumber);
        Assert.Equal(2, licence1.LinkedLicences[0].ContainedIn!.Length);
        Assert.Equal(InformationDirection.Outgoing, licence1.LinkedLicences[0].ContainedIn![0].Direction);
        Assert.Equal(InformationDirection.Incoming, licence1.LinkedLicences[0].ContainedIn![1].Direction);
        Assert.Equal("1/01/01/003", licence1.LinkedLicences[1].LicenceNumber);
        Assert.Equal(2, licence1.LinkedLicences[1].ContainedIn!.Length);
        Assert.Equal(InformationDirection.Outgoing, licence1.LinkedLicences[1].ContainedIn![0].Direction);
        Assert.Equal(InformationDirection.Incoming, licence1.LinkedLicences[1].ContainedIn![1].Direction);
        Assert.Equal("1/01/01/004", licence1.LinkedLicences[2].LicenceNumber);
        Assert.Single(licence1.LinkedLicences[2].ContainedIn!);
        Assert.Equal(InformationDirection.Incoming, licence1.LinkedLicences[2].ContainedIn![0].Direction);
        Assert.Equal("1/01/01/005", licence1.LinkedLicences[3].LicenceNumber);
        Assert.Single(licence1.LinkedLicences[3].ContainedIn!);
        Assert.Equal(InformationDirection.Incoming, licence1.LinkedLicences[3].ContainedIn![0].Direction);

        Assert.NotNull(licence1.AbstractionLimits.Aggregates);
        Assert.Equal(2, licence1.AbstractionLimits.Aggregates.Length);
        Assert.NotNull(licence1.AbstractionLimits.Aggregates[0]);
        Assert.Equal("10101001-LVUNKNOWN-LL-10101002-10101003-C30", licence1.AbstractionLimits.Aggregates[0].Id);
        Assert.True(licence1.AbstractionLimits.Aggregates[0].IsAsIssued);
        Assert.Null(licence1.AbstractionLimits.Aggregates[0].IssuedDocumentView);
        Assert.Null(licence1.AbstractionLimits.Aggregates[0].Discrepancies);
        Assert.True(licence1.AbstractionLimits.Aggregates[0].ContainsLegalText);
        Assert.NotNull(licence1.AbstractionLimits.Aggregates[0].LinkedLicences);
        Assert.Equal(2, licence1.AbstractionLimits.Aggregates[0].LinkedLicences!.Length);
        Assert.Equal("1/01/01/002", licence1.AbstractionLimits.Aggregates[0].LinkedLicences![0]);
        Assert.Equal("1/01/01/003", licence1.AbstractionLimits.Aggregates[0].LinkedLicences![1]);
        Assert.NotNull(licence1.AbstractionLimits.Aggregates[0].Limits);
        Assert.Single(licence1.AbstractionLimits.Aggregates[0].Limits);
        Assert.Equal("cubic meters", licence1.AbstractionLimits.Aggregates[0].Limits[0].Units);
        Assert.Equal(30, licence1.AbstractionLimits.Aggregates[0].Limits[0].Value);
        Assert.NotNull(licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews);
        Assert.Equal(2, licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews!.Length);
        Assert.Equal("10101002-LVUNKNOWN-LL-10101001-10101003-C30", licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Id);
        Assert.Null(licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].IsAsIssued);
        Assert.Null(licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].IssuedDocumentView);
        Assert.Equal("10101003-LVUNKNOWN-LL-10101001-10101002-C30", licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].Id);
        Assert.Null(licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].IsAsIssued);
        Assert.Null(licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].IssuedDocumentView);
        Assert.NotNull(licence1.AbstractionLimits.Aggregates[1]);
        Assert.Equal("10101004-LVUNKNOWN-LL-10101001-10101005-C60", licence1.AbstractionLimits.Aggregates[1].Id);
        Assert.Null(licence1.AbstractionLimits.Aggregates[1].IsAsIssued); // TODO should be false
        Assert.Null(licence1.AbstractionLimits.Aggregates[1].IssuedDocumentView);
        Assert.Null(licence1.AbstractionLimits.Aggregates[1].Discrepancies);
        Assert.Equal("1/01/01/004", licence1.AbstractionLimits.Aggregates[1].SourceLicenceNumber);
        Assert.True(licence1.AbstractionLimits.Aggregates[1].ContainsLegalText);
        Assert.NotNull(licence1.AbstractionLimits.Aggregates[1].LinkedLicences);
        Assert.Equal(2, licence1.AbstractionLimits.Aggregates[1].LinkedLicences!.Length);
        Assert.Equal("1/01/01/001", licence1.AbstractionLimits.Aggregates[1].LinkedLicences![0]);
        Assert.Equal("1/01/01/005", licence1.AbstractionLimits.Aggregates[1].LinkedLicences![1]);
        Assert.NotNull(licence1.AbstractionLimits.Aggregates[1].Limits);
        Assert.Single(licence1.AbstractionLimits.Aggregates[1].Limits);
        Assert.Equal("cubic meters", licence1.AbstractionLimits.Aggregates[1].Limits[0].Units);
        Assert.Equal(60, licence1.AbstractionLimits.Aggregates[1].Limits[0].Value);
        Assert.NotNull(licence1.AbstractionLimits.Aggregates[1].OtherLicenceViews);
        Assert.Single(licence1.AbstractionLimits.Aggregates[1].OtherLicenceViews!);
        Assert.Equal("10101005-LVUNKNOWN-LL-10101001-10101004-C60", licence1.AbstractionLimits.Aggregates[1].OtherLicenceViews![0].Id);
        Assert.Null(licence1.AbstractionLimits.Aggregates[1].OtherLicenceViews![0].IsAsIssued);
        Assert.Null(licence1.AbstractionLimits.Aggregates[1].OtherLicenceViews![0].IssuedDocumentView);
        Assert.Equal(2, licence1.LicenceSets.Length);
        Assert.Equal("LIM10101001-10101002-10101003", licence1.LicenceSets[0].LicenceSetId);
        Assert.Equal(LicenceSetType.LicencesGroupedByAbstractionLimits, licence1.LicenceSets[0].LicenceSetType);
        Assert.Equal("LIM10101001-10101004-10101005", licence1.LicenceSets[1].LicenceSetId);
        Assert.Equal(LicenceSetType.LicencesGroupedByAbstractionLimits, licence1.LicenceSets[1].LicenceSetType);
        
        var licence2 = licenceSets1[0].Licences[1];
        Assert.Equal("1/01/01/002", licence2.LicenceNumber!.Value);            
        
        Assert.Equal(2, licence2.LinkedLicences.Length);
        Assert.Equal("1/01/01/001", licence2.LinkedLicences[0].LicenceNumber);
        Assert.Equal(2, licence2.LinkedLicences[0].ContainedIn!.Length);
        Assert.Equal(InformationDirection.Outgoing, licence2.LinkedLicences[0].ContainedIn![0].Direction);
        Assert.Equal(InformationDirection.Incoming, licence2.LinkedLicences[0].ContainedIn![1].Direction);
        Assert.Equal("1/01/01/003", licence2.LinkedLicences[1].LicenceNumber);
        Assert.Equal(2, licence2.LinkedLicences[1].ContainedIn!.Length);
        Assert.Equal(InformationDirection.Outgoing, licence2.LinkedLicences[1].ContainedIn![0].Direction);
        Assert.Equal(InformationDirection.Incoming, licence2.LinkedLicences[1].ContainedIn![1].Direction);

        Assert.NotNull(licence2.AbstractionLimits.Aggregates);
        Assert.Single(licence2.AbstractionLimits.Aggregates);
        Assert.NotNull(licence2.AbstractionLimits.Aggregates[0]);
        Assert.Equal("10101002-LVUNKNOWN-LL-10101001-10101003-C30", licence2.AbstractionLimits.Aggregates[0].Id);
        Assert.True(licence2.AbstractionLimits.Aggregates[0].IsAsIssued);
        Assert.Null(licence2.AbstractionLimits.Aggregates[0].IssuedDocumentView);
        Assert.Null(licence2.AbstractionLimits.Aggregates[0].Discrepancies);
        Assert.NotNull(licence2.AbstractionLimits.Aggregates[0].LinkedLicences);
        Assert.Equal(2, licence2.AbstractionLimits.Aggregates[0].LinkedLicences!.Length);
        Assert.Equal("1/01/01/001", licence2.AbstractionLimits.Aggregates[0].LinkedLicences![0]);
        Assert.Equal("1/01/01/003", licence2.AbstractionLimits.Aggregates[0].LinkedLicences![1]);
        Assert.NotNull(licence2.AbstractionLimits.Aggregates[0].Limits);
        Assert.Single(licence2.AbstractionLimits.Aggregates[0].Limits);
        Assert.Equal("cubic meters", licence2.AbstractionLimits.Aggregates[0].Limits[0].Units);
        Assert.Equal(30, licence2.AbstractionLimits.Aggregates[0].Limits[0].Value);
        Assert.NotNull(licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews);
        Assert.Equal(2, licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews!.Length);
        Assert.Equal("10101001-LVUNKNOWN-LL-10101002-10101003-C30", licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Id);
        Assert.Null(licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].IsAsIssued);
        Assert.Null(licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].IssuedDocumentView);
        Assert.Equal("10101003-LVUNKNOWN-LL-10101001-10101002-C30", licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].Id);
        Assert.Null(licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].IsAsIssued);
        Assert.Null(licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].IssuedDocumentView);
        Assert.Single(licence2.LicenceSets);
        Assert.Equal("LIM10101001-10101002-10101003", licence2.LicenceSets[0].LicenceSetId);
        Assert.Equal(LicenceSetType.LicencesGroupedByAbstractionLimits, licence2.LicenceSets[0].LicenceSetType);
        
        Assert.Equal(LicenceSetType.LicencesGroupedByAbstractionLimits, licenceSets2[0].LicenceSetType);
        Assert.Equal("LIM10101001-10101004-10101005", licenceSets2[0].LicenceSetId);
        Assert.Equal(3, licenceSets2[0].Licences.Length);
        
        var licence3 = licenceSets1[0].Licences[2];
        Assert.Equal("1/01/01/003", licence3.LicenceNumber!.Value);            
        
        Assert.Equal(2, licence3.LinkedLicences.Length);
        Assert.Equal("1/01/01/001", licence3.LinkedLicences[0].LicenceNumber);
        Assert.Equal(2, licence3.LinkedLicences[0].ContainedIn!.Length);
        Assert.Equal(InformationDirection.Outgoing, licence3.LinkedLicences[0].ContainedIn![0].Direction);
        Assert.Equal(InformationDirection.Incoming, licence3.LinkedLicences[0].ContainedIn![1].Direction);
        Assert.Equal("1/01/01/002", licence3.LinkedLicences[1].LicenceNumber);
        Assert.Equal(2, licence3.LinkedLicences[1].ContainedIn!.Length);
        Assert.Equal(InformationDirection.Outgoing, licence3.LinkedLicences[1].ContainedIn![0].Direction);
        Assert.Equal(InformationDirection.Incoming, licence3.LinkedLicences[1].ContainedIn![1].Direction);

        Assert.NotNull(licence3.AbstractionLimits.Aggregates);
        Assert.Single(licence3.AbstractionLimits.Aggregates);
        Assert.NotNull(licence3.AbstractionLimits.Aggregates[0]);
        Assert.Equal("10101003-LVUNKNOWN-LL-10101001-10101002-C30", licence3.AbstractionLimits.Aggregates[0].Id);
        Assert.True(licence3.AbstractionLimits.Aggregates[0].IsAsIssued);
        Assert.Null(licence3.AbstractionLimits.Aggregates[0].IssuedDocumentView);
        Assert.Null(licence3.AbstractionLimits.Aggregates[0].Discrepancies);
        Assert.NotNull(licence3.AbstractionLimits.Aggregates[0].LinkedLicences);
        Assert.Equal(2, licence3.AbstractionLimits.Aggregates[0].LinkedLicences!.Length);
        Assert.Equal("1/01/01/001", licence3.AbstractionLimits.Aggregates[0].LinkedLicences![0]);
        Assert.Equal("1/01/01/002", licence3.AbstractionLimits.Aggregates[0].LinkedLicences![1]);
        Assert.NotNull(licence3.AbstractionLimits.Aggregates[0].Limits);
        Assert.Single(licence3.AbstractionLimits.Aggregates[0].Limits);
        Assert.Equal("cubic meters", licence3.AbstractionLimits.Aggregates[0].Limits[0].Units);
        Assert.Equal(30, licence3.AbstractionLimits.Aggregates[0].Limits[0].Value);
        Assert.Single(licence3.LicenceSets);
        Assert.Equal("LIM10101001-10101002-10101003", licence3.LicenceSets[0].LicenceSetId);
        Assert.Equal(LicenceSetType.LicencesGroupedByAbstractionLimits, licence3.LicenceSets[0].LicenceSetType);
        
        // Check aggregate sets
        Assert.NotNull(allLicenceSets[0].AggregateSets);
        Assert.Single(allLicenceSets[0].AggregateSets!);
        Assert.Equal("10101001-LVUNKNOWN-LL-10101002-10101003-C30", allLicenceSets[0].AggregateSets![0].Id);
        Assert.Null(allLicenceSets[0].AggregateSets![0].IsAsIssued);
        Assert.Null(allLicenceSets[0].AggregateSets![0].IssuedDocumentView);
        Assert.True(allLicenceSets[0].AggregateSets![0].ContainsLegalText);
        Assert.Equal("1/01/01/001", allLicenceSets[0].AggregateSets![0].SourceLicenceNumber);
        Assert.Equal(2, allLicenceSets[0].AggregateSets![0].LinkedLicences!.Length);
        Assert.Single(allLicenceSets[0].AggregateSets![0].Limits);
        Assert.Equal(30, allLicenceSets[0].AggregateSets![0].Limits[0].Value);
        Assert.NotNull(allLicenceSets[0].AggregateSets![0].OtherLicenceViews);
        Assert.Equal(2, allLicenceSets[0].AggregateSets![0].OtherLicenceViews!.Length);
        Assert.Equal("10101002-LVUNKNOWN-LL-10101001-10101003-C30", allLicenceSets[0].AggregateSets![0].OtherLicenceViews![0].Id);
        Assert.Null(allLicenceSets[0].AggregateSets![0].OtherLicenceViews![0].IsAsIssued);
        Assert.Null(allLicenceSets[0].AggregateSets![0].OtherLicenceViews![0].IssuedDocumentView);
        Assert.Equal("1/01/01/002", allLicenceSets[0].AggregateSets![0].OtherLicenceViews![0].SourceLicenceNumber);
        Assert.True(allLicenceSets[0].AggregateSets![0].OtherLicenceViews![0].ContainsLegalText);
        Assert.Equal(2, allLicenceSets[0].AggregateSets![0].OtherLicenceViews![0].LinkedLicences!.Length);
        Assert.Single(allLicenceSets[0].AggregateSets![0].OtherLicenceViews![0].Limits);
        Assert.Equal(30, allLicenceSets[0].AggregateSets![0].OtherLicenceViews![0].Limits[0].Value);
        Assert.Equal("10101003-LVUNKNOWN-LL-10101001-10101002-C30", allLicenceSets[0].AggregateSets![0].OtherLicenceViews![1].Id);
        Assert.Null(allLicenceSets[0].AggregateSets![0].OtherLicenceViews![1].IsAsIssued);
        Assert.Null(allLicenceSets[0].AggregateSets![0].OtherLicenceViews![1].IssuedDocumentView);
        Assert.Equal("1/01/01/003", allLicenceSets[0].AggregateSets![0].OtherLicenceViews![1].SourceLicenceNumber);
        Assert.True(allLicenceSets[0].AggregateSets![0].OtherLicenceViews![1].ContainsLegalText);
        Assert.Equal(2, allLicenceSets[0].AggregateSets![0].OtherLicenceViews![1].LinkedLicences!.Length);
        Assert.Single(allLicenceSets[0].AggregateSets![0].OtherLicenceViews![1].Limits);
        Assert.Equal(30, allLicenceSets[0].AggregateSets![0].OtherLicenceViews![1].Limits[0].Value);
        
        // Look at second set of licences

        Assert.Equal(3, allLicenceSets[1].Licences.Length);
        
        var licence4 = allLicenceSets[1].Licences[0];
        Assert.Equal("1/01/01/004", licence4.LicenceNumber!.Value);
        Assert.NotNull(licence4.AbstractionLimits.Aggregates);
        Assert.Single(licence4.AbstractionLimits.Aggregates);
        Assert.NotNull(licence4.AbstractionLimits.Aggregates[0]);
        Assert.Equal("10101004-LVUNKNOWN-LL-10101001-10101005-C60", licence4.AbstractionLimits.Aggregates[0].Id);
        Assert.True(licence4.AbstractionLimits.Aggregates[0].IsAsIssued);
        Assert.Null(licence4.AbstractionLimits.Aggregates[0].IssuedDocumentView);
        Assert.Null(licence4.AbstractionLimits.Aggregates[0].Discrepancies);
        
        var licence5 = allLicenceSets[1].Licences[1];
        Assert.Equal("1/01/01/001", licence5.LicenceNumber!.Value);
        Assert.NotNull(licence5.AbstractionLimits.Aggregates);
        Assert.Equal(2, licence5.AbstractionLimits.Aggregates.Length);
        Assert.NotNull(licence5.AbstractionLimits.Aggregates[0]);
        Assert.Equal("10101001-LVUNKNOWN-LL-10101002-10101003-C30", licence5.AbstractionLimits.Aggregates[0].Id);
        Assert.True(licence5.AbstractionLimits.Aggregates[0].IsAsIssued);
        Assert.Null(licence5.AbstractionLimits.Aggregates[0].IssuedDocumentView);
        Assert.Null(licence5.AbstractionLimits.Aggregates[0].Discrepancies);
        Assert.NotNull(licence5.AbstractionLimits.Aggregates[1]);
        Assert.Equal("10101004-LVUNKNOWN-LL-10101001-10101005-C60", licence5.AbstractionLimits.Aggregates[1].Id);
        Assert.True(licence5.AbstractionLimits.Aggregates[0].IsAsIssued);
        Assert.Null(licence5.AbstractionLimits.Aggregates[0].IssuedDocumentView);
        Assert.Null(licence5.AbstractionLimits.Aggregates[1].Discrepancies);
        
        var licence6 = allLicenceSets[1].Licences[2];
        Assert.Equal("1/01/01/005", licence6.LicenceNumber!.Value);
        Assert.NotNull(licence6.AbstractionLimits.Aggregates);
        Assert.Single(licence6.AbstractionLimits.Aggregates);
        Assert.NotNull(licence6.AbstractionLimits.Aggregates[0]);
        Assert.Equal("10101005-LVUNKNOWN-LL-10101001-10101004-C60", licence6.AbstractionLimits.Aggregates[0].Id);
        Assert.Null(licence6.AbstractionLimits.Aggregates[0].Discrepancies);
        
        Assert.NotNull(allLicenceSets[1].AggregateSets);
        Assert.Single(allLicenceSets[1].AggregateSets!);
        Assert.Equal("10101004-LVUNKNOWN-LL-10101001-10101005-C60", allLicenceSets[1].AggregateSets![0].Id);
        Assert.Null(allLicenceSets[1].AggregateSets![0].IsAsIssued);
        Assert.Null(allLicenceSets[1].AggregateSets![0].IssuedDocumentView);
        Assert.True(allLicenceSets[1].AggregateSets![0].ContainsLegalText);
        Assert.Equal("1/01/01/004", allLicenceSets[1].AggregateSets![0].SourceLicenceNumber);
        Assert.Equal(2, allLicenceSets[1].AggregateSets![0].LinkedLicences!.Length);
        Assert.Single(allLicenceSets[1].AggregateSets![0].Limits);
        Assert.Equal(60, allLicenceSets[1].AggregateSets![0].Limits[0].Value);
        Assert.NotNull(allLicenceSets[1].AggregateSets![0].OtherLicenceViews);
        Assert.Single(allLicenceSets[1].AggregateSets![0].OtherLicenceViews!);
        Assert.Equal("10101005-LVUNKNOWN-LL-10101001-10101004-C60", allLicenceSets[1].AggregateSets![0].OtherLicenceViews![0].Id);
        Assert.Null(allLicenceSets[1].AggregateSets![0].OtherLicenceViews![0].IsAsIssued);
        Assert.Null(allLicenceSets[1].AggregateSets![0].OtherLicenceViews![0].IssuedDocumentView);
        Assert.Equal("1/01/01/005", allLicenceSets[1].AggregateSets![0].OtherLicenceViews![0].SourceLicenceNumber);
        Assert.True(allLicenceSets[1].AggregateSets![0].OtherLicenceViews![0].ContainsLegalText);
        Assert.Equal(2, allLicenceSets[1].AggregateSets![0].OtherLicenceViews![0].LinkedLicences!.Length);
        Assert.Single(allLicenceSets[1].AggregateSets![0].OtherLicenceViews![0].Limits);
        Assert.Equal(60, allLicenceSets[1].AggregateSets![0].OtherLicenceViews![0].Limits[0].Value);
    }

    private static MatchesResult GetLicenceMatchesResult(
        string sourceLicenceNumber,
        string? abstractionLimitsText,
        string? value,
        string? units,
        List<string> linkedLicenceNumbers,
        bool containsLegalText = false,
        DateTime? issueDate = null)
    {
        var limitLines = !string.IsNullOrEmpty(abstractionLimitsText)
            ? TextToLines(abstractionLimitsText)
            : [];
        
        var baseSubResults = !string.IsNullOrEmpty(value) && !string.IsNullOrEmpty(units)
            ? new List<LabelGroupResult>
            {
                new()
                {
                    MatchedLabelName = "PerDayValue",
                    MatchedLabelRelatedName = "PerDayUnits",
                    Text = TextToLines(value),
                    MatchedLabelTextFirstLine = "per day"
                },
                new()
                {
                    MatchedLabelName = "PerDayUnits",
                    Text = TextToLines(units)
                }
            }
            : [];

        if (containsLegalText)
        {
            baseSubResults.Add(new LabelGroupResult
            {
                MatchedLabelName = "LegalText",
                Text = TextToLines("As may be renewed from time to time")
            });
        }
        
        baseSubResults.AddRange(linkedLicenceNumbers
            .Select(linkedLicenceNumber => new LabelGroupResult
            {
                MatchedLabelName = "LinkedLicenceNumber",
                Text = TextToLines(linkedLicenceNumber)
            }));

        var dateOfIssueList = new List<LabelGroupResult>();
        
        if (issueDate != null)
        {
            dateOfIssueList.Add(new LabelGroupResult
            {
                LabelGroupName = "DateOfIssue",
                Text = TextToLines(issueDate.Value.Date.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture))
            });
        }
        
        return new MatchesResult
        {
            Matches = [
                new LabelGroupResult
                {
                  LabelGroupName = "LicenceNumber",
                  Text = TextToLines(sourceLicenceNumber)
                },
                ..dateOfIssueList,
                new LabelGroupResult
                {
                    LabelGroupName = "AbstractionLimits",
                    Text = limitLines,
                    SubResults = [
                        new LabelGroupResult
                        {
                            MatchedLabelName = "AbstractionLimitPoint",
                            Text = limitLines,
                            SubResults = [
                                new()
                                {
                                    MatchedLabelName = "AbstractionLimitPointSub",
                                    Text = limitLines,
                                    SubResults = baseSubResults
                                }
                            ]
                        }
                    ]
                }
            ]
        };
    }

    public static List<DocumentLine> TextToLines(string text)
    {
        return
        [
            new()
            {
                Columns =
                [
                    new DocumentLineColumn
                    {
                        Words = text
                            .Split(' ')
                            .Select(word => new DocumentLineWord { Text = word })
                            .ToList()
                    }
                ]
            }
        ];
    }
}