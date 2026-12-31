using FluentMigrator;

namespace WALE.ProcessFile.Database.PostgreSQL.Migrations;

/// Only Ok licences were projected before this column existed, so the default is right for
/// every existing row. NotScraped rows appear once a run's list data is refreshed.
[TimestampedMigration(2026, 12, 31, 12, 0, "Add scrape status to licence list item")]
public class AddScrapeStatusToLicenceListItem : Migration
{
    private const string LicenceListItemTable = "licence_list_item";
    private const string ScrapeStatusColumn = "scrape_status";

    public override void Up()
    {
        Alter.Table(LicenceListItemTable)
            .AddColumn(ScrapeStatusColumn)
            .AsCustom("text")
            .NotNullable()
            .WithDefaultValue("Ok");
    }

    public override void Down()
    {
        // Without the column nothing tells these from licences that were read
        Execute.Sql("DELETE FROM licence_list_item WHERE scrape_status <> 'Ok';");

        Delete.Column(ScrapeStatusColumn)
            .FromTable(LicenceListItemTable);
    }
}
