using System.Diagnostics;
using Microsoft.Extensions.Configuration;
using Npgsql;

const string PostgresImage = "postgres:18";
const string DockerHostAlias = "host.docker.internal";
const string NaldSchema = "nald";

var config = new ConfigurationBuilder()
    .AddJsonFile("appsettings.json")
    .AddUserSecrets<Program>()
    .AddEnvironmentVariables()
    .Build();

var source = ReadSettings(config, "SOURCE");
var target = ReadSettings(config, "TARGET");
var configIncludeNald = ReadBool(config, "INCLUDE_NALD", defaultValue: true);
var parallelJobs = ReadParallelJobs(config);
var runsPerDocumentType = ReadRunsPerDocumentType(config);

if (string.Equals(source.Host, target.Host, StringComparison.OrdinalIgnoreCase)
    && source.Port == target.Port
    && source.DbName == target.DbName)
{
    return Fail("Source and target point at the same database.");
}

var mode = PromptDataOnly();
if (mode == null) return Fail("Aborted. Nothing was changed.");
var dataOnly = mode.Value;
// Data-only mode never touches nald, whatever INCLUDE_NALD says.
var includeNald = !dataOnly && configIncludeNald;
string[] excludedSchemas = includeNald ? [] : [NaldSchema];

if (!dataOnly && await RunProcessAsync("docker", ["version", "--format", "{{.Server.Version}}"], quiet: true) != 0)
{
    return Fail("Docker is not available. Start Docker (e.g. Rancher Desktop) and try again.");
}

SubsetPlan? subsetPlan = null;
try
{
    // Only reads from the source happen before confirmation, so the prompt can show what will be copied.
    Console.WriteLine($"Checking connection to source {source}...");
    await using var sourceConnection = new NpgsqlConnection(source.ConnectionString(source.DbName));
    await sourceConnection.OpenAsync();
    await using (var versionCommand = new NpgsqlCommand("SELECT version()", sourceConnection))
    {
        Console.WriteLine($"  {await versionCommand.ExecuteScalarAsync()}");
    }

    var runs = await ProcessRunSelection.LoadAsync(sourceConnection);
    var defaults = runsPerDocumentType > 0 ? ProcessRunSelection.DefaultSelection(runs, runsPerDocumentType) : null;
    var selectedRunIds = ProcessRunSelection.Prompt(runs, defaults, allowAll: !dataOnly, out var cancelled);
    if (cancelled) return Fail("Aborted. Nothing was changed.");

    if (selectedRunIds != null)
    {
        Console.WriteLine("Working out how each table will be handled...");
        subsetPlan = await SubsetPlan.BuildAsync(sourceConnection, selectedRunIds, excludedSchemas);
    }

    if (dataOnly)
    {
        Console.WriteLine($"Checking the schema of target {target}...");
        await subsetPlan!.CheckTargetAsync(target, excludedSchemas);
    }
}
catch (Exception ex)
{
    return Fail(ex.Message);
}

if (!Confirm(source, target, includeNald, dataOnly, subsetPlan))
{
    return Fail("Aborted. Nothing was changed.");
}

try
{
    if (dataOnly)
    {
        var dataOnlyStopwatch = Stopwatch.StartNew();
        await subsetPlan!.ReplaceRunsAsync(source, target);

        Console.WriteLine();
        Console.ForegroundColor = ConsoleColor.Green;
        Console.WriteLine($"Replaced runs {string.Join(", ", subsetPlan.RunIds)} in {target} from {source} in {dataOnlyStopwatch.Elapsed:hh\\:mm\\:ss}.");
        Console.ForegroundColor = ConsoleColor.Yellow;
        Console.WriteLine("Note: the licence list read model (licence_list_item*) rows for those runs were deleted, not copied. Regenerate it locally.");
        Console.ResetColor();
        return 0;
    }

    await EnsureImageAsync();

    var stopwatch = Stopwatch.StartNew();

    if (includeNald)
    {
        Console.WriteLine($"Dropping and recreating target {target}...");
        await RecreateDatabaseAsync(target);
    }
    else
    {
        Console.WriteLine($"Dropping all schemas except '{NaldSchema}' in target {target}...");
        await PrepareTargetKeepingNaldAsync(target);
    }

    await CloneAsync(source, target, excludedSchemas, parallelJobs, subsetPlan);
    stopwatch.Stop();

    Console.WriteLine();
    Console.ForegroundColor = ConsoleColor.Green;
    Console.WriteLine($"Cloned {source} -> {target} in {stopwatch.Elapsed:hh\\:mm\\:ss}.");
    Console.ResetColor();

    if (!includeNald)
    {
        Console.ForegroundColor = ConsoleColor.Yellow;
        Console.WriteLine($"Note: '{NaldSchema}' was left untouched, but the migration history (VersionInfo) came from the source. " +
                          $"If migrations have changed '{NaldSchema}' (e.g. indexes), the local copy may be missing those changes.");
        Console.ResetColor();
    }

    if (subsetPlan != null)
    {
        Console.ForegroundColor = ConsoleColor.Yellow;
        Console.WriteLine("Note: the licence list read model (licence_list_item*) was cloned empty. Regenerate it locally.");
        Console.ResetColor();
    }

    return 0;
}
catch (Exception ex)
{
    return Fail(ex.Message);
}

