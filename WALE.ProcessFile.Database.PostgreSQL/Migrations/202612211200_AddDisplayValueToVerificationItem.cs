using FluentMigrator;

namespace WALE.ProcessFile.Database.PostgreSQL.Migrations;

[TimestampedMigration(2026, 12, 21, 12, 0, "Add display value to licence list verification items")]
public class AddDisplayValueToVerificationItem : Migration
{
    private const string VerificationItemTable = "licence_list_item_verification_item";
    private const string DisplayValueColumn = "display_value";

    public override void Up()
    {
        Alter.Table(VerificationItemTable)
            .AddColumn(DisplayValueColumn)
            .AsCustom("text")
            .Nullable();
    }

    public override void Down()
    {
        Delete.Column(DisplayValueColumn)
            .FromTable(VerificationItemTable);
    }
}
