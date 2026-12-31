using System.Reflection;
using System.Text.RegularExpressions;
using WALE.ProcessFile.Core.Models;
using WRADI.Core.AbstractionLicence.Models.ProcessRunLicenceDisplay;
using WRADI.Database.PostgreSQL.AbstractionLicence.Services;

namespace WRADI.Services.AbstractionLicence.Tests.UnitTests;

public class LicenceListItemQueryTests
{
    /// search_text is only ever a predicate, nothing writes licence_list_item.source_data, and
    /// Queue, DocumentCount and RunCount are derived by the estate query, not stored.
    private static readonly string[] DeliberatelyNotSelected =
    [
        "SearchText",
        "SourceData",
        "Queue",
        "DocumentCount",
        "RunCount"
    ];

    /// A column missing from the SELECT leaves its property at the default - Dapper does not fail.
    [Fact]
    public void WhenSelectingLicenceListItems_ThenEveryMappedPropertyHasAColumn()
    {
        var aliases = Regex
            .Matches(
                PostgresAbstractionLicenceReadService.LicenceListItemColumns,
                @"\bAS\s+(\w+)",
                RegexOptions.IgnoreCase)
            .Select(match => match.Groups[1].Value)
            .OrderBy(alias => alias)
            .ToArray();

        var expected = typeof(LicenceListItem)
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Select(property => property.Name)
            .Except(DeliberatelyNotSelected)
            .OrderBy(name => name)
            .ToArray();

        Assert.Equal(expected, aliases);
    }

    [Fact]
    public void WhenCountingAndSelectingTheSameQuery_ThenTheCountAppliesEveryFilterThePageDoes()
    {
        var query = new ProcessRunQuery
        {
            SearchTerm = "9/40",
            Issuer = "Environment Agency",
            OcrScan = true,
            MeansFound = false,
            IsLicenceNumberFlagged = true,
            IsIssueDateFlagged = true,
            LimitsEmpty = true,
            PointsEmpty = true,
            PurposesEmpty = true,
            IssueYear = 1965,
            AggregatesFilter = "true_false",
            ShortLicenceSetId = "GR-GR-G",
            LinkedLicencesType = "NaldOnly",
            VerificationType = "NoVerifications",
            LicenceNumbers = ["01/117"],
            ScrapeStatus = "NotScraped"
        };

        var page = PostgresAbstractionLicenceReadService.BuildLicenceListItemPageQuery(
            175,
            query);

        var count = PostgresAbstractionLicenceReadService.BuildLicenceListItemCountQuery(
            175,
            query);

        var pageAsCount = page.Sql.Replace(
            PostgresAbstractionLicenceReadService.LicenceListItemColumns,
            "COUNT(*)");

        Assert.StartsWith(count.Sql, pageAsCount, StringComparison.Ordinal);

        var orderingAndPaging = pageAsCount[count.Sql.Length..];

        Assert.DoesNotMatch(@"(?i)\b(and|where)\b", orderingAndPaging);

        Assert.Empty(
            count.Parameters.ParameterNames.Except(page.Parameters.ParameterNames));
    }

    /// Runs the pattern here rather than in the database, so its one POSIX class is swapped for
    /// the .NET spelling.
    [Theory]
    [InlineData("1/21/00/001", "1/21/00/001", true)]
    [InlineData("12100001", "1/21/00/001", true)]
    [InlineData("121/00/001", "1/21/00/001", true)]
    [InlineData("1/2100/001", "1/21/00/001", true)]
    [InlineData("1/21/00001", "1/21/00/001", true)]
    [InlineData("1-2100-001", "1/21/00/001", true)]
    [InlineData(" 1 2100 001. ", "1/21/00/001", true)]
    [InlineData("ne027/0024094", "NE/027/0024/094", true)]
    [InlineData("090G", "2/27/10/090(G)", true)]
    [InlineData("2100/001", "9/99 1/21/00/001", true)]
    [InlineData("12/100/001", "1/21/00/001", false)]
    [InlineData("1/210/0001", "1/21/00/001", false)]
    [InlineData("/R01", "1/21/00/R01", true)]
    [InlineData("/R01", "1/21/00R01", false)]
    [InlineData("0011/22", "1/21/00/001 1/22/03/007", false)]
    [InlineData("001122", "1/21/00/001 1/22/03/007", false)]
    public void WhenSearching_ThenSeparatorsCanBeLeftOutButNotMisplaced(
        string searchTerm,
        string searchText,
        bool expected)
    {
        var page = PostgresAbstractionLicenceReadService.BuildLicenceListItemPageQuery(
            175,
            new ProcessRunQuery { SearchTerm = searchTerm });

        Assert.Contains("AND search_text ~* @SearchPattern", page.Sql);

        var pattern = page.Parameters
            .Get<string>("SearchPattern")
            .Replace("[:alnum:]", @"\p{L}\p{Nd}");

        Assert.Equal(expected, Regex.IsMatch(searchText, pattern, RegexOptions.IgnoreCase));
    }

