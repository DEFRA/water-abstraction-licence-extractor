using FluentMigrator;

namespace WALE.ProcessFile.Database.PostgreSQL.Migrations;

[TimestampedMigration(2026, 12, 30, 12, 0, "Add indexes for finding the licence sets in a process run")]
public class AddLicenceSetProcessRunIndexes : Migration
{
    public override void Up()
    {
        // Saving licence sets first reads the sets the run already holds. Neither table had an index
        // for that, so each save scanned every set from every run.
        Execute.Sql("""
                        CREATE INDEX IF NOT EXISTS ix_licence_set_process_run_id
                        ON licence_set (process_run_id);

                        CREATE INDEX IF NOT EXISTS ix_licence_set_type_licence_set_id
                        ON licence_set_type (licence_set_id);
                    """);
    }

    public override void Down()
    {
        Execute.Sql("""
                        DROP INDEX IF EXISTS ix_licence_set_process_run_id;
                        DROP INDEX IF EXISTS ix_licence_set_type_licence_set_id;
                    """);
    }
}