static DbSettings ReadSettings(IConfiguration config, string prefix)
{
    string Get(string name)
    {
        var key = $"{prefix}_POSTGRESQL_{name}";
        var value = config.GetValue<string>(key);
        if (string.IsNullOrEmpty(value)) throw new InvalidOperationException($"{key} not configured");
        return value;
    }

    var portValue = Get("PORT");
    if (!int.TryParse(portValue, out var port)) throw new InvalidOperationException($"{prefix}_POSTGRESQL_PORT is not a valid port");

    return new DbSettings(Get("HOST"), port, Get("DBNAME"), Get("USERNAME"), Get("PASSWORD"));
}

static bool ReadBool(IConfiguration config, string key, bool defaultValue)
{
    var value = config.GetValue<string>(key);
    if (string.IsNullOrWhiteSpace(value)) return defaultValue;
    if (!bool.TryParse(value, out var result)) throw new InvalidOperationException($"{key} must be true or false");
    return result;
}

static int ReadParallelJobs(IConfiguration config)
{
    var value = config.GetValue<string>("PARALLEL_JOBS");
    if (string.IsNullOrWhiteSpace(value)) return Math.Min(Environment.ProcessorCount, 8);
    if (!int.TryParse(value, out var jobs) || jobs < 1) throw new InvalidOperationException("PARALLEL_JOBS must be a positive integer");
    return jobs;
}

static int ReadRunsPerDocumentType(IConfiguration config)
{
    var value = config.GetValue<string>("RUNS_PER_DOCUMENT_TYPE");
    if (string.IsNullOrWhiteSpace(value)) return 3;
    if (!int.TryParse(value, out var runs) || runs < 0) throw new InvalidOperationException("RUNS_PER_DOCUMENT_TYPE (the default run selection) must be 0 (all runs) or a positive integer");
    return runs;
}

// Null when there's no interactive input.
static bool? PromptDataOnly()
{
    Console.WriteLine();
    Console.WriteLine("Clone mode:");
    Console.WriteLine("  1  Full: drop and recreate the target's schema, then copy schema and data (default)");
    Console.WriteLine("  2  Data only: keep the target's schema; replace or append the selected process runs");

    if (Console.IsInputRedirected)
    {
        Console.WriteLine("Input is redirected; refusing to run without interactive mode selection.");
        return null;
    }

    while (true)
    {
        Console.Write("Mode [Enter = 1 | 1 | 2]: ");
        var input = Console.ReadLine();
        if (input == null) return null;
        switch (input.Trim().ToLowerInvariant())
        {
            case "" or "1" or "full":
                return false;
            case "2" or "data" or "data only" or "data-only":
                return true;
        }
        Console.ForegroundColor = ConsoleColor.Red;
        Console.WriteLine("  Enter 1 or 2.");
        Console.ResetColor();
    }
}

