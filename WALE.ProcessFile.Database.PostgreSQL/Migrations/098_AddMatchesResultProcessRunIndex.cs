using FluentMigrator;

namespace WALE.ProcessFile.Database.PostgreSQL.Migrations;

[Migration(98)]
public sealed class AddMatchesResultProcessRunIndex : Migration
{
    public override void Up()
    {
        // The process run list aggregates matches_result once per run, and the table carried only
        // its primary key, so every run meant a sequential scan of the whole table. Each run costs
        // one scan, so the list slows as runs accumulate rather than as files do.
        Execute.Sql("""
                        CREATE INDEX IF NOT EXISTS ix_matches_result_process_run_id
                        ON matches_result (process_run_id);
                    """);
    }

    public override void Down()
    {
        Execute.Sql("""
                        DROP INDEX IF EXISTS ix_matches_result_process_run_id;
                    """);
    }
}
