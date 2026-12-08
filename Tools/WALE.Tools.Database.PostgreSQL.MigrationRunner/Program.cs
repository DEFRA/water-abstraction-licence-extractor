using System.Diagnostics;
using System.Text.RegularExpressions;
using FluentMigrator.Runner;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using WALE.ProcessFile.Database.PostgreSQL.Migrations;

var serviceProvider = CreateServices();

using var scope = serviceProvider.CreateScope();
return Run(scope.ServiceProvider, args);

static ServiceProvider CreateServices()
{
    var config = new ConfigurationBuilder()
        .AddJsonFile("appsettings.json")
        .AddUserSecrets<Program>()
        .AddEnvironmentVariables()
        .Build();

    var dbHost = config.GetValue<string>("POSTGRESQL_HOST");
    if (string.IsNullOrEmpty(dbHost))
        throw new InvalidOperationException("POSTGRESQL_HOST connection string not configured");

    var dbPort = config.GetValue<string>("POSTGRESQL_PORT");
    if (string.IsNullOrEmpty(dbPort)) throw new InvalidOperationException("POSTGRESQL_PORT connection string");

    var dbDatabaseName = config.GetValue<string>("POSTGRESQL_DBNAME");
    if (string.IsNullOrEmpty(dbDatabaseName))
        throw new InvalidOperationException("POSTGRESQL_DBNAME connection string not configured");

    var dbUsername = config.GetValue<string>("POSTGRESQL_USERNAME");
    if (string.IsNullOrEmpty(dbUsername))
        throw new InvalidOperationException("POSTGRESQL_USERNAME connection string not configured");

    var dbPassword = config.GetValue<string>("POSTGRESQL_PASSWORD");
    if (string.IsNullOrEmpty(dbPassword))
        throw new InvalidOperationException("POSTGRESQL_PASSWORD connection string not configured");

    var dbConnectionString =
        $"Host={dbHost};Port={dbPort};Database={dbDatabaseName};Username={dbUsername};Password={dbPassword};Timeout=300;CommandTimeout=300;KeepAlive=300;";

    return new ServiceCollection()
        .AddFluentMigratorCore()
        .ConfigureRunner(rb => rb
            .AddPostgres()
            .WithGlobalConnectionString(dbConnectionString)
            .ScanIn(typeof(InitialSchema).Assembly).For.Migrations())
        .AddLogging(lb => lb.AddFluentMigratorConsole())
        .BuildServiceProvider(false);
}

static int Run(IServiceProvider serviceProvider, string[] args)
{
    var runner = serviceProvider.GetRequiredService<IMigrationRunner>();
    var command = args.Length > 0 ? args[0].ToLowerInvariant() : "up";

    switch (command)
    {
        case "up":
            WarnAboutUnknownAppliedMigrations(serviceProvider);
            runner.MigrateUp();
            return 0;

        case "list":
            runner.ListMigrations();
            WarnAboutUnknownAppliedMigrations(serviceProvider);
            return 0;

        case "down" when args.Length > 1 && long.TryParse(args[1], out var version):
            runner.MigrateDown(version);
            return 0;

        case "revert-branch":
            return RevertBranch(serviceProvider, args.Skip(1).ToArray());

        default:
            Console.Error.WriteLine("Usage: up | list | down <version> | revert-branch [base-ref]");
            return 1;
    }
}

static void WarnAboutUnknownAppliedMigrations(IServiceProvider serviceProvider)
{
    var versionLoader = serviceProvider.GetRequiredService<IVersionLoader>();
    versionLoader.LoadVersionInfo();

    var known = serviceProvider.GetRequiredService<IMigrationInformationLoader>().LoadMigrations().Keys.ToHashSet();
    var unknown = versionLoader.VersionInfo.AppliedMigrations().Where(v => !known.Contains(v)).OrderBy(v => v).ToList();
    if (unknown.Count == 0) return;

    var previousColour = Console.ForegroundColor;
    Console.ForegroundColor = ConsoleColor.Yellow;
    Console.WriteLine(
        $"WARNING: The database has {unknown.Count} applied migration(s) not found in this code: {string.Join(", ", unknown)}");
    Console.WriteLine(
        "These were probably applied from another branch, so their schema changes are still in the database.");
    Console.WriteLine("To remove them, check out that branch and run 'revert-branch', or re-clone the database.");
    Console.ForegroundColor = previousColour;
}