static bool Confirm(DbSettings source, DbSettings target, bool includeNald, bool dataOnly, SubsetPlan? subsetPlan)
{
    var isRemoteTarget = !target.IsLocal;

    Console.WriteLine();
    Console.WriteLine($"  SOURCE: {source} (user: {source.Username})");
    Console.WriteLine($"  TARGET: {target} (user: {target.Username})");
    Console.WriteLine(dataOnly ? "  Mode: data only (schema kept; INCLUDE_NALD ignored)" : $"  INCLUDE_NALD: {includeNald}");
    if (subsetPlan == null)
    {
        Console.WriteLine("  Process runs: all (full clone)");
    }
    else
    {
        subsetPlan.Print(dataOnly);
    }
    Console.WriteLine();
    Console.ForegroundColor = ConsoleColor.Red;
    Console.WriteLine(dataOnly
        ? $"WARNING: rows for runs {string.Join(", ", subsetPlan!.RunIds)} in target database '{target.DbName}' will be DELETED and replaced from the source."
        : includeNald
            ? $"WARNING: target database '{target.DbName}' will be DROPPED and recreated. ALL of its existing data will be lost."
            : $"WARNING: all schemas except '{NaldSchema}' in target database '{target.DbName}' will be DROPPED and replaced. '{NaldSchema}' is left untouched.");
    if (isRemoteTarget)
    {
        Console.WriteLine();
        Console.WriteLine($"!!! REMOTE TARGET: '{target.Host}' is not a local host. You are about to overwrite a non-local database. !!!");
    }
    Console.ResetColor();
    Console.WriteLine();

    if (Console.IsInputRedirected)
    {
        Console.WriteLine("Input is redirected; refusing to run without interactive confirmation.");
        return false;
    }

    Console.Write($"Type the target database name ({target.DbName}) to continue: ");
    if (!string.Equals(Console.ReadLine()?.Trim(), target.DbName, StringComparison.Ordinal)) return false;

    if (isRemoteTarget)
    {
        Console.Write($"Type the target host name ({target.Host}) to confirm overwriting a remote database: ");
        if (!string.Equals(Console.ReadLine()?.Trim(), target.Host, StringComparison.OrdinalIgnoreCase)) return false;
    }

    return true;
}

static string QuoteIdentifier(string name) => "\"" + name.Replace("\"", "\"\"") + "\"";

static async Task RecreateDatabaseAsync(DbSettings target)
{
    await using var connection = new NpgsqlConnection(target.ConnectionString("postgres"));
    await connection.OpenAsync();

    var quotedName = QuoteIdentifier(target.DbName);

    await using (var drop = new NpgsqlCommand($"DROP DATABASE IF EXISTS {quotedName} WITH (FORCE)", connection))
    {
        await drop.ExecuteNonQueryAsync();
    }

    await using (var create = new NpgsqlCommand($"CREATE DATABASE {quotedName}", connection))
    {
        await create.ExecuteNonQueryAsync();
    }
}

