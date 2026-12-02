using FluentMigrator;

namespace WALE.ProcessFile.Database.PostgreSQL.Migrations;

[Migration(97)]
public class AddImportColumnsToLicenceSectionVerification : Migration
{
    public override void Up()
    {
        Alter.Table("licence_section_verification")
            .AddColumn("imported_date_time_utc").AsDateTime().Nullable()
            .AddColumn("imported_from_process_run_id").AsInt32().Nullable();

        Alter.Table("licence_section_verification_backup")
            .AddColumn("imported_date_time_utc").AsDateTime().Nullable()
            .AddColumn("imported_from_process_run_id").AsInt32().Nullable();
    }

    public override void Down()
    {
        Delete.Column("imported_date_time_utc").FromTable("licence_section_verification_backup");
        Delete.Column("imported_from_process_run_id").FromTable("licence_section_verification_backup");

        Delete.Column("imported_date_time_utc").FromTable("licence_section_verification");
        Delete.Column("imported_from_process_run_id").FromTable("licence_section_verification");
    }
}
