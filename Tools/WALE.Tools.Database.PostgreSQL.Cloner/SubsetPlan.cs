using System.Diagnostics;
using Npgsql;

internal sealed record TableRef(string Schema, string Name)
{
    public string Qualified => $"{Quote(Schema)}.{Quote(Name)}";

    // pg_dump pattern syntax: double quotes keep case and make wildcard characters literal.
    public string DumpPattern => Qualified;

    public override string ToString() => Schema == "public" ? Name : $"{Schema}.{Name}";

    public static string Quote(string identifier) => "\"" + identifier.Replace("\"", "\"\"") + "\"";
}

internal sealed record FilteredTable(TableRef Table, IReadOnlyList<string> Columns, IReadOnlyList<string> SelectExpressions, string WhereClause);

/// <summary>
/// Describes which tables are cloned in full, which are cut down to the latest process runs, and which are
/// cloned as schema only (the licence list read model, regenerated locally afterwards, and the image byte tables).
/// </summary>
internal sealed record SubsetPlan(
    IReadOnlyList<int> RunIds,
    IReadOnlyList<FilteredTable> FilteredTables,
    IReadOnlyList<TableRef> SchemaOnlyTables,
    IReadOnlyList<TableRef> FullTables)
{
    private const string RunIdColumn = "process_run_id";
    private const string ReadModelTable = "licence_list_item";

    // The verification source of truth: copied in full even though it has a process_run_id column.
    private static readonly TableRef[] AlwaysFullTables =
    [
        new("public", "licence_section_verification"),
        new("public", "licence_section_verification_backup"),
        new("public", "licence_section_verification_backup_version"),
    ];

    // Image bytes now live in S3 (the DB copy is only a fallback for rows never backfilled), so skip them.
    // Thumbnails are never read from the DB by the portal.
    private static readonly TableRef[] SchemaOnlyImageTables =
    [
        new("public", "page_screenshot"),
        new("public", "page_screenshot_thumbnail"),
    ];

    // image_on_page rows are still needed (they list a page's images, with sizes), but not their bytes.
    // An empty bytea matches what new writes store now that the bytes go to S3.
    private static readonly Dictionary<(TableRef Table, string Column), string> ColumnOverrides = new()
    {
        [(new("public", "image_on_page"), "data")] = "''::bytea",
    };

    // Parent/child relationships that exist in practice but have no FK constraint.
    private static readonly (TableRef Child, string[] ChildColumns, TableRef Parent, string[] ParentColumns)[] ImplicitLinks =
    [
        (new("public", "match"), ["matches_result_id"], new("public", "matches_result"), ["matches_result_id"]),
        (new("public", "licence_set_type"), ["licence_set_id"], new("public", "licence_set"), ["licence_set_id"]),
    ];

    /// <summary>Tables whose data is not taken from the pg_dump archive.</summary>
    public IEnumerable<TableRef> TablesWithoutDumpedData => FilteredTables.Select(t => t.Table).Concat(SchemaOnlyTables);

    public static async Task<SubsetPlan> BuildAsync(NpgsqlConnection source, int runsPerDocumentType, IReadOnlyCollection<string> excludedSchemas)
    {
        var runIds = await GetRunIdsAsync(source, runsPerDocumentType);
        var columns = await GetColumnsAsync(source, excludedSchemas);
        var links = await GetForeignKeysAsync(source, excludedSchemas);

        foreach (var link in ImplicitLinks)
        {
            if (columns.ContainsKey(link.Child) && columns.ContainsKey(link.Parent))
            {
                links.Add(new Link(link.Child, link.ChildColumns, link.Parent, link.ParentColumns, IsConstraint: false));
            }
        }

        var alwaysFull = AlwaysFullTables.ToHashSet();
        var schemaOnly = columns.Keys.Where(t => IsReadModel(t) || SchemaOnlyImageTables.Contains(t)).ToHashSet();

        // Work out which tables are filtered: those with a process_run_id column, plus anything that references a filtered table.
        var filtered = columns
            .Where(t => !alwaysFull.Contains(t.Key) && !schemaOnly.Contains(t.Key) && t.Value.Contains(RunIdColumn))
            .Select(t => t.Key)
            .ToHashSet();

        bool changed;
        do
        {
            changed = false;
            foreach (var link in links)
            {
                if (link.Child == link.Parent || !filtered.Contains(link.Parent)) continue;
                if (alwaysFull.Contains(link.Child) || schemaOnly.Contains(link.Child)) continue;
                changed |= filtered.Add(link.Child);
            }
        } while (changed);

        // Any data referencing an empty table, or a full table referencing a cut-down one, would fail when the FKs are created.
        var broken = links
            .Where(l => l.IsConstraint && l.Child != l.Parent && !schemaOnly.Contains(l.Child)
                        && (schemaOnly.Contains(l.Parent) || (filtered.Contains(l.Parent) && !filtered.Contains(l.Child))))
            .Select(l => $"  {l.Child} -> {l.Parent}")
            .Distinct()
            .ToList();

        if (broken.Count > 0)
        {
            throw new InvalidOperationException(
                "These foreign keys would fail because the referenced table is cut down or left empty:" +
                Environment.NewLine + string.Join(Environment.NewLine, broken));
        }

        var runIdList = runIds.Count == 0 ? "NULL" : string.Join(", ", runIds);
        var whereClauses = new Dictionary<TableRef, string>();

        string WhereFor(TableRef table, HashSet<TableRef> visiting)
        {
            if (whereClauses.TryGetValue(table, out var existing)) return existing;
            if (!visiting.Add(table)) throw new InvalidOperationException($"Circular reference between filtered tables involving {table}");

            var conditions = new List<string>();
            if (columns[table].Contains(RunIdColumn))
            {
                conditions.Add($"{TableRef.Quote(RunIdColumn)} IN ({runIdList})");
            }

            foreach (var link in links.Where(l => l.Child == table && l.Parent != table && filtered.Contains(l.Parent)))
            {
                var childColumns = string.Join(", ", link.ChildColumns.Select(TableRef.Quote));
                var parentColumns = string.Join(", ", link.ParentColumns.Select(TableRef.Quote));
                conditions.Add($"({childColumns}) IN (SELECT {parentColumns} FROM {link.Parent.Qualified} WHERE {WhereFor(link.Parent, visiting)})");
            }

            visiting.Remove(table);
            var clause = string.Join(" AND ", conditions.Distinct());
            whereClauses[table] = clause;
            return clause;
        }

        var filteredTables = filtered
            .OrderBy(t => t.Schema).ThenBy(t => t.Name)
            .Select(t => new FilteredTable(
                t,
                columns[t],
                columns[t].Select(c => ColumnOverrides.GetValueOrDefault((t, c)) ?? TableRef.Quote(c)).ToList(),
                WhereFor(t, [])))
            .ToList();

        var fullTables = columns.Keys
            .Where(t => !filtered.Contains(t) && !schemaOnly.Contains(t))
            .OrderBy(t => t.Schema).ThenBy(t => t.Name)
            .ToList();

        return new SubsetPlan(runIds, filteredTables, schemaOnly.OrderBy(t => t.Name).ToList(), fullTables);
    }

    public void Print(int runsPerDocumentType)
    {
        Console.WriteLine($"  Process runs: {runsPerDocumentType} newest finished per document type -> {(RunIds.Count == 0 ? "(none)" : string.Join(", ", RunIds))}");
        Console.WriteLine($"  Cut down to those runs ({FilteredTables.Count}): {string.Join(", ", FilteredTables.Select(t => t.Table))}");
        Console.WriteLine($"  Schema only, no data ({SchemaOnlyTables.Count}): {string.Join(", ", SchemaOnlyTables)}");
        foreach (var ((table, column), expression) in ColumnOverrides)
        {
            if (FilteredTables.Any(t => t.Table == table)) Console.WriteLine($"  {table}.{column} copied as {expression}");
        }
        Console.WriteLine($"  Copied in full ({FullTables.Count}): {string.Join(", ", FullTables)}");
    }

    public async Task CopyFilteredTablesAsync(DbSettings source, DbSettings target, int parallelJobs)
    {
        using var throttle = new SemaphoreSlim(parallelJobs);

        await Task.WhenAll(FilteredTables.Select(async table =>
        {
            await throttle.WaitAsync();
            try
            {
                await CopyTableAsync(source, target, table);
            }
            finally
            {
                throttle.Release();
            }
        }));
    }

    private static async Task CopyTableAsync(DbSettings source, DbSettings target, FilteredTable table)
    {
        var stopwatch = Stopwatch.StartNew();
        var columnList = string.Join(", ", table.Columns.Select(TableRef.Quote));
        var selectList = string.Join(", ", table.SelectExpressions);

        await using var sourceConnection = new NpgsqlConnection(source.ConnectionString(source.DbName, commandTimeout: 0));
        await using var targetConnection = new NpgsqlConnection(target.ConnectionString(target.DbName, commandTimeout: 0));
        await sourceConnection.OpenAsync();
        await targetConnection.OpenAsync();

        await using (var reader = await sourceConnection.BeginRawBinaryCopyAsync(
                         $"COPY (SELECT {selectList} FROM {table.Table.Qualified} WHERE {table.WhereClause}) TO STDOUT (FORMAT BINARY)"))
        await using (var writer = await targetConnection.BeginRawBinaryCopyAsync(
                         $"COPY {table.Table.Qualified} ({columnList}) FROM STDIN (FORMAT BINARY)"))
        {
            try
            {
                await reader.CopyToAsync(writer);
            }
            catch
            {
                await writer.CancelAsync();
                throw;
            }
        }

        await using var count = new NpgsqlCommand($"SELECT count(*) FROM {table.Table.Qualified}", targetConnection);
        var rows = (long)(await count.ExecuteScalarAsync())!;
        Console.WriteLine($"  {table.Table}: {rows:N0} rows in {stopwatch.Elapsed:hh\\:mm\\:ss}");
    }

    private static bool IsReadModel(TableRef table) =>
        table.Schema == "public" && (table.Name == ReadModelTable || table.Name.StartsWith(ReadModelTable + "_", StringComparison.Ordinal));

    private static async Task<List<int>> GetRunIdsAsync(NpgsqlConnection source, int runsPerDocumentType)
    {
        await using var command = new NpgsqlCommand(
            """
            SELECT process_run_id FROM (
                SELECT process_run_id,
                       row_number() OVER (PARTITION BY document_type ORDER BY process_run_id DESC) AS rn
                FROM public.process_run
                -- Unfinished runs (abandoned or still running) are hidden by the portal,
                -- so they'd use up the quota without showing anything.
                WHERE end_date_time_utc IS NOT NULL) r
            WHERE rn <= @n
            ORDER BY process_run_id
            """, source);
        command.Parameters.AddWithValue("n", runsPerDocumentType);

        var ids = new List<int>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync()) ids.Add(reader.GetInt32(0));
        return ids;
    }

    private static async Task<Dictionary<TableRef, List<string>>> GetColumnsAsync(NpgsqlConnection source, IReadOnlyCollection<string> excludedSchemas)
    {
        await using var command = new NpgsqlCommand(
            """
            SELECT n.nspname::text, c.relname::text, a.attname::text
            FROM pg_class c
            JOIN pg_namespace n ON n.oid = c.relnamespace
            JOIN pg_attribute a ON a.attrelid = c.oid AND a.attnum > 0 AND NOT a.attisdropped AND a.attgenerated = ''
            WHERE c.relkind IN ('r', 'p')
              AND NOT c.relispartition
              AND n.nspname NOT IN ('pg_catalog', 'information_schema')
              AND n.nspname NOT LIKE 'pg\_%'
              AND NOT (n.nspname = ANY(@excluded))
            ORDER BY n.nspname, c.relname, a.attnum
            """, source);
        command.Parameters.AddWithValue("excluded", excludedSchemas.ToArray());

        var columns = new Dictionary<TableRef, List<string>>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            var table = new TableRef(reader.GetString(0), reader.GetString(1));
            if (!columns.TryGetValue(table, out var list)) columns[table] = list = [];
            list.Add(reader.GetString(2));
        }
        return columns;
    }

    private static async Task<List<Link>> GetForeignKeysAsync(NpgsqlConnection source, IReadOnlyCollection<string> excludedSchemas)
    {
        await using var command = new NpgsqlCommand(
            """
            SELECT cn.nspname::text, c.relname::text, pn.nspname::text, p.relname::text,
                   ARRAY(SELECT a.attname::text FROM unnest(con.conkey) WITH ORDINALITY k(attnum, ord)
                         JOIN pg_attribute a ON a.attrelid = con.conrelid AND a.attnum = k.attnum ORDER BY k.ord),
                   ARRAY(SELECT a.attname::text FROM unnest(con.confkey) WITH ORDINALITY k(attnum, ord)
                         JOIN pg_attribute a ON a.attrelid = con.confrelid AND a.attnum = k.attnum ORDER BY k.ord)
            FROM pg_constraint con
            JOIN pg_class c ON c.oid = con.conrelid
            JOIN pg_namespace cn ON cn.oid = c.relnamespace
            JOIN pg_class p ON p.oid = con.confrelid
            JOIN pg_namespace pn ON pn.oid = p.relnamespace
            WHERE con.contype = 'f'
              AND NOT (cn.nspname = ANY(@excluded))
              AND NOT (pn.nspname = ANY(@excluded))
            """, source);
        command.Parameters.AddWithValue("excluded", excludedSchemas.ToArray());

        var links = new List<Link>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            links.Add(new Link(
                new TableRef(reader.GetString(0), reader.GetString(1)),
                reader.GetFieldValue<string[]>(4),
                new TableRef(reader.GetString(2), reader.GetString(3)),
                reader.GetFieldValue<string[]>(5),
                IsConstraint: true));
        }
        return links;
    }

    private sealed record Link(TableRef Child, string[] ChildColumns, TableRef Parent, string[] ParentColumns, bool IsConstraint);
}