static async Task PrepareTargetKeepingNaldAsync(DbSettings target)
{
    await using (var serverConnection = new NpgsqlConnection(target.ConnectionString("postgres")))
    {
        await serverConnection.OpenAsync();

        await using var exists = new NpgsqlCommand("SELECT EXISTS (SELECT 1 FROM pg_database WHERE datname = @name)", serverConnection);
        exists.Parameters.AddWithValue("name", target.DbName);

        if (!(bool)(await exists.ExecuteScalarAsync())!)
        {
            await using var create = new NpgsqlCommand($"CREATE DATABASE {QuoteIdentifier(target.DbName)}", serverConnection);
            await create.ExecuteNonQueryAsync();

            Console.ForegroundColor = ConsoleColor.Yellow;
            Console.WriteLine($"  Target database didn't exist, so it was created. It won't have a '{NaldSchema}' schema; import that separately.");
            Console.ResetColor();
            return;
        }
    }

    await using var connection = new NpgsqlConnection(target.ConnectionString(target.DbName));
    await connection.OpenAsync();

    var schemasToDrop = new List<string>();
    await using (var listSchemas = new NpgsqlCommand(
                     """
                     SELECT nspname FROM pg_namespace
                     WHERE nspname NOT IN ('pg_catalog', 'information_schema', @nald)
                       AND nspname NOT LIKE 'pg\_toast%'
                       AND nspname NOT LIKE 'pg\_temp%'
                     ORDER BY nspname
                     """, connection))
    {
        listSchemas.Parameters.AddWithValue("nald", NaldSchema);
        await using var reader = await listSchemas.ExecuteReaderAsync();
        while (await reader.ReadAsync()) schemasToDrop.Add(reader.GetString(0));
    }

    // DROP SCHEMA ... CASCADE would silently remove anything in nald that depends on a dropped schema, so refuse instead.
    var dependencies = new List<string>();
    await using (var findDependencies = new NpgsqlCommand(
                     """
                     SELECT DISTINCT
                         COALESCE(rw.ev_class::regclass::text, dep.identity) AS dependent,
                         ref.identity AS referenced
                     FROM pg_depend d
                     CROSS JOIN LATERAL pg_identify_object(d.classid, d.objid, d.objsubid) dep
                     CROSS JOIN LATERAL pg_identify_object(d.refclassid, d.refobjid, d.refobjsubid) ref
                     LEFT JOIN pg_rewrite rw ON d.classid = 'pg_rewrite'::regclass AND rw.oid = d.objid
                     LEFT JOIN pg_class rw_class ON rw_class.oid = rw.ev_class
                     LEFT JOIN pg_namespace rw_ns ON rw_ns.oid = rw_class.relnamespace
                     WHERE COALESCE(rw_ns.nspname, dep.schema) = @nald
                       AND ref.schema = ANY(@dropped)
                     ORDER BY 1, 2
                     """, connection))
    {
        findDependencies.Parameters.AddWithValue("nald", NaldSchema);
        findDependencies.Parameters.AddWithValue("dropped", schemasToDrop.ToArray());
        await using var reader = await findDependencies.ExecuteReaderAsync();
        while (await reader.ReadAsync()) dependencies.Add($"  {reader.GetString(0)} -> {reader.GetString(1)}");
    }

    if (dependencies.Count > 0)
    {
        throw new InvalidOperationException(
            $"Objects in '{NaldSchema}' depend on schemas that would be dropped, so nothing was changed:{Environment.NewLine}" +
            string.Join(Environment.NewLine, dependencies));
    }

    await using (var terminate = new NpgsqlCommand(
                     "SELECT pg_terminate_backend(pid) FROM pg_stat_activity WHERE datname = current_database() AND pid <> pg_backend_pid()",
                     connection))
    {
        await terminate.ExecuteNonQueryAsync();
    }

    await using var transaction = await connection.BeginTransactionAsync();

    foreach (var schema in schemasToDrop)
    {
        Console.WriteLine($"  Dropping schema {schema}");
        await using var drop = new NpgsqlCommand($"DROP SCHEMA {QuoteIdentifier(schema)} CASCADE", connection, transaction);
        await drop.ExecuteNonQueryAsync();
    }

    // pg_dump (15+) assumes the public schema already exists and doesn't emit CREATE SCHEMA public.
    await using (var createPublic = new NpgsqlCommand("CREATE SCHEMA IF NOT EXISTS public", connection, transaction))
    {
        await createPublic.ExecuteNonQueryAsync();
    }

    await transaction.CommitAsync();
}

static async Task EnsureImageAsync()
{
    if (await RunProcessAsync("docker", ["image", "inspect", PostgresImage], quiet: true) == 0) return;

    Console.WriteLine($"Pulling {PostgresImage}...");
    if (await RunProcessAsync("docker", ["pull", PostgresImage], quiet: false) != 0)
    {
        throw new InvalidOperationException($"Failed to pull {PostgresImage}");
    }
}

static async Task CloneAsync(DbSettings source, DbSettings target, string[] excludedSchemas, int parallelJobs, SubsetPlan? subsetPlan)
{
    // A directory-format dump (rather than a pipe) lets both pg_dump and pg_restore run in parallel.
    // It lives in a temporary named volume inside the Docker VM, so it avoids host file-sharing.
    var volume = $"wale-clone-{Guid.NewGuid():N}";
    const string dumpPath = "/dump/db";

    if (await RunProcessAsync("docker", ["volume", "create", volume], quiet: true) != 0)
    {
        throw new InvalidOperationException($"Failed to create Docker volume {volume}");
    }

    try
    {
        Console.WriteLine($"Dumping source with {parallelJobs} parallel jobs...");
        var phase = Stopwatch.StartNew();
        // Data for cut-down and schema-only tables is left out of the dump; cut-down tables are streamed separately.
        string[] dumpArgs =
        [
            "--format=directory", $"--jobs={parallelJobs}", "--compress=lz4", "--no-sync", "--verbose",
            "--no-owner", "--no-privileges", $"--file={dumpPath}",
            .. excludedSchemas.Select(s => $"--exclude-schema={TableRef.Quote(s)}"),
            .. (subsetPlan?.TablesWithoutDumpedData ?? []).Select(t => $"--exclude-table-data={t.DumpPattern}")
        ];
        var dumpExit = await RunDockerPgAsync(source, "pg_dump", volume, dumpArgs);
        if (dumpExit != 0) throw new InvalidOperationException($"pg_dump failed with exit code {dumpExit}");
        Console.WriteLine($"  Dump finished in {phase.Elapsed:hh\\:mm\\:ss}.");

        if (subsetPlan == null)
        {
            await RestoreAsync(target, volume, dumpPath, parallelJobs, section: null);
            return;
        }

        // Tables first, then data, then indexes/constraints, so the streamed tables load without index or FK overhead.
        await RestoreAsync(target, volume, dumpPath, parallelJobs, section: "pre-data");
        await RestoreAsync(target, volume, dumpPath, parallelJobs, section: "data");

        Console.WriteLine($"Copying {subsetPlan.FilteredTables.Count} tables cut down to the selected process runs...");
        phase.Restart();
        await subsetPlan.CopyFilteredTablesAsync(source, target, parallelJobs);
        Console.WriteLine($"  Copy finished in {phase.Elapsed:hh\\:mm\\:ss}.");

        await RestoreAsync(target, volume, dumpPath, parallelJobs, section: "post-data");
    }
    finally
    {
        await RunProcessAsync("docker", ["volume", "rm", "-f", volume], quiet: true);
    }
}