    [Fact]
    public void WhenSearching_ThenAnExactNumberIsRankedFirstHoweverItsSeparatorsAreTyped()
    {
        var page = PostgresAbstractionLicenceReadService.BuildLicenceListItemPageQuery(
            175,
            new ProcessRunQuery { SearchTerm = "1/2100/001" });

        Assert.Contains("lower(regexp_replace(search_text, '[^[:alnum:] ]', '', 'g'))", page.Sql);
        Assert.Equal("12100001", page.Parameters.Get<string>("SearchTerm"));
    }

    [Fact]
    public void WhenListingARun_ThenNotScrapedLicencesAreListedWithoutHavingToBeLive()
    {
        var page = PostgresAbstractionLicenceReadService.BuildLicenceListItemPageQuery(
            175,
            new ProcessRunQuery());

        Assert.Matches(
            @"scrape_status = 'Ok' AND licence_list_item\.status = 'Live'\)\s+OR \(\s+licence_list_item\.scrape_status IN \('NotScraped'\)",
            page.Sql);

        Assert.DoesNotContain("@ScrapeStatus", page.Sql);
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("Ok", false)]
    [InlineData("NotScraped", false)]
    [InlineData("NotFound", true)]
    [InlineData("All", true)]
    public void WhenListingARun_ThenNotFoundLicencesAreOnlyListedWhenAskedFor(string? scrapeStatus, bool expected)
    {
        var page = PostgresAbstractionLicenceReadService.BuildLicenceListItemPageQuery(
            175,
            new ProcessRunQuery { ScrapeStatus = scrapeStatus });

        Assert.Equal(expected, page.Sql.Contains("'NotFound'"));
    }

    [Fact]
    public void WhenListingAllOfARun_ThenNoSingleScrapeStatusIsFilteredOn()
    {
        var page = PostgresAbstractionLicenceReadService.BuildLicenceListItemPageQuery(
            175,
            new ProcessRunQuery { ScrapeStatus = ProcessRunQuery.AllScrapeStatuses });

        Assert.Contains("scrape_status IN ('NotScraped', 'NotFound')", page.Sql);
        Assert.DoesNotContain("@ScrapeStatus", page.Sql);
    }

    [Theory]
    [InlineData(true, "ASC NULLS FIRST")]
    [InlineData(false, "DESC NULLS LAST")]
    public void WhenSortingByVerified_ThenOrdersByLatestNonDeletedVerificationWithUnverifiedAsOldest(
        bool sortAscending,
        string expectedDirection)
    {
        var query = new ProcessRunQuery
        {
            SortField = "latestLicenceSectionVerifications",
            SortAscending = sortAscending
        };

        var page = PostgresAbstractionLicenceReadService.BuildLicenceListItemPageQuery(
            175,
            query);

        var ordering = page.Sql[page.Sql.IndexOf("ORDER BY", StringComparison.Ordinal)..];

        Assert.Contains("max(v.created_date_time_utc)", ordering);
        Assert.Contains("v.deleted_date_time_utc IS NULL", ordering);
        Assert.Contains("v.process_run_id <= licence_list_item.process_run_id", ordering);
        Assert.Contains($") {expectedDirection},", ordering);
    }
}
