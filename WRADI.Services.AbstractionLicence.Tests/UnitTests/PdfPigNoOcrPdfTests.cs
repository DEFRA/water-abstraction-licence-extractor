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
            [], // Labels are not read here, and building them is slow on first use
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
        Assert.Single(licence1.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Details);
        Assert.Equal("No accompanying incoming link from 1/01/01/002", licence1.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Details[0].Message);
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
        Assert.Single(licence2.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Details);
        Assert.Single(licence2.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Details);
        Assert.Equal("1/01/01/002 does not link out to 1/01/01/001", licence2.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Details[0].Message);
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
        Assert.Single(licenceSets[0].AggregateSets![0].Discrepancies!.Reasons[0].Details);
        Assert.Equal("No accompanying incoming link from 1/01/01/002", licenceSets[0].AggregateSets![0].Discrepancies!.Reasons[0].Details[0].Message);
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
        Assert.Equal(issueDates?[0], licence1.AbstractionLimits.Aggregates[0].IssueDate);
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
                licence1.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Details.Length);
            Assert.Equal(
                "The aggregate {0} is newer (01/03/2026) then view {1} (01/01/2026)",
                licence1.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Details[0].Message);
            Assert.Equal(
                "The aggregate {0} is newer (01/03/2026) then view {1} (01/02/2026)",
                licence1.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Details[1].Message);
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
            Assert.Single(licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[0].Details);
            Assert.Equal(
                "The view {0} is older (01/02/2026) then aggregate {1} (01/03/2026)",
                licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[0].Details[0].Message);
        }
        else
        {
            Assert.Equal(AggregateDifferenceName.DifferentOrderOnly,
                licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[0].Name);
            Assert.Single(licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[0].Details);
            Assert.Equal(
                "Aggregates are the same (only different by the perspective of which licence they were found in)",
                licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[0].Details[0].Message);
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
                "The view {0} is older (01/01/2026) then aggregate {1} (01/03/2026)",
                licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].Differences[0].Details[0].Message);
        }
        else
        {
            Assert.Equal(AggregateDifferenceName.DifferentOrderOnly,
                licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].Differences[0].Name);
            Assert.Equal(
                "Aggregates are the same (only different by the perspective of which licence they were found in)",
                licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].Differences[0].Details[0].Message);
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
        Assert.Equal(issueDates?[1], licence2.AbstractionLimits.Aggregates[0].IssueDate);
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
            Assert.Single(licence2.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Details);
            Assert.Equal(
                "The aggregate {0} is older (01/02/2026) then view {1} (01/03/2026)",
                licence2.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Details[0].Message);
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
                "The view {0} is newer (01/03/2026) then aggregate {1} (01/02/2026)",
                licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[0].Details[0].Message);
        }
        else
        {
            Assert.Equal(AggregateDifferenceName.DifferentOrderOnly, licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[0].Name);
            Assert.Single(licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[0].Details);
            Assert.Equal("Aggregates are the same (only different by the perspective of which licence they were found in)", licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[0].Details[0].Message);
        }
        
        Assert.Equal(100, licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].PercentageSimilarity);
        Assert.Equal($"10101003-LV{expectedIssueDate3Str}-LL-10101001-10101002-C30", licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].Id);
        Assert.Null(licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].IsAsIssued);

        if (expectedDiscrepancies)
        {
            Assert.Equal(AggregateDifferenceName.IsOlderButOtherwiseIdentical,
                licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].Differences[0].Name);
            Assert.Equal(
                "The view {0} is older (01/01/2026) then aggregate {1} (01/02/2026)",
                licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].Differences[0].Details[0].Message);
        }
        else
        {
            Assert.Equal(AggregateDifferenceName.DifferentOrderOnly, licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].Differences[0].Name);
            Assert.Single(licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].Differences[0].Details);
            Assert.Equal("Aggregates are the same (only different by the perspective of which licence they were found in)", licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].Differences[0].Details[0].Message);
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
        Assert.Equal(issueDates?[2], licence3.AbstractionLimits.Aggregates[0].IssueDate);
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
                "The view {0} is newer (01/03/2026) then aggregate {1} (01/01/2026)",
                licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[0].Details[0].Message);
        }
        else
        {
            Assert.Equal(AggregateDifferenceName.DifferentOrderOnly,
                licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[0].Name);
            Assert.Single(licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[0].Details);
            Assert.Equal(
                "Aggregates are the same (only different by the perspective of which licence they were found in)",
                licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[0].Details[0].Message);
        }

        Assert.Equal(100, licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].PercentageSimilarity);
        Assert.Equal($"10101002-LV{expectedIssueDate2Str}-LL-10101001-10101003-C30", licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].Id);
        Assert.Null(licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].IsAsIssued);

        if (expectedDiscrepancies)
        {
            Assert.Equal(AggregateDifferenceName.IsNewerButOtherwiseIdentical,
                licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].Differences[0].Name);
            Assert.Equal(
                "The view {0} is newer (01/02/2026) then aggregate {1} (01/01/2026)",
                licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].Differences[0].Details[0].Message);
        }
        else
        {
            Assert.Equal(AggregateDifferenceName.DifferentOrderOnly,
                licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].Differences[0].Name);
            Assert.Single(licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].Differences[0].Details);
            Assert.Equal(
                "Aggregates are the same (only different by the perspective of which licence they were found in)",
                licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].Differences[0].Details[0].Message);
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
                "The view {0} is older (01/02/2026) then aggregate {1} (01/03/2026)",
                licenceSets[0].AggregateSets![0].OtherLicenceViews![0].Differences[0].Details[0].Message);
        }
        else
        {
            Assert.Equal(AggregateDifferenceName.DifferentOrderOnly,
                licenceSets[0].AggregateSets![0].OtherLicenceViews![0].Differences[0].Name);
            Assert.Single(licenceSets[0].AggregateSets![0].OtherLicenceViews![0].Differences[0].Details);
            Assert.Equal(
                "Aggregates are the same (only different by the perspective of which licence they were found in)",
                licenceSets[0].AggregateSets![0].OtherLicenceViews![0].Differences[0].Details[0].Message);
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
                "The view {0} is older (01/01/2026) then aggregate {1} (01/03/2026)",
                licenceSets[0].AggregateSets![0].OtherLicenceViews![1].Differences[0].Details[0].Message);
        }
        else
        {
            Assert.Equal(AggregateDifferenceName.DifferentOrderOnly,
                licenceSets[0].AggregateSets![0].OtherLicenceViews![1].Differences[0].Name);
            Assert.Single(licenceSets[0].AggregateSets![0].OtherLicenceViews![1].Differences[0].Details);
            Assert.Equal(
                "Aggregates are the same (only different by the perspective of which licence they were found in)",
                licenceSets[0].AggregateSets![0].OtherLicenceViews![1].Differences[0].Details[0].Message);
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
        Assert.Equal(issueDates?[0], licence1.AbstractionLimits.Aggregates[0].IssueDate);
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
            licence1.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Details.Length);
        Assert.Equal(
            "The aggregate {0} is older (01/01/2026) then view {1} (01/02/2026)",
            licence1.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Details[0].Message);
        Assert.Equal(
            "The aggregate {0} is older (01/01/2026) then view {1} (01/03/2026)",
            licence1.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Details[1].Message);

        Assert.NotNull(licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews);
        Assert.Equal(2, licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews!.Length);
        Assert.Equal($"10101002-LV{expectedIssueDate2Str}-LL-10101001-10101003-C30", licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Id);
        Assert.Null(licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].IsAsIssued);
        Assert.Single(licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences);

        Assert.Equal(AggregateDifferenceName.IsNewerButOtherwiseIdentical,
            licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[0].Name);
        Assert.Single(licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[0].Details);
        Assert.Equal(
            "The view {0} is newer (01/03/2026) then aggregate {1} (01/01/2026)",
            licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[0].Details[0].Message);

        Assert.Equal(100, licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].PercentageSimilarity);
        Assert.Equal($"10101003-LV{expectedIssueDate3Str}-LL-10101001-10101002-C30", licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].Id);
        Assert.Null(licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].IsAsIssued);
        
        Assert.Single(licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].Differences);

        Assert.Equal(AggregateDifferenceName.IsNewerButOtherwiseIdentical,
            licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].Differences[0].Name);
        Assert.Equal(
            "The view {0} is newer (01/02/2026) then aggregate {1} (01/01/2026)",
            licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].Differences[0].Details[0].Message);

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
        Assert.Equal(issueDates?[1], licence2.AbstractionLimits.Aggregates[0].IssueDate);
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
        Assert.Equal(2, licence2.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Details.Length);
        Assert.Equal(
            "The aggregate {0} is newer (01/03/2026) then view {1} (01/01/2026)",
            licence2.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Details[0].Message);
        Assert.Equal(
            "The aggregate {0} is newer (01/03/2026) then view {1} (01/02/2026)",
            licence2.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Details[1].Message);
        
        Assert.NotNull(licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews);
        Assert.Equal(2, licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews!.Length);
        Assert.Equal($"10101001-LV{expectedIssueDate1Str}-LL-10101002-10101003-C30", licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Id);
        Assert.Null(licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].IsAsIssued);
        Assert.Single(licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences);

        Assert.Equal(AggregateDifferenceName.IsOlderButOtherwiseIdentical,
            licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[0].Name);
        Assert.Equal(
            "The view {0} is older (01/01/2026) then aggregate {1} (01/03/2026)",
            licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[0].Details[0].Message);
        
        Assert.Equal(100, licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].PercentageSimilarity);
        Assert.Equal($"10101003-LV{expectedIssueDate3Str}-LL-10101001-10101002-C30", licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].Id);
        Assert.Null(licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].IsAsIssued);

        Assert.Equal(AggregateDifferenceName.IsOlderButOtherwiseIdentical,
            licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].Differences[0].Name);
        Assert.Equal(
            "The view {0} is older (01/02/2026) then aggregate {1} (01/03/2026)",
            licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].Differences[0].Details[0].Message);
        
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
        Assert.Equal(issueDates?[2], licence3.AbstractionLimits.Aggregates[0].IssueDate);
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
            "The view {0} is older (01/01/2026) then aggregate {1} (01/02/2026)",
            licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[0].Details[0].Message);

        Assert.Equal(100, licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].PercentageSimilarity);
        Assert.Equal($"10101002-LV{expectedIssueDate2Str}-LL-10101001-10101003-C30", licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].Id);
        Assert.Null(licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].IsAsIssued);

        Assert.Equal(AggregateDifferenceName.IsNewerButOtherwiseIdentical,
            licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].Differences[0].Name);
        Assert.Equal(
            "The view {0} is newer (01/03/2026) then aggregate {1} (01/02/2026)",
            licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].Differences[0].Details[0].Message);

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
        Assert.Equal(2, licenceSets[0].AggregateSets![0].Discrepancies!.Reasons[0].Details.Length);
        Assert.Equal("The aggregate {0} is newer (01/03/2026) then view {1} (01/01/2026)", licenceSets[0].AggregateSets![0].Discrepancies!.Reasons[0].Details[0].Message);
        Assert.Equal("The aggregate {0} is newer (01/03/2026) then view {1} (01/02/2026)", licenceSets[0].AggregateSets![0].Discrepancies!.Reasons[0].Details[1].Message);
        
        Assert.NotNull(licenceSets[0].AggregateSets![0].OtherLicenceViews);
        Assert.Equal(2, licenceSets[0].AggregateSets![0].OtherLicenceViews!.Length);
        Assert.Equal($"10101001-LV{expectedIssueDate1Str}-LL-10101002-10101003-C30", licenceSets[0].AggregateSets![0].OtherLicenceViews![0].Id);
        Assert.Null(licenceSets[0].AggregateSets![0].OtherLicenceViews![0].IsAsIssued);
        Assert.Null(licenceSets[0].AggregateSets![0].OtherLicenceViews![0].IssuedDocumentView);
        Assert.Single(licenceSets[0].AggregateSets![0].OtherLicenceViews![0].Differences);

        Assert.Equal(AggregateDifferenceName.IsOlderButOtherwiseIdentical,
            licenceSets[0].AggregateSets![0].OtherLicenceViews![0].Differences[0].Name);
        Assert.Equal(
            "The view {0} is older (01/01/2026) then aggregate {1} (01/03/2026)",
            licenceSets[0].AggregateSets![0].OtherLicenceViews![0].Differences[0].Details[0].Message);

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
            "The view {0} is older (01/02/2026) then aggregate {1} (01/03/2026)",
            licenceSets[0].AggregateSets![0].OtherLicenceViews![1].Differences[0].Details[0].Message);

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
        Assert.Equal(AggregateDifferenceName.IsNewer,
            licence1.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Name);
        Assert.Equal(2, licence1.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Details.Length);
        Assert.Equal("The aggregate {0} is newer (01/03/2026) then view {1} (01/01/2026)",
            licence1.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Details[0].Message);
        Assert.Equal("The aggregate {0} is newer (01/03/2026) then view {1} (01/02/2026)",
            licence1.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Details[1].Message);
        Assert.Equal(AggregateDifferenceName.LimitHasDifferentValue,
            licence1.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[1].Name);
        Assert.Equal(2, licence1.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[1].Details.Length);
        Assert.Equal("The limit for PerDay (cubic meters) is 60 in aggregate {0} but 30 in view {1}",
            licence1.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[1].Details[0].Message);
        Assert.Equal("The limit for PerDay (cubic meters) is 60 in aggregate {0} but 30 in view {1}",
            licence1.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[1].Details[1].Message);
        Assert.Equal(AggregateDifferenceName.CombinedTotalDifferent,
            licence1.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[2].Name);
        Assert.Equal(2, licence1.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[2].Details.Length);
        Assert.Equal("The combined total for aggregate {0} is 60, where as the combined total for view {1} is 30",
            licence1.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[2].Details[0].Message);
        Assert.Equal("The combined total for aggregate {0} is 60, where as the combined total for view {1} is 30",
            licence1.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[2].Details[1].Message);   
        Assert.False(licence1.AbstractionLimits.Aggregates[0].IsAsIssued);
        Assert.NotNull(licence1.AbstractionLimits.Aggregates[0].IssuedDocumentView);
        Assert.Equal("10101001-LV20260201-LL-10101002-10101003-C30", licence1.AbstractionLimits.Aggregates[0].IssuedDocumentView!.Id);
        Assert.Equal(AggregateDifferenceName.IsOlder, licence1.AbstractionLimits.Aggregates[0].IssuedDocumentView!.Differences[0].Name);
        Assert.Equal(AggregateDifferenceName.LimitHasDifferentValue, licence1.AbstractionLimits.Aggregates[0].IssuedDocumentView!.Differences[1].Name);
        Assert.Single(licence1.AbstractionLimits.Aggregates[0].IssuedDocumentView!.Differences[1].Details);
        Assert.Equal("The limit for PerDay (cubic meters) is 60 in aggregate {0} but 30 in view {1}", licence1.AbstractionLimits.Aggregates[0].IssuedDocumentView!.Differences[1].Details[0].Message);
        Assert.Equal(90, licence1.AbstractionLimits.Aggregates[0].IssuedDocumentView!.PercentageSimilarity);
        Assert.NotNull(licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews);
        Assert.Single(licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews!);
        Assert.Equal("10101002-LV20260101-LL-10101001-10101003-C30", licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Id);
        Assert.Null(licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].IsAsIssued);
        Assert.Null(licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].IssuedDocumentView);
        Assert.Equal(3, licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences.Length);
        Assert.Equal(AggregateDifferenceName.IsOlder, licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[0].Name);
        Assert.Single(licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[0].Details);
        Assert.Equal("The view {0} is older (01/01/2026) then aggregate {1} (01/03/2026)", licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[0].Details[0].Message);        
        Assert.Equal(AggregateDifferenceName.LimitHasDifferentValue, licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[1].Name);
        Assert.Single(licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[1].Details);
        Assert.Equal("The limit for PerDay (cubic meters) is 60 in aggregate {0} but 30 in view {1}", licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[1].Details[0].Message);
        Assert.Equal(AggregateDifferenceName.CombinedTotalDifferent, licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[2].Name);
        Assert.Single(licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[2].Details);
        Assert.Equal("The combined total for aggregate {0} is 60, where as the combined total for view {1} is 30", licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[2].Details[0].Message);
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
        Assert.Equal(AggregateDifferenceName.IsOlder, licence2.AbstractionLimits.Aggregates[0].IssuedDocumentView!.Differences[0].Name);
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
        Assert.Equal(AggregateDifferenceName.IsNewer,
            licence1.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Name);
        Assert.Equal(2, licence2.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Details.Length);
        Assert.Equal("The aggregate {0} is newer (01/03/2026) then view {1} (01/01/2026)",
            licence2.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Details[0].Message);
        Assert.Equal("The aggregate {0} is newer (01/03/2026) then view {1} (01/02/2026)",
            licence2.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Details[1].Message);
        Assert.Equal(AggregateDifferenceName.LimitHasDifferentValue,
            licence1.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[1].Name);
        Assert.Equal(2, licence2.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[1].Details.Length);
        Assert.Equal("The limit for PerDay (cubic meters) is 60 in aggregate {0} but 30 in view {1}",
            licence2.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[1].Details[0].Message);
        Assert.Equal("The limit for PerDay (cubic meters) is 60 in aggregate {0} but 30 in view {1}",
            licence2.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[1].Details[1].Message);
        Assert.Equal(AggregateDifferenceName.CombinedTotalDifferent,
            licence1.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[2].Name);
        Assert.Equal(2, licence2.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[2].Details.Length);
        Assert.Equal("The combined total for aggregate {0} is 60, where as the combined total for view {1} is 30",
            licence2.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[2].Details[0].Message);
        Assert.Equal("The combined total for aggregate {0} is 60, where as the combined total for view {1} is 30",
            licence2.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[2].Details[1].Message);
        Assert.Single(licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews!);
        Assert.Equal("10101001-LV20260201-LL-10101002-10101003-C30", licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Id);
        Assert.Equal(AggregateDifferenceName.IsOlder, licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[0].Name);
        Assert.Null(licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].IsAsIssued);
        Assert.Null(licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].IssuedDocumentView);
        Assert.Equal(AggregateDifferenceName.LimitHasDifferentValue, licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[1].Name);
        Assert.Single(licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[1].Details);
        Assert.Equal("The limit for PerDay (cubic meters) is 60 in aggregate {0} but 30 in view {1}", licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[1].Details[0].Message);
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
        Assert.Equal(AggregateDifferenceName.IsNewer, licence3.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Name);
        Assert.Equal(AggregateDifferenceName.LimitHasDifferentValue, licence3.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[1].Name);
        Assert.Equal(2, licence3.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[1].Details.Length);
        Assert.Equal("The limit for PerDay (cubic meters) is 60 in aggregate {0} but 30 in view {1}", licence3.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[1].Details[0].Message);
        Assert.Equal("The limit for PerDay (cubic meters) is 60 in aggregate {0} but 30 in view {1}", licence3.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[1].Details[1].Message);
        Assert.Equal(AggregateDifferenceName.CombinedTotalDifferent, licence3.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[2].Name);
        Assert.Equal(2, licence3.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[2].Details.Length);
        Assert.Equal("The combined total for aggregate {0} is 60, where as the combined total for view {1} is 30", licence3.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[2].Details[0].Message);
        Assert.Equal("The combined total for aggregate {0} is 60, where as the combined total for view {1} is 30", licence3.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[2].Details[1].Message);
        Assert.Equal("10101001-LV20260201-LL-10101002-10101003-C30", licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Id);
        Assert.Null(licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].IsAsIssued);
        Assert.Null(licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].IssuedDocumentView);
        Assert.Equal(3, licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences.Length);
        Assert.Equal(AggregateDifferenceName.IsOlder, licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[0].Name);
        Assert.Single(licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[0].Details);
        Assert.Equal("The view {0} is older (01/02/2026) then aggregate {1} (01/03/2026)", licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[0].Details[0].Message);
        Assert.Equal(AggregateDifferenceName.LimitHasDifferentValue, licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[1].Name);
        Assert.Single(licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[1].Details);
        Assert.Equal("The limit for PerDay (cubic meters) is 60 in aggregate {0} but 30 in view {1}", licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[1].Details[0].Message);
        Assert.Equal(AggregateDifferenceName.CombinedTotalDifferent, licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[2].Name);
        Assert.Single(licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[2].Details);
        Assert.Equal("The combined total for aggregate {0} is 60, where as the combined total for view {1} is 30", licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[2].Details[0].Message);
        Assert.Equal(90, licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].PercentageSimilarity);
        Assert.Equal("10101002-LV20260101-LL-10101001-10101003-C30", licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].Id);
        Assert.Null(licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].IsAsIssued);
        Assert.Null(licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].IssuedDocumentView);
        Assert.Equal(3, licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].Differences.Length);
        Assert.Equal(AggregateDifferenceName.IsOlder, licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].Differences[0].Name);
        Assert.Single(licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].Differences[0].Details);
        Assert.Equal("The view {0} is older (01/01/2026) then aggregate {1} (01/03/2026)", licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].Differences[0].Details[0].Message);        
        Assert.Equal(AggregateDifferenceName.LimitHasDifferentValue, licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].Differences[1].Name);
        Assert.Single(licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].Differences[1].Details);
        Assert.Equal("The limit for PerDay (cubic meters) is 60 in aggregate {0} but 30 in view {1}", licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].Differences[1].Details[0].Message);
        Assert.Equal(AggregateDifferenceName.CombinedTotalDifferent, licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].Differences[2].Name);
        Assert.Single(licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].Differences[2].Details);
        Assert.Equal("The combined total for aggregate {0} is 60, where as the combined total for view {1} is 30", licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].Differences[2].Details[0].Message);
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
        Assert.Equal(AggregateDifferenceName.IsNewer, licenceSets[0].AggregateSets![0].Discrepancies!.Reasons[0].Name);
        Assert.Equal(AggregateDifferenceName.LimitHasDifferentValue, licenceSets[0].AggregateSets![0].Discrepancies!.Reasons[1].Name);
        Assert.NotNull(licenceSets[0].AggregateSets![0].OtherLicenceViews);
        Assert.Equal(2, licenceSets[0].AggregateSets![0].OtherLicenceViews!.Length);
        Assert.Equal("10101001-LV20260201-LL-10101002-10101003-C30", licenceSets[0].AggregateSets![0].OtherLicenceViews![0].Id);
        Assert.Equal("1/01/01/001", licenceSets[0].AggregateSets![0].OtherLicenceViews![0].SourceLicenceNumber);
        Assert.Equal(2, licenceSets[0].AggregateSets![0].OtherLicenceViews![0].LinkedLicences!.Length);
        Assert.Equal(3, licenceSets[0].AggregateSets![0].OtherLicenceViews![0].Differences.Length);
        Assert.Equal(AggregateDifferenceName.IsOlder, licenceSets[0].AggregateSets![0].OtherLicenceViews![0].Differences[0].Name);
        Assert.Single(licenceSets[0].AggregateSets![0].OtherLicenceViews![0].Differences[0].Details);
        Assert.Equal("The view {0} is older (01/02/2026) then aggregate {1} (01/03/2026)", licenceSets[0].AggregateSets![0].OtherLicenceViews![0].Differences[0].Details[0].Message);
        Assert.Equal(AggregateDifferenceName.LimitHasDifferentValue, licenceSets[0].AggregateSets![0].OtherLicenceViews![0].Differences[1].Name);
        Assert.Single(licenceSets[0].AggregateSets![0].OtherLicenceViews![0].Differences[1].Details);
        Assert.Equal("The limit for PerDay (cubic meters) is 60 in aggregate {0} but 30 in view {1}", licenceSets[0].AggregateSets![0].OtherLicenceViews![0].Differences[1].Details[0].Message);
        Assert.Equal(AggregateDifferenceName.CombinedTotalDifferent, licenceSets[0].AggregateSets![0].OtherLicenceViews![0].Differences[2].Name);
        Assert.Single(licenceSets[0].AggregateSets![0].OtherLicenceViews![0].Differences[2].Details);
        Assert.Equal("The combined total for aggregate {0} is 60, where as the combined total for view {1} is 30", licenceSets[0].AggregateSets![0].OtherLicenceViews![0].Differences[2].Details[0].Message);
        
        Assert.Equal(90, licenceSets[0].AggregateSets![0].OtherLicenceViews![0].PercentageSimilarity);
        Assert.Single(licenceSets[0].AggregateSets![0].OtherLicenceViews![0].Limits);
        Assert.Equal(30, licenceSets[0].AggregateSets![0].OtherLicenceViews![0].Limits[0].Value);
        Assert.Equal("10101002-LV20260101-LL-10101001-10101003-C30", licenceSets[0].AggregateSets![0].OtherLicenceViews![1].Id);
        Assert.Equal("1/01/01/002", licenceSets[0].AggregateSets![0].OtherLicenceViews![1].SourceLicenceNumber);
        Assert.Equal(3, licenceSets[0].AggregateSets![0].OtherLicenceViews![1].Differences.Length);
        Assert.Equal(AggregateDifferenceName.IsOlder, licenceSets[0].AggregateSets![0].OtherLicenceViews![1].Differences[0].Name);
        Assert.Single(licenceSets[0].AggregateSets![0].OtherLicenceViews![1].Differences[0].Details);
        Assert.Equal("The view {0} is older (01/01/2026) then aggregate {1} (01/03/2026)", licenceSets[0].AggregateSets![0].OtherLicenceViews![1].Differences[0].Details[0].Message);
        Assert.Equal(AggregateDifferenceName.LimitHasDifferentValue, licenceSets[0].AggregateSets![0].OtherLicenceViews![1].Differences[1].Name);
        Assert.Single(licenceSets[0].AggregateSets![0].OtherLicenceViews![1].Differences[1].Details);
        Assert.Equal("The limit for PerDay (cubic meters) is 60 in aggregate {0} but 30 in view {1}", licenceSets[0].AggregateSets![0].OtherLicenceViews![1].Differences[1].Details[0].Message);
        Assert.Equal(AggregateDifferenceName.CombinedTotalDifferent, licenceSets[0].AggregateSets![0].OtherLicenceViews![1].Differences[2].Name);
        Assert.Single(licenceSets[0].AggregateSets![0].OtherLicenceViews![1].Differences[2].Details);
        Assert.Equal("The combined total for aggregate {0} is 60, where as the combined total for view {1} is 30", licenceSets[0].AggregateSets![0].OtherLicenceViews![1].Differences[2].Details[0].Message);
        Assert.Equal(90, licenceSets[0].AggregateSets![0].OtherLicenceViews![1].PercentageSimilarity);
        Assert.Equal(2, licenceSets[0].AggregateSets![0].OtherLicenceViews![1].LinkedLicences!.Length);
        Assert.Single(licenceSets[0].AggregateSets![0].OtherLicenceViews![1].Limits);
        Assert.Equal(30, licenceSets[0].AggregateSets![0].OtherLicenceViews![1].Limits[0].Value);
        Assert.Single(licenceSets[0].AggregateSets![0].Limits);
        Assert.Equal(60, licenceSets[0].AggregateSets![0].Limits[0].Value);
    }
    
    [Fact]
    public async Task RealWorldLicenceSet_ThatHasDifferentRNumbers_WithoutLegalText_FirstIsNewest()
    {
        var licence1MatchesResult = GetLicenceMatchesResult(
            "1/25/04/008",
            "The aggregate quantity of water authorised to be abstracted under this licence " +
            "and under licence serial numbers 1/25/04/009, 1/25/05/044, 1/25/04/141, 1/25/04/138, 1/25/04/128, " +
            "1/25/04/124, 1/25/04/125, 1/25/04/118, 1/25/03/031/R02 and 1/25/04/107 shall not exceed " +
            "14,740,000 cubic metres per year.",
            "14740000",
            "cubic meters",
            [
                "1/25/04/009",
                "1/25/05/044",
                "1/25/04/141",
                "1/25/04/138",
                "1/25/04/128",
                "1/25/04/124",
                "1/25/04/125",
                "1/25/04/118",
                "1/25/03/031/R02",
                "1/25/04/107"],
            issueDate: new DateTime(2020, 1, 27));
        
        var licence2MatchesResult = GetLicenceMatchesResult(
            "1/25/05/044",
            "The total annual quantity of water authorised to be abstracted under this licence " +
            "and licence numbers 1/25/04/008, 1/25/04/009, 1/25/05/012, 1/25/04/141, 1/25/04/138, 1/25/04/128, " +
            "1/25/04/124, 1/25/04/125, 1/25/04/118, 1/25/03/031/R01 and 1/25/04/107 shall not exceed " +
            "14,740,000 cubic metres per year.",
            "14,740,000",
            "cubic meters",
            [
                "1/25/04/008",
                "1/25/04/009",
                "1/25/05/012",
                "1/25/04/141",
                "1/25/04/138",
                "1/25/04/128",
                "1/25/04/124",
                "1/25/04/125",
                "1/25/04/118",
                "1/25/03/031/R01",
                "1/25/04/107"],
            issueDate: new DateTime(2015, 4, 1));

        var data = new Dictionary<string, MatchesResult>
        {
            { "1/25/05/044", licence2MatchesResult }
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
        
        Assert.Equal(2, licenceSets.Count);
        
        var licenceSet44 = licenceSets[0];
        const string licenceSetIdFor44 = "LIM12503031R01-12504008-12504009-12504107-12504118-12504124-12504125-12504128-12504138-12504141-12505012-12505044";
        const string aggSetIdFor44 = "12505044-LV20150401-LL-12503031R01-12504008-12504009-12504107-12504118-12504124-12504125-12504128-12504138-12504141-12505012-C14740000";
        
        Assert.Equal(licenceSetIdFor44, licenceSet44.LicenceSetId);
        Assert.Equal(LicenceSetType.LicencesGroupedByAbstractionLimits, licenceSet44.LicenceSetType);
        Assert.Equal(12, licenceSet44.Licences.Length);
        Assert.NotNull(licenceSet44.AggregateSets);
        Assert.Single(licenceSet44.AggregateSets!);
        Assert.Equal(aggSetIdFor44, licenceSet44.AggregateSets![0].Id);
        Assert.Null(licenceSet44.AggregateSets![0].LicenceSetId);
        Assert.NotNull(licenceSet44.AggregateSets![0].IssueDate);
        Assert.Equal(2015, licenceSet44.AggregateSets![0].IssueDate!.Value.Year);
        Assert.False(licenceSet44.AggregateSets![0].ContainsLegalText);

        var licenceSet08 = licenceSets[1];
        const string licenceSetIdFor08 = "LIM12503031R02-12504008-12504009-12504107-12504118-12504124-12504125-12504128-12504138-12504141-12505044";
        const string aggSetIdFor08 = "12504008-LV20200127-LL-12503031R02-12504009-12504107-12504118-12504124-12504125-12504128-12504138-12504141-12505044-C14740000";
        
        Assert.Equal(licenceSetIdFor08, licenceSet08.LicenceSetId);
        Assert.Equal(LicenceSetType.LicencesGroupedByAbstractionLimits, licenceSet08.LicenceSetType);
        Assert.Equal(11, licenceSet08.Licences.Length);
        Assert.NotNull(licenceSet08.AggregateSets);
        Assert.Single(licenceSet08.AggregateSets!);
        Assert.Equal(aggSetIdFor08, licenceSet08.AggregateSets![0].Id);
        Assert.Null(licenceSet08.AggregateSets![0].LicenceSetId);
        Assert.NotNull(licenceSet08.AggregateSets![0].IssueDate);
        Assert.Equal(2020, licenceSet08.AggregateSets![0].IssueDate!.Value.Year);
        Assert.False(licenceSet08.AggregateSets![0].ContainsLegalText);
        
        var licence08 = licenceSet44.Licences[1];
        
        Assert.Equal("1/25/04/008", licence08.LicenceNumber!.Value);
        Assert.Equal("1/25/04/008", licence08.NoneSchemaData["scrapedLicenceNumber"]?.ToString());
        
        Assert.Equal(2, licence08.LicenceSets.Length);
        Assert.Equal(licenceSetIdFor08, licence08.LicenceSets[0].LicenceSetId);
        Assert.Equal(licenceSetIdFor44, licence08.LicenceSets[1].LicenceSetId);
        Assert.NotNull(licence08.AbstractionLimits.Aggregates);
        Assert.Single(licence08.AbstractionLimits.Aggregates);
        Assert.Equal(aggSetIdFor08, licence08.AbstractionLimits.Aggregates[0].Id);
        Assert.Equal(licenceSetIdFor08, licence08.AbstractionLimits.Aggregates[0].LicenceSetId);
        Assert.Equal(licenceSet08.LicenceSetId, licence08.AbstractionLimits.Aggregates[0].LicenceSetId);
        Assert.Equal("1/25/04/008", licence08.AbstractionLimits.Aggregates[0].SourceLicenceNumber);
        Assert.False(licence08.AbstractionLimits.Aggregates![0].ContainsLegalText);
        Assert.NotNull(licence08.AbstractionLimits.Aggregates[0].Discrepancies);
        Assert.Equal(3, licence08.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons.Length);
        Assert.Equal(AggregateDifferenceName.IsNewer, licence08.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Name);
        Assert.Single(licence08.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Details);
        Assert.Equal("The aggregate {0} is newer (27/01/2020) then view {1} (01/04/2015)", licence08.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Details[0].Message);
        Assert.Equal(AggregateDifferenceName.MissingLinkedLicences, licence08.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[1].Name);
        Assert.Single(licence08.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[1].Details);
        Assert.Equal("{0} is missing 2 licences (1/25/05/012, 1/25/03/031/R01) that are in {1}", licence08.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[1].Details[0].Message);
        Assert.Equal("12504008-LV20200127-LL-12503031R02-12504009-12504107-12504118-12504124-12504125-12504128-12504138-12504141-12505044-C14740000", licence08.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[1].Details[0].Arguments[0]);
        Assert.Equal("12505044-LV20150401-LL-12503031R01-12504008-12504009-12504107-12504118-12504124-12504125-12504128-12504138-12504141-12505012-C14740000", licence08.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[1].Details[0].Arguments[1]);
        Assert.Equal(AggregateDifferenceName.AdditionalLinkedLicences, licence08.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[2].Name);
        Assert.Single(licence08.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[2].Details);
        Assert.Equal("The linked licence 1/25/03/031/R02 in aggregate {0} was not contained in view {1}", licence08.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[2].Details[0].Message);
        Assert.Equal(2020, licence08.AbstractionLimits.Aggregates[0].IssueDate!.Value.Year);
        Assert.True(licence08.AbstractionLimits.Aggregates[0].IsAsIssued);
        Assert.Null(licence08.AbstractionLimits.Aggregates[0].IssuedDocumentView);
        
        Assert.Null(licence08.AbstractionLimits.Aggregates[0].IssuedDocumentView);
        Assert.NotNull(licence08.AbstractionLimits.Aggregates[0].OtherLicenceViews);
        Assert.Equal(aggSetIdFor44, licence08.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Id);
        Assert.Equal(AggregateDifferenceName.IsOlder, licence08.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[0].Name);
        
        Assert.Equal(12, licence08.LinkedLicences.Length);
        
        Assert.Equal("1/25/04/009", licence08.LinkedLicences[2].LicenceNumber);
        Assert.Single(licence08.LinkedLicences[2].ContainedIn!);
        Assert.Equal("AbstractionLimits", licence08.LinkedLicences[2].ContainedIn![0].SectionName);
        Assert.Equal("AggregateCondition", licence08.LinkedLicences[2].ContainedIn![0].LinkReason);
        
        Assert.Equal("1/25/05/044", licence08.LinkedLicences[11].LicenceNumber);
        Assert.Equal(2, licence08.LinkedLicences[11].ContainedIn!.Length);
        Assert.Equal("AbstractionLimits", licence08.LinkedLicences[11].ContainedIn![0].SectionName);
        Assert.Equal("AggregateCondition", licence08.LinkedLicences[11].ContainedIn![0].LinkReason);
        
        Assert.Equal("1/25/04/141", licence08.LinkedLicences[9].LicenceNumber);
        Assert.Single(licence08.LinkedLicences[9].ContainedIn!);
        Assert.Equal("AbstractionLimits", licence08.LinkedLicences[9].ContainedIn![0].SectionName);
        Assert.Equal("AggregateCondition", licence08.LinkedLicences[9].ContainedIn![0].LinkReason);
        
        Assert.Equal("1/25/04/138", licence08.LinkedLicences[8].LicenceNumber);
        Assert.Single(licence08.LinkedLicences[8].ContainedIn!);
        Assert.Equal("AbstractionLimits", licence08.LinkedLicences[8].ContainedIn![0].SectionName);
        Assert.Equal("AggregateCondition", licence08.LinkedLicences[8].ContainedIn![0].LinkReason);
        
        Assert.Equal("1/25/04/128", licence08.LinkedLicences[7].LicenceNumber);
        Assert.Single(licence08.LinkedLicences[7].ContainedIn!);
        Assert.Equal("AbstractionLimits", licence08.LinkedLicences[7].ContainedIn![0].SectionName);
        Assert.Equal("AggregateCondition", licence08.LinkedLicences[7].ContainedIn![0].LinkReason);
        
        Assert.Equal("1/25/04/124", licence08.LinkedLicences[5].LicenceNumber);
        Assert.Single(licence08.LinkedLicences[5].ContainedIn!);
        Assert.Equal("AbstractionLimits", licence08.LinkedLicences[5].ContainedIn![0].SectionName);
        Assert.Equal("AggregateCondition", licence08.LinkedLicences[5].ContainedIn![0].LinkReason);
        
        Assert.Equal("1/25/04/125", licence08.LinkedLicences[6].LicenceNumber);
        Assert.Single(licence08.LinkedLicences[6].ContainedIn!);
        Assert.Equal("AbstractionLimits", licence08.LinkedLicences[6].ContainedIn![0].SectionName);
        Assert.Equal("AggregateCondition", licence08.LinkedLicences[6].ContainedIn![0].LinkReason);
        
        Assert.Equal("1/25/04/118", licence08.LinkedLicences[4].LicenceNumber);
        Assert.Single(licence08.LinkedLicences[4].ContainedIn!);
        Assert.Equal("AbstractionLimits", licence08.LinkedLicences[4].ContainedIn![0].SectionName);
        Assert.Equal("AggregateCondition", licence08.LinkedLicences[4].ContainedIn![0].LinkReason);
        
        Assert.Equal("1/25/03/031/R02", licence08.LinkedLicences[1].LicenceNumber);
        Assert.Single(licence08.LinkedLicences[1].ContainedIn!);
        Assert.Equal("AbstractionLimits", licence08.LinkedLicences[1].ContainedIn![0].SectionName);
        Assert.Equal("AggregateCondition", licence08.LinkedLicences[1].ContainedIn![0].LinkReason);
        
        Assert.Equal("1/25/04/107", licence08.LinkedLicences[3].LicenceNumber);
        Assert.Single(licence08.LinkedLicences[3].ContainedIn!);
        Assert.Equal("AbstractionLimits", licence08.LinkedLicences[3].ContainedIn![0].SectionName);
        Assert.Equal("AggregateCondition", licence08.LinkedLicences[3].ContainedIn![0].LinkReason);
        
        Assert.Equal("1/25/03/031/R01", licence08.LinkedLicences[0].LicenceNumber);
        Assert.Single(licence08.LinkedLicences[0].ContainedIn!);
        Assert.Equal("AbstractionLimits", licence08.LinkedLicences[0].ContainedIn![0].SectionName);
        Assert.Equal("ShallNotExceed", licence08.LinkedLicences[0].ContainedIn![0].LinkReason);
        
        Assert.Equal("1/25/05/012", licence08.LinkedLicences[10].LicenceNumber);
        Assert.Single(licence08.LinkedLicences[10].ContainedIn!);
        Assert.Equal("AbstractionLimits", licence08.LinkedLicences[10].ContainedIn![0].SectionName);
        Assert.Equal("ShallNotExceed", licence08.LinkedLicences[10].ContainedIn![0].LinkReason);
        
        var licence44 = licenceSet44.Licences[11];
        Assert.Equal("1/25/05/044", licence44.LicenceNumber!.Value);
        
        Assert.Equal(2, licence44.LicenceSets.Length);
        Assert.Equal(licenceSetIdFor08, licence44.LicenceSets[0].LicenceSetId);        
        Assert.Equal(licenceSetIdFor44, licence44.LicenceSets[1].LicenceSetId);
        Assert.NotNull(licence44.AbstractionLimits.Aggregates);
        Assert.Single(licence44.AbstractionLimits.Aggregates);
        Assert.Equal(aggSetIdFor44, licence44.AbstractionLimits.Aggregates[0].Id);
        Assert.Equal(licenceSetIdFor44, licence44.AbstractionLimits.Aggregates[0].LicenceSetId);
        Assert.Equal("1/25/05/044", licence44.AbstractionLimits.Aggregates[0].SourceLicenceNumber);
        Assert.Equal(2015, licence44.AbstractionLimits.Aggregates[0].IssueDate!.Value.Year);
        Assert.False(licence44.AbstractionLimits.Aggregates![0].ContainsLegalText);
        Assert.True(licence44.AbstractionLimits.Aggregates[0].IsAsIssued);
        Assert.Null(licence44.AbstractionLimits.Aggregates[0].IssuedDocumentView);
        Assert.NotNull(licence44.AbstractionLimits.Aggregates[0].OtherLicenceViews);
        Assert.Single(licence44.AbstractionLimits.Aggregates[0].OtherLicenceViews!);
        
        Assert.Equal(aggSetIdFor08, licence44.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Id);
        Assert.Equal(licenceSetIdFor08, licence44.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].LicenceSetId);
        Assert.Equal("1/25/04/008", licence44.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].SourceLicenceNumber);
        Assert.Equal(2020, licence44.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].IssueDate!.Value.Year);
        Assert.False(licence44.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].ContainsLegalText);
        Assert.Null(licence44.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].IsAsIssued);
        Assert.Null(licence44.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].IssuedDocumentView);
        Assert.Null(licence44.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].OtherLicenceViews);
        Assert.Equal(AggregateDifferenceName.IsNewer, licence44.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[0].Name);
        Assert.Equal(
            [AggregateDifferenceName.IsOlder, AggregateDifferenceName.AdditionalLinkedLicences, AggregateDifferenceName.MissingLinkedLicences],
            licence44.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons.Select(r => r.Name));
    }
    
    [Fact]
    public async Task RealWorldLicenceSet_ThatHasDifferentRNumbers_WithLegalText_FirstIsNewest()
    {
        var licence1MatchesResult = GetLicenceMatchesResult(
            "1/25/04/008",
            "The aggregate quantity of water authorised to be abstracted under this licence " +
            "and under licence serial numbers 1/25/04/009, 1/25/05/044, 1/25/04/141, 1/25/04/138, 1/25/04/128, " +
            "1/25/04/124, 1/25/04/125, 1/25/04/118, 1/25/03/031/R02 and 1/25/04/107 shall not exceed " +
            "14,740,000 cubic metres per year.",
            "14740000",
            "cubic meters",
            [
                "1/25/04/009",
                "1/25/05/044",
                "1/25/04/141",
                "1/25/04/138",
                "1/25/04/128",
                "1/25/04/124",
                "1/25/04/125",
                "1/25/04/118",
                "1/25/03/031/R02",
                "1/25/04/107"],
            issueDate: new DateTime(2020, 1, 27),
            containsLegalText: true);
        
        var licence2MatchesResult = GetLicenceMatchesResult(
            "1/25/05/044",
            "The total annual quantity of water authorised to be abstracted under this licence " +
            "and licence numbers 1/25/04/008, 1/25/04/009, 1/25/05/012, 1/25/04/141, 1/25/04/138, 1/25/04/128, " +
            "1/25/04/124, 1/25/04/125, 1/25/04/118, 1/25/03/031/R01 and 1/25/04/107 shall not exceed " +
            "14,740,000 cubic metres per year.",
            "14,740,000",
            "cubic meters",
            [
                "1/25/04/008",
                "1/25/04/009",
                "1/25/05/012",
                "1/25/04/141",
                "1/25/04/138",
                "1/25/04/128",
                "1/25/04/124",
                "1/25/04/125",
                "1/25/04/118",
                "1/25/03/031/R01",
                "1/25/04/107"],
            issueDate: new DateTime(2015, 4, 1),
            containsLegalText: true);

        var data = new Dictionary<string, MatchesResult>
        {
            { "1/25/05/044", licence2MatchesResult }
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

        const string licenceSetId = "LIM12503031R01-12503031R02-12504008-12504009-12504107-12504118-12504124-12504125-12504128-12504138-12504141-12505012-12505044";
        const string aggSetId = "12504008-LV20200127-LL-12503031R02-12504009-12504107-12504118-12504124-12504125-12504128-12504138-12504141-12505044-C14740000";
        
        Assert.Single(licenceSets);
        Assert.Equal(licenceSetId, licenceSets[0].LicenceSetId);
        Assert.Equal(LicenceSetType.LicencesGroupedByAbstractionLimits, licenceSets[0].LicenceSetType);
        Assert.Equal(13, licenceSets[0].Licences.Length);
        Assert.NotNull(licenceSets[0].AggregateSets);
        Assert.Single(licenceSets[0].AggregateSets!);
        Assert.Equal(aggSetId, licenceSets[0].AggregateSets![0].Id);
        Assert.Null(licenceSets[0].AggregateSets![0].LicenceSetId);
        Assert.NotNull(licenceSets[0].AggregateSets![0].IssueDate);
        Assert.Equal(2020, licenceSets[0].AggregateSets![0].IssueDate!.Value.Year);
        Assert.True(licenceSets[0].AggregateSets![0].ContainsLegalText);

        var licenceGroup1 = licenceSets[0];
        var licence1 = licenceGroup1.Licences[2];
        
        Assert.Equal("1/25/04/008", licence1.LicenceNumber!.Value);
        Assert.Equal("1/25/04/008", licence1.NoneSchemaData["scrapedLicenceNumber"]?.ToString());
        
        Assert.Single(licence1.LicenceSets);
        Assert.Equal(licenceSetId, licence1.LicenceSets[0].LicenceSetId);
        Assert.NotNull(licence1.AbstractionLimits.Aggregates);
        Assert.Single(licence1.AbstractionLimits.Aggregates);
        Assert.Equal(aggSetId, licence1.AbstractionLimits.Aggregates[0].Id);
        Assert.Equal(licenceSetId, licence1.AbstractionLimits.Aggregates[0].LicenceSetId);
        Assert.Equal(licenceGroup1.LicenceSetId, licence1.AbstractionLimits.Aggregates[0].LicenceSetId);
        Assert.Equal("1/25/04/008", licence1.AbstractionLimits.Aggregates[0].SourceLicenceNumber);
        Assert.True(licence1.AbstractionLimits.Aggregates![0].ContainsLegalText);
        Assert.NotNull(licence1.AbstractionLimits.Aggregates[0].Discrepancies);
        Assert.Equal(3, licence1.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons.Length);
        Assert.Equal(AggregateDifferenceName.IsNewer, licence1.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Name);
        Assert.Single(licence1.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Details);
        Assert.Equal("The aggregate {0} is newer (27/01/2020) then view {1} (01/04/2015)", licence1.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Details[0].Message);
        Assert.Equal(AggregateDifferenceName.MissingLinkedLicences, licence1.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[1].Name);
        Assert.Single(licence1.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[1].Details);
        Assert.Equal("{0} is missing 2 licences (1/25/05/012, 1/25/03/031/R01) that are in {1}", licence1.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[1].Details[0].Message);
        Assert.Equal("12504008-LV20200127-LL-12503031R02-12504009-12504107-12504118-12504124-12504125-12504128-12504138-12504141-12505044-C14740000", licence1.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[1].Details[0].Arguments[0]);
        Assert.Equal("12505044-LV20150401-LL-12503031R01-12504008-12504009-12504107-12504118-12504124-12504125-12504128-12504138-12504141-12505012-C14740000", licence1.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[1].Details[0].Arguments[1]);
        Assert.Equal(AggregateDifferenceName.AdditionalLinkedLicences, licence1.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[2].Name);
        Assert.Single(licence1.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[2].Details);
        Assert.Equal("The linked licence 1/25/03/031/R02 in aggregate {0} was not contained in view {1}", licence1.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[2].Details[0].Message);
        Assert.Equal(2020, licence1.AbstractionLimits.Aggregates[0].IssueDate!.Value.Year);
        Assert.True(licence1.AbstractionLimits.Aggregates[0].IsAsIssued);
        Assert.Null(licence1.AbstractionLimits.Aggregates[0].IssuedDocumentView);
        
        Assert.Null(licence1.AbstractionLimits.Aggregates[0].IssuedDocumentView);
        Assert.NotNull(licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews);
        Assert.Equal("12505044-LV20150401-LL-12503031R01-12504008-12504009-12504107-12504118-12504124-12504125-12504128-12504138-12504141-12505012-C14740000", licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Id);
        Assert.Equal(
            [AggregateDifferenceName.IsOlder, AggregateDifferenceName.AdditionalLinkedLicences, AggregateDifferenceName.MissingLinkedLicences],
            licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences.Select(d => d.Name));

        Assert.Equal(12, licence1.LinkedLicences.Length);
        
        Assert.Equal("1/25/04/009", licence1.LinkedLicences[2].LicenceNumber);
        Assert.Single(licence1.LinkedLicences[2].ContainedIn!);
        Assert.Equal("AbstractionLimits", licence1.LinkedLicences[2].ContainedIn![0].SectionName);
        Assert.Equal("AggregateCondition", licence1.LinkedLicences[2].ContainedIn![0].LinkReason);
        
        Assert.Equal("1/25/05/044", licence1.LinkedLicences[11].LicenceNumber);
        Assert.Equal(2, licence1.LinkedLicences[11].ContainedIn!.Length);
        Assert.Equal("AbstractionLimits", licence1.LinkedLicences[11].ContainedIn![0].SectionName);
        Assert.Equal("AggregateCondition", licence1.LinkedLicences[11].ContainedIn![0].LinkReason);
        
        Assert.Equal("1/25/04/141", licence1.LinkedLicences[9].LicenceNumber);
        Assert.Single(licence1.LinkedLicences[9].ContainedIn!);
        Assert.Equal("AbstractionLimits", licence1.LinkedLicences[9].ContainedIn![0].SectionName);
        Assert.Equal("AggregateCondition", licence1.LinkedLicences[9].ContainedIn![0].LinkReason);
        
        Assert.Equal("1/25/04/138", licence1.LinkedLicences[8].LicenceNumber);
        Assert.Single(licence1.LinkedLicences[8].ContainedIn!);
        Assert.Equal("AbstractionLimits", licence1.LinkedLicences[8].ContainedIn![0].SectionName);
        Assert.Equal("AggregateCondition", licence1.LinkedLicences[8].ContainedIn![0].LinkReason);
        
        Assert.Equal("1/25/04/128", licence1.LinkedLicences[7].LicenceNumber);
        Assert.Single(licence1.LinkedLicences[7].ContainedIn!);
        Assert.Equal("AbstractionLimits", licence1.LinkedLicences[7].ContainedIn![0].SectionName);
        Assert.Equal("AggregateCondition", licence1.LinkedLicences[7].ContainedIn![0].LinkReason);
        
        Assert.Equal("1/25/04/124", licence1.LinkedLicences[5].LicenceNumber);
        Assert.Single(licence1.LinkedLicences[5].ContainedIn!);
        Assert.Equal("AbstractionLimits", licence1.LinkedLicences[5].ContainedIn![0].SectionName);
        Assert.Equal("AggregateCondition", licence1.LinkedLicences[5].ContainedIn![0].LinkReason);
        
        Assert.Equal("1/25/04/125", licence1.LinkedLicences[6].LicenceNumber);
        Assert.Single(licence1.LinkedLicences[6].ContainedIn!);
        Assert.Equal("AbstractionLimits", licence1.LinkedLicences[6].ContainedIn![0].SectionName);
        Assert.Equal("AggregateCondition", licence1.LinkedLicences[6].ContainedIn![0].LinkReason);
        
        Assert.Equal("1/25/04/118", licence1.LinkedLicences[4].LicenceNumber);
        Assert.Single(licence1.LinkedLicences[4].ContainedIn!);
        Assert.Equal("AbstractionLimits", licence1.LinkedLicences[4].ContainedIn![0].SectionName);
        Assert.Equal("AggregateCondition", licence1.LinkedLicences[4].ContainedIn![0].LinkReason);
        
        Assert.Equal("1/25/03/031/R02", licence1.LinkedLicences[1].LicenceNumber);
        Assert.Single(licence1.LinkedLicences[1].ContainedIn!);
        Assert.Equal("AbstractionLimits", licence1.LinkedLicences[1].ContainedIn![0].SectionName);
        Assert.Equal("AggregateCondition", licence1.LinkedLicences[1].ContainedIn![0].LinkReason);
        
        Assert.Equal("1/25/04/107", licence1.LinkedLicences[3].LicenceNumber);
        Assert.Single(licence1.LinkedLicences[3].ContainedIn!);
        Assert.Equal("AbstractionLimits", licence1.LinkedLicences[3].ContainedIn![0].SectionName);
        Assert.Equal("AggregateCondition", licence1.LinkedLicences[3].ContainedIn![0].LinkReason);
        
        Assert.Equal("1/25/03/031/R01", licence1.LinkedLicences[0].LicenceNumber);
        Assert.Single(licence1.LinkedLicences[0].ContainedIn!);
        Assert.Equal("AbstractionLimits", licence1.LinkedLicences[0].ContainedIn![0].SectionName);
        Assert.Equal("ShallNotExceed", licence1.LinkedLicences[0].ContainedIn![0].LinkReason);
        
        Assert.Equal("1/25/05/012", licence1.LinkedLicences[10].LicenceNumber);
        Assert.Single(licence1.LinkedLicences[10].ContainedIn!);
        Assert.Equal("AbstractionLimits", licence1.LinkedLicences[10].ContainedIn![0].SectionName);
        Assert.Equal("ShallNotExceed", licence1.LinkedLicences[10].ContainedIn![0].LinkReason);
        
        var licence2 = licenceGroup1.Licences[12];
        Assert.Equal("1/25/05/044", licence2.LicenceNumber!.Value);
        
        Assert.Single(licence2.LicenceSets);
        Assert.Equal(licenceSetId, licence2.LicenceSets[0].LicenceSetId);
        Assert.NotNull(licence2.AbstractionLimits.Aggregates);
        Assert.Single(licence2.AbstractionLimits.Aggregates);
        Assert.Equal(aggSetId, licence2.AbstractionLimits.Aggregates[0].Id);
        Assert.Equal(licenceSetId, licence2.AbstractionLimits.Aggregates[0].LicenceSetId);
        Assert.Equal("1/25/04/008", licence2.AbstractionLimits.Aggregates[0].SourceLicenceNumber);
        Assert.Equal(2020, licence2.AbstractionLimits.Aggregates[0].IssueDate!.Value.Year);
        Assert.True(licence2.AbstractionLimits.Aggregates![0].ContainsLegalText);
        Assert.False(licence2.AbstractionLimits.Aggregates[0].IsAsIssued);
        Assert.NotNull(licence2.AbstractionLimits.Aggregates[0].IssuedDocumentView);
        Assert.Equal("12505044-LV20150401-LL-12503031R01-12504008-12504009-12504107-12504118-12504124-12504125-12504128-12504138-12504141-12505012-C14740000", licence2.AbstractionLimits.Aggregates[0].IssuedDocumentView!.Id);
        Assert.Equal("1/25/05/044", licence2.AbstractionLimits.Aggregates[0].IssuedDocumentView!.SourceLicenceNumber);
        Assert.Equal(2015, licence2.AbstractionLimits.Aggregates[0].IssuedDocumentView!.IssueDate!.Value.Year);
        Assert.Null(licence2.AbstractionLimits.Aggregates[0].IssuedDocumentView!.IsAsIssued);
        Assert.Null(licence2.AbstractionLimits.Aggregates[0].IssuedDocumentView!.IssuedDocumentView);
        Assert.Equal(
            [AggregateDifferenceName.IsOlder, AggregateDifferenceName.AdditionalLinkedLicences, AggregateDifferenceName.MissingLinkedLicences],
            licence2.AbstractionLimits.Aggregates[0].IssuedDocumentView!.Differences.Select(d => d.Name));
        Assert.Equal(
            [AggregateDifferenceName.IsNewer, AggregateDifferenceName.MissingLinkedLicences, AggregateDifferenceName.AdditionalLinkedLicences],
            licence2.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons.Select(r => r.Name));
        Assert.Null(licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews);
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
        
        var licence1 = licenceSets[0].Licences[0];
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
        Assert.Single(licence1.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons);
        Assert.Equal(AggregateDifferenceName.AdditionalLinkedLicences, licence1.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Name);
        Assert.Equal(2, licence1.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Details.Length);
        Assert.Equal("There is 1 more licence (1/01/01/004) in aggregate {0} than in view {1}", licence1.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Details[0].Message);
        Assert.Equal("There is 1 more licence (1/01/01/004) in aggregate {0} than in view {1}", licence1.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Details[1].Message);

        Assert.False(licence1.AbstractionLimits.Aggregates[0].IsAsIssued);
        Assert.NotNull(licence1.AbstractionLimits.Aggregates[0].IssuedDocumentView);
        Assert.Equal("10101001-LVUNKNOWN-LL-10101002-10101003-C30", licence1.AbstractionLimits.Aggregates[0].IssuedDocumentView!.Id);
        Assert.Single(licence1.AbstractionLimits.Aggregates[0].IssuedDocumentView!.Differences);
        Assert.Equal(AggregateDifferenceName.MissingLinkedLicences, licence1.AbstractionLimits.Aggregates[0].IssuedDocumentView!.Differences[0].Name); 
        Assert.Single(licence1.AbstractionLimits.Aggregates[0].IssuedDocumentView!.Differences[0].Details);
        Assert.Equal("There is 1 more licence (1/01/01/004) in aggregate {0} than in view {1}", licence1.AbstractionLimits.Aggregates[0].IssuedDocumentView!.Differences[0].Details[0].Message);
        Assert.Equal(95, licence1.AbstractionLimits.Aggregates[0].IssuedDocumentView!.PercentageSimilarity);
        Assert.NotNull(licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews);
        Assert.Single(licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews!);
        Assert.Equal("10101002-LVUNKNOWN-LL-10101001-10101003-C30", licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Id);
        Assert.Null(licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].IsAsIssued);
        Assert.Null(licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].IssuedDocumentView);
        Assert.Single(licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences);
        Assert.Equal(AggregateDifferenceName.MissingLinkedLicences, licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[0].Name); 
        Assert.Single(licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[0].Details);
        Assert.Equal("There is 1 more licence (1/01/01/004) in aggregate {0} than in view {1}", licence1.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[0].Details[0].Message);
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
        
        var licence2 = licenceSets[0].Licences[1];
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
        Assert.Equal(AggregateDifferenceName.AdditionalLinkedLicences, licence2.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Name);
        Assert.Equal(2, licence2.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Details.Length);
        Assert.Equal("There is 1 more licence (1/01/01/004) in aggregate {0} than in view {1}", licence2.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Details[0].Message);
        Assert.Equal("There is 1 more licence (1/01/01/004) in aggregate {0} than in view {1}", licence2.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Details[1].Message);
        Assert.False(licence2.AbstractionLimits.Aggregates[0].IsAsIssued);
        Assert.NotNull(licence2.AbstractionLimits.Aggregates[0].IssuedDocumentView);
        Assert.Equal("10101002-LVUNKNOWN-LL-10101001-10101003-C30", licence2.AbstractionLimits.Aggregates[0].IssuedDocumentView!.Id);
        Assert.Equal(AggregateDifferenceName.MissingLinkedLicences, licence2.AbstractionLimits.Aggregates[0].IssuedDocumentView!.Differences[0].Name);
        Assert.Single(licence2.AbstractionLimits.Aggregates[0].IssuedDocumentView!.Differences[0].Details);
        Assert.Equal("There is 1 more licence (1/01/01/004) in aggregate {0} than in view {1}", licence2.AbstractionLimits.Aggregates[0].IssuedDocumentView!.Differences[0].Details[0].Message);
        Assert.NotNull(licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews);
        Assert.Single(licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews!);
        Assert.Equal("10101001-LVUNKNOWN-LL-10101002-10101003-C30", licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Id);
        Assert.Single(licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences);
        Assert.Equal(AggregateDifferenceName.MissingLinkedLicences, licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[0].Name);
        Assert.Single(licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[0].Details);
        Assert.Equal("There is 1 more licence (1/01/01/004) in aggregate {0} than in view {1}", licence2.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[0].Details[0].Message);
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
        
        var licence3 = licenceSets[0].Licences[2];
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
        Assert.Single(licence3.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons);
        Assert.Equal(AggregateDifferenceName.AdditionalLinkedLicences, licence3.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Name);
        Assert.Equal(2, licence3.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Details.Length);
        Assert.Equal("There is 1 more licence (1/01/01/004) in aggregate {0} than in view {1}", licence3.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Details[0].Message);
        Assert.Equal("There is 1 more licence (1/01/01/004) in aggregate {0} than in view {1}", licence3.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Details[1].Message);        
        Assert.NotNull(licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews);
        Assert.Equal(2, licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews!.Length);
        Assert.Equal("10101001-LVUNKNOWN-LL-10101002-10101003-C30", licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Id);
        Assert.Single(licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences);
        Assert.Equal(AggregateDifferenceName.MissingLinkedLicences, licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[0].Name);
        Assert.Single(licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[0].Details);
        Assert.Equal("There is 1 more licence (1/01/01/004) in aggregate {0} than in view {1}", licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].Differences[0].Details[0].Message);
        Assert.Equal(95, licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![0].PercentageSimilarity);
        Assert.Equal("10101002-LVUNKNOWN-LL-10101001-10101003-C30", licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].Id);
        Assert.Single(licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].Differences);
        Assert.Equal(AggregateDifferenceName.MissingLinkedLicences, licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].Differences[0].Name);
        Assert.Single(licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].Differences[0].Details);
        Assert.Equal("There is 1 more licence (1/01/01/004) in aggregate {0} than in view {1}", licence3.AbstractionLimits.Aggregates[0].OtherLicenceViews![1].Differences[0].Details[0].Message);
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
        Assert.Single(licenceSets[0].AggregateSets![0].Discrepancies!.Reasons);
        Assert.Equal(AggregateDifferenceName.AdditionalLinkedLicences, licenceSets[0].AggregateSets![0].Discrepancies!.Reasons[0].Name);
        Assert.Equal(2, licenceSets[0].AggregateSets![0].Discrepancies!.Reasons[0].Details.Length);
        Assert.Equal("There is 1 more licence (1/01/01/004) in aggregate {0} than in view {1}", licenceSets[0].AggregateSets![0].Discrepancies!.Reasons[0].Details[0].Message);
        Assert.Equal("There is 1 more licence (1/01/01/004) in aggregate {0} than in view {1}", licenceSets[0].AggregateSets![0].Discrepancies!.Reasons[0].Details[1].Message);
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
        Assert.Single(licenceSets[0].AggregateSets![0].OtherLicenceViews![0].Differences[0].Details);
        Assert.Equal("There is 1 more licence (1/01/01/004) in aggregate {0} than in view {1}", licenceSets[0].AggregateSets![0].OtherLicenceViews![0].Differences[0].Details[0].Message);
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
        Assert.Single(licence1.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons);
        Assert.Equal(AggregateDifferenceName.AdditionalLinkedLicences, licence1.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Name);
        Assert.Equal(3, licence1.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Details.Length);
        Assert.Equal("There are 2 more licences (1/01/01/005, 1/01/01/004) in aggregate {0} than in view {1}", licence1.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Details[0].Message);
        Assert.Equal("There are 2 more licences (1/01/01/005, 1/01/01/004) in aggregate {0} than in view {1}", licence1.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Details[1].Message);
        Assert.Equal("There is 1 more licence (1/01/01/005) in aggregate {0} than in view {1}", licence1.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Details[2].Message);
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
        
        var licence2 = licenceSets[0].Licences[1];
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
        Assert.Equal(1, licence2.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons.Length);
        Assert.Equal(AggregateDifferenceName.AdditionalLinkedLicences, licence2.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Name);
        Assert.Equal(3, licence2.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Details.Length);
        Assert.Equal("There are 2 more licences (1/01/01/005, 1/01/01/004) in aggregate {0} than in view {1}", licence2.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Details[0].Message);
        Assert.Equal("There are 2 more licences (1/01/01/005, 1/01/01/004) in aggregate {0} than in view {1}", licence2.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Details[1].Message);
        Assert.Equal("There is 1 more licence (1/01/01/005) in aggregate {0} than in view {1}", licence2.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Details[2].Message);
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
        
        var licence3 = licenceSets[0].Licences[2];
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
        Assert.Single(licence3.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons);
        Assert.Equal(AggregateDifferenceName.AdditionalLinkedLicences, licence3.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Name);
        Assert.Equal(3, licence3.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Details.Length);
        Assert.Equal("There are 2 more licences (1/01/01/005, 1/01/01/004) in aggregate {0} than in view {1}", licence3.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Details[0].Message);
        Assert.Equal("There are 2 more licences (1/01/01/005, 1/01/01/004) in aggregate {0} than in view {1}", licence3.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Details[1].Message);
        Assert.Equal("There is 1 more licence (1/01/01/005) in aggregate {0} than in view {1}", licence3.AbstractionLimits.Aggregates[0].Discrepancies!.Reasons[0].Details[2].Message);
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
        Assert.Equal(1, licenceSets[0].AggregateSets![0].Discrepancies!.Reasons.Length);
        Assert.Equal(AggregateDifferenceName.AdditionalLinkedLicences, licenceSets[0].AggregateSets![0].Discrepancies!.Reasons[0].Name);
        Assert.Equal(3, licenceSets[0].AggregateSets![0].Discrepancies!.Reasons[0].Details.Length);
        Assert.Equal("There are 2 more licences (1/01/01/005, 1/01/01/004) in aggregate {0} than in view {1}", licenceSets[0].AggregateSets![0].Discrepancies!.Reasons[0].Details[0].Message);
        Assert.Equal("There are 2 more licences (1/01/01/005, 1/01/01/004) in aggregate {0} than in view {1}", licenceSets[0].AggregateSets![0].Discrepancies!.Reasons[0].Details[1].Message);
        Assert.Equal("There is 1 more licence (1/01/01/005) in aggregate {0} than in view {1}", licenceSets[0].AggregateSets![0].Discrepancies!.Reasons[0].Details[2].Message);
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
        Assert.False(licence1.AbstractionLimits.Aggregates[1].IsAsIssued);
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
        Assert.Equal("LIM10101001-10101004-10101005", licenceSets2[1].LicenceSetId);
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
        
        var licence4 = allLicenceSets[1].Licences[1];
        Assert.Equal("1/01/01/004", licence4.LicenceNumber!.Value);
        Assert.NotNull(licence4.AbstractionLimits.Aggregates);
        Assert.Single(licence4.AbstractionLimits.Aggregates);
        Assert.NotNull(licence4.AbstractionLimits.Aggregates[0]);
        Assert.Equal("10101004-LVUNKNOWN-LL-10101001-10101005-C60", licence4.AbstractionLimits.Aggregates[0].Id);
        Assert.True(licence4.AbstractionLimits.Aggregates[0].IsAsIssued);
        Assert.Null(licence4.AbstractionLimits.Aggregates[0].IssuedDocumentView);
        Assert.Null(licence4.AbstractionLimits.Aggregates[0].Discrepancies);
        
        var licence5 = allLicenceSets[1].Licences[0];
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