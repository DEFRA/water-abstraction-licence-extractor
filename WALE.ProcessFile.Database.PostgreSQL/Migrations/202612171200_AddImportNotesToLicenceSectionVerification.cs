using FluentMigrator;

namespace WALE.ProcessFile.Database.PostgreSQL.Migrations;

[TimestampedMigration(2026, 12, 17, 12, 0, "Add import notes to licence section verification")]
public class AddImportNotesToLicenceSectionVerification : Migration
{
    public override void Up()
    {
        Alter.Table("licence_section_verification")
            .AddColumn("import_notes").AsCustom("text").Nullable();

        Alter.Table("licence_section_verification_backup")
            .AddColumn("import_notes").AsCustom("text").Nullable();
    }

    public override void Down()
    {
        Delete.Column("import_notes").FromTable("licence_section_verification_backup");

        Delete.Column("import_notes").FromTable("licence_section_verification");
    }
}
