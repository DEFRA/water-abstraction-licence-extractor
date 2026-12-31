using WALE.ProcessFile.Core.Enums;
using WALE.ProcessFile.Core.Models;
using WRADI.Core.AbstractionLicence.Enums;
using WRADI.Core.AbstractionLicence.Models;
using WRADI.Core.AbstractionLicence.Models.ProcessRunLicenceDisplay.DTOs;
using WRADI.Database.PostgreSQL.AbstractionLicence.Services;
using WRADI.DocumentType.AbstractionLicence.Helpers;

namespace WRADI.Services.AbstractionLicence.Tests.UnitTests;

public class NotScrapedListDataTests
{
    /// The shape a second-level linked licence is stored in: no filename, usually no file id.
    [Theory]
    [InlineData(ScrapeStatus.NotScraped)]
    [InlineData(ScrapeStatus.NotFound)]
    public void WhenALicenceWasNotReadAndHasNoDocument_ThenItIsStillListed(ScrapeStatus status)
    {
        var licence = new Licence
        {
            Status = status,
            LicenceNumber = new ValueWithConfidence<string> { Value = "01/001" },
            NaldStatus = NaldLicenceStatus.Revoked
        };

        var row = Assert.Single(
            JsOutputHelper.ToListData([JsOutputHelper.ToOutputLine(licence, [])], 1, []));

        Assert.Equal(status, row.scrapeStatus);
        Assert.Equal("01/001", row.licenceNumber);
        Assert.Equal("Dead", row.status);
        Assert.Equal(Guid.Empty, row.fileId);
        Assert.Null(row.licenceSectionVerifications);
    }

    [Theory]
    [InlineData(ScrapeStatus.NotScraped, "01/001", true)]
    [InlineData(ScrapeStatus.NotScraped, null, false)]
    [InlineData(ScrapeStatus.NotFound, "01/001", true)]
    [InlineData(ScrapeStatus.NotFound, null, false)]
    [InlineData(ScrapeStatus.Ok, "01/001", false)]
    public void WhenAListRowHasNoDocument_ThenItIsOnlySavedForANumberedLicenceThatWasNotRead(
        ScrapeStatus scrapeStatus,
        string? licenceNumber,
        bool expectedValid)
    {
        var exception = Record.Exception(() =>
            PostgresAbstractionLicenceWriteService.ValidateItem(
                new UpsertLicenceListItem
                {
                    ProcessRunId = 1,
                    ScrapeStatus = scrapeStatus,
                    LicenceNumber = licenceNumber
                }));

        Assert.Equal(expectedValid, exception is null);
    }
}
