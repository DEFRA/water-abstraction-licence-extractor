using FluentMigrator;

namespace WALE.ProcessFile.Database.PostgreSQL.Migrations;

[Migration(97)]
public class AddFormToWrInspectionReportSummary : Migration
{
    // The form the run produced. Nullable: a run without one is converted on read instead.
    public override void Up()
    {
        Alter.Table("wr_inspection_report_summary")
            .AddColumn("form").AsCustom("jsonb").Nullable();
    }

    public override void Down()
    {
        Delete.Column("form").FromTable("wr_inspection_report_summary");
    }
}
