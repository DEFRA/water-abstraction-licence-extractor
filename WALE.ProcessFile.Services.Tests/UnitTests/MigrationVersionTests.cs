using System.Reflection;
using FluentMigrator;
using WALE.ProcessFile.Database.PostgreSQL.Migrations;

namespace WALE.ProcessFile.Services.Tests.UnitTests;

public class MigrationVersionTests
{
    private const long LastSequentialVersion = 105;

    private static readonly IReadOnlyList<(Type Type, long Version)> Migrations = typeof(InitialSchema).Assembly
        .GetTypes()
        .Select(t => (Type: t, Attribute: t.GetCustomAttribute<MigrationAttribute>()))
        .Where(x => x.Attribute is not null)
        .Select(x => (x.Type, x.Attribute!.Version))
        .ToList();

    [Fact]
    public void Migrations_ShouldHaveUniqueVersions()
    {
        var duplicates = Migrations
            .GroupBy(m => m.Version)
            .Where(g => g.Count() > 1)
            .Select(g => $"{g.Key}: {string.Join(", ", g.Select(m => m.Type.Name))}")
            .ToList();

        Assert.True(duplicates.Count == 0, $"Duplicate migration versions found:\n{string.Join("\n", duplicates)}");
    }

    [Fact]
    public void NewMigrations_ShouldUseTimestampedVersions()
    {
        var invalid = Migrations
            .Where(m => m.Version > LastSequentialVersion)
            .Where(m => m.Version.ToString().Length is not (12 or 14))
            .Select(m => $"{m.Version}: {m.Type.Name}")
            .ToList();

        Assert.True(invalid.Count == 0,
            "Migrations after " + LastSequentialVersion + " must use [TimestampedMigration(...)] (yyyyMMddHHmm[ss]):\n" +
            string.Join("\n", invalid));
    }
}