static async Task RestoreAsync(DbSettings target, string volume, string dumpPath, int parallelJobs, string? section)
{
    Console.WriteLine($"Restoring {section ?? "everything"} into target with {parallelJobs} parallel jobs...");
    var stopwatch = Stopwatch.StartNew();
    string[] restoreArgs =
    [
        $"--jobs={parallelJobs}", "--no-owner", "--no-privileges", "--exit-on-error", "--verbose",
        .. section == null ? Array.Empty<string>() : [$"--section={section}"],
        dumpPath
    ];
    var exitCode = await RunDockerPgAsync(target, "pg_restore", volume, restoreArgs);
    if (exitCode != 0) throw new InvalidOperationException($"pg_restore ({section ?? "all"}) failed with exit code {exitCode}");
    Console.WriteLine($"  Restore ({section ?? "all"}) finished in {stopwatch.Elapsed:hh\\:mm\\:ss}.");
}

static Task<int> RunDockerPgAsync(DbSettings db, string tool, string volume, string[] toolArgs)
{
    string[] args =
    [
        "run", "--rm",
        "--add-host", $"{DockerHostAlias}:host-gateway",
        "-v", $"{volume}:/dump",
        "-e", "PGPASSWORD",
        PostgresImage,
        tool,
        "--host", db.DockerHost,
        "--port", db.Port.ToString(),
        "--username", db.Username,
        "--dbname", db.DbName,
        .. toolArgs
    ];

    return RunProcessAsync("docker", args, quiet: false, environment: new() { ["PGPASSWORD"] = db.Password });
}

static async Task<int> RunProcessAsync(string fileName, string[] args, bool quiet, Dictionary<string, string>? environment = null)
{
    var psi = new ProcessStartInfo(fileName)
    {
        UseShellExecute = false,
        RedirectStandardOutput = quiet,
        RedirectStandardError = quiet,
    };
    foreach (var arg in args) psi.ArgumentList.Add(arg);
    foreach (var (key, value) in environment ?? []) psi.Environment[key] = value;

    try
    {
        using var process = Process.Start(psi)!;
        if (quiet)
        {
            await Task.WhenAll(process.StandardOutput.ReadToEndAsync(), process.StandardError.ReadToEndAsync());
        }
        await process.WaitForExitAsync();
        return process.ExitCode;
    }
    catch (System.ComponentModel.Win32Exception)
    {
        return -1;
    }
}

static int Fail(string message)
{
    Console.ForegroundColor = ConsoleColor.Red;
    Console.Error.WriteLine(message);
    Console.ResetColor();
    return 1;
}

internal record DbSettings(string Host, int Port, string DbName, string Username, string Password)
{
    private static readonly string[] LocalHosts = ["localhost", "127.0.0.1", "::1", "host.docker.internal"];

    public bool IsLocal => LocalHosts.Contains(Host, StringComparer.OrdinalIgnoreCase);

    public string DockerHost => IsLocal ? "host.docker.internal" : Host;

    public string ConnectionString(string database, int commandTimeout = 300) => new NpgsqlConnectionStringBuilder
    {
        Host = Host,
        Port = Port,
        Database = database,
        Username = Username,
        Password = Password,
        Timeout = 30,
        CommandTimeout = commandTimeout,
    }.ConnectionString;

    public override string ToString() => $"{Host}:{Port}/{DbName}";
}