static int RevertBranch(IServiceProvider serviceProvider, string[] args)
{
    var targetGitRef = args.FirstOrDefault(a => !a.StartsWith("--")) ?? "origin/main";

    HashSet<long> migrationVersionsOnTargetGitRef;
    try
    {
        migrationVersionsOnTargetGitRef = GetMigrationVersionsOnGitRef(targetGitRef);
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine($"Could not read migrations on '{targetGitRef}': {ex.Message}");
        Console.Error.WriteLine("Check the git ref exists (e.g. run 'git fetch origin main') and that git is on the PATH.");
        return 1;
    }

    var versionLoader = serviceProvider.GetRequiredService<IVersionLoader>();
    versionLoader.LoadVersionInfo();
    
    var migrationVersionsAppliedOnDatabase = versionLoader.VersionInfo.AppliedMigrations().ToHashSet();
    var migrationVersionsInCurrentCode = serviceProvider.GetRequiredService<IMigrationInformationLoader>().LoadMigrations();

    // The migrations to revert are those that the current branch knows about and have been applied to the target DB but do not exist in the target branch
    var toRevert = migrationVersionsInCurrentCode
        .Where(m => migrationVersionsAppliedOnDatabase.Contains(m.Key) && !migrationVersionsOnTargetGitRef.Contains(m.Key))
        .OrderByDescending(m => m.Key)
        .Select(m => m.Value)
        .ToList();

    WarnAboutUnknownAppliedMigrations(serviceProvider);

    if (toRevert.Count == 0)
    {
        Console.WriteLine($"Nothing to revert: every applied migration in this code is also on '{targetGitRef}'.");
        return 0;
    }

    Console.WriteLine($"Applied migrations in this branch that are not on '{targetGitRef}' (reverted newest first):");
    foreach (var info in toRevert)
    {
        Console.WriteLine($"  {info.Version}  {info.Migration.GetType().Name}");
    }

    Console.Write($"Revert these {toRevert.Count} migration(s)? [y/N] ");
    if (!string.Equals(Console.ReadLine()?.Trim(), "y", StringComparison.OrdinalIgnoreCase))
    {
        Console.WriteLine("Cancelled.");
        return 1;
    }

    var runner = (MigrationRunner)serviceProvider.GetRequiredService<IMigrationRunner>();
    foreach (var info in toRevert)
    {
        runner.ApplyMigrationDown(info, useTransaction: true);
    }

    return 0;
}

static HashSet<long> GetMigrationVersionsOnGitRef(string gitRef)
{
    const string migrationsPath = "WALE.ProcessFile.Database.PostgreSQL/Migrations/";
    var repoRoot = RunGit(AppContext.BaseDirectory, "rev-parse", "--show-toplevel").Trim();

    // List all .cs files in the migrations directory (on specified branch/ref)
    var files = RunGit(repoRoot, "ls-tree", "--name-only", gitRef, migrationsPath)
        .Split('\n', StringSplitOptions.RemoveEmptyEntries)
        .Where(f => f.EndsWith(".cs"));

    // Gets the source code of each migration file (on specified branch/ref), parses it to extract the migration version(s)
    var versions = new HashSet<long>();
    foreach (var file in files)
    {
        var source = RunGit(repoRoot, "show", $"{gitRef}:{file}");
        foreach (var version in ParseMigrationVersions(source))
        {
            versions.Add(version);
        }
    }

    if (versions.Count <= 0)
    {
        throw new InvalidOperationException($"No migrations found under {migrationsPath}");
    }
    
    return versions;
}

// Matches on the migration attributes [Migration(N)] or [TimestampedMigration(year, month, day, hour, minute[, second], ...)]
static IEnumerable<long> ParseMigrationVersions(string source)
{
    foreach (Match match in NumericMigrationAttributeRegex().Matches(source))
    {
        // Parse the migration version number
        yield return long.Parse(match.Groups[1].Value);
    }

    foreach (Match match in TimestampMigrationAttributeRegex().Matches(source))
    {
        // Parse the comma-separated parameters into a timestamp-based version number
        var parts = match.Groups[1].Value.Split(',').Select(p => long.Parse(p.Trim())).ToArray();
        var version = parts[0] * 100000000L + parts[1] * 1000000L + parts[2] * 10000L + parts[3] * 100L + parts[4];
        
        yield return parts.Length >= 6 
            ? version * 100L + parts[5] 
            : version;
    }
}

// Runs a git command and returns its stdout.
static string RunGit(string workingDirectory, params string[] arguments)
{
    var startInfo = new ProcessStartInfo("git")
    {
        WorkingDirectory = workingDirectory,
        RedirectStandardOutput = true,
        RedirectStandardError = true,
    };

    foreach (var argument in arguments)
    {
        startInfo.ArgumentList.Add(argument);
    }

    using var process = Process.Start(startInfo) ?? throw new InvalidOperationException("Failed to start git");
    var stdoutTask = process.StandardOutput.ReadToEndAsync();
    var stderr = process.StandardError.ReadToEnd();
    process.WaitForExit();

    if (process.ExitCode != 0)
    {
        throw new InvalidOperationException($"git {string.Join(' ', arguments)}: {stderr.Trim()}");
    }

    return stdoutTask.Result;
}

internal partial class Program
{
    [GeneratedRegex(@"\[Migration\(\s*(\d+)")]
    private static partial Regex NumericMigrationAttributeRegex();

    [GeneratedRegex(@"\[TimestampedMigration\(\s*(\d+(?:\s*,\s*\d+)*)")]
    private static partial Regex TimestampMigrationAttributeRegex();
}