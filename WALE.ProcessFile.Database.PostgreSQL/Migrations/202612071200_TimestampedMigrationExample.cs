using FluentMigrator;

namespace WALE.ProcessFile.Database.PostgreSQL.Migrations;

[TimestampedMigration(2026, 12, 7, 12, 0, "Example of timestamp-based migration versioning")]
public class TimestampedMigrationExample : Migration
{
    public override void Up()
    {
        // Deliberately left empty - dummy migration to demonstrate timestamp-based versioning
    }

    public override void Down()
    {
        // Deliberately left empty - dummy migration to demonstrate timestamp-based versioning
    }
}
