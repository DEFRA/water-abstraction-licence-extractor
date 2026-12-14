using Npgsql;

internal sealed record ProcessRunInfo(
    int Id,
    string? Name,
    string? Description,
    string DocumentType,
    DateTime? Start,
    DateTime? End,
    string? Status,
    int NumberOfFiles)
{
    public bool IsFinished => End != null;
}

/// <summary>Lists the source's process runs and asks which of them to clone.</summary>
internal static class ProcessRunSelection
{
    public static async Task<List<ProcessRunInfo>> LoadAsync(NpgsqlConnection source)
    {
        await using var command = new NpgsqlCommand(
            """
            SELECT process_run_id, name, description, document_type,
                   start_date_time_utc, end_date_time_utc, status, number_of_files
            FROM public.process_run
            ORDER BY document_type, process_run_id DESC
            """, source);

        var runs = new List<ProcessRunInfo>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            runs.Add(new ProcessRunInfo(
                reader.GetInt32(0),
                reader.IsDBNull(1) ? null : reader.GetString(1),
                reader.IsDBNull(2) ? null : reader.GetString(2),
                reader.GetString(3),
                reader.IsDBNull(4) ? null : reader.GetDateTime(4),
                reader.IsDBNull(5) ? null : reader.GetDateTime(5),
                reader.IsDBNull(6) ? null : reader.GetString(6),
                reader.GetInt32(7)));
        }
        return runs;
    }

    /// <summary>The newest <paramref name="runsPerDocumentType"/> finished runs per document type.</summary>
    public static IReadOnlyList<int> DefaultSelection(IEnumerable<ProcessRunInfo> runs, int runsPerDocumentType) =>
        runs
            // Unfinished runs (abandoned or still running) are hidden by the portal,
            // so they'd use up the quota without showing anything.
            .Where(r => r.IsFinished)
            .GroupBy(r => r.DocumentType)
            .SelectMany(g => g.OrderByDescending(r => r.Id).Take(runsPerDocumentType))
            .Select(r => r.Id)
            .Order()
            .ToList();

    /// <summary>
    /// Asks which runs to clone. Returns null for "all" (a full clone), or null with <paramref name="cancelled"/>
    /// set when there's no interactive input.
    /// </summary>
    public static IReadOnlyList<int>? Prompt(IReadOnlyList<ProcessRunInfo> runs, IReadOnlyList<int>? defaults, bool allowAll, out bool cancelled)
    {
        cancelled = false;
        var defaultSet = defaults?.ToHashSet() ?? [];

        Console.WriteLine();
        Console.WriteLine($"Process runs in source ({runs.Count}), * = default selection:");
        foreach (var group in runs.GroupBy(r => r.DocumentType))
        {
            Console.WriteLine($"  {group.Key}");
            foreach (var run in group)
            {
                var marker = defaultSet.Contains(run.Id) ? "*" : " ";
                var label = run.Name ?? run.Description ?? "";
                var line = $"   {marker} {run.Id,6}  {FormatDate(run.Start)} -> {FormatDate(run.End)}  {run.Status ?? "-",-10} {run.NumberOfFiles,7:N0} files  {label}";
                if (run.IsFinished)
                {
                    Console.WriteLine(line);
                }
                else
                {
                    Console.ForegroundColor = ConsoleColor.DarkGray;
                    Console.WriteLine($"{line}  (unfinished - can't be cloned)");
                    Console.ResetColor();
                }
            }
        }
        Console.WriteLine();

        if (Console.IsInputRedirected)
        {
            Console.WriteLine("Input is redirected; refusing to run without interactive run selection.");
            cancelled = true;
            return null;
        }

        var defaultText = defaults == null ? "all" : defaults.Count == 0 ? "(none)" : string.Join(", ", defaults);
        var options = allowAll ? "all | ids/ranges e.g. 412, 415-418" : "ids/ranges e.g. 412, 415-418";
        var byId = runs.ToDictionary(r => r.Id);

        while (true)
        {
            Console.Write($"Process runs to clone [Enter = {defaultText} | {options}]: ");
            var input = Console.ReadLine();
            if (input == null)
            {
                cancelled = true;
                return null;
            }

            input = input.Trim();
            if (input.Length == 0)
            {
                if (defaults == null)
                {
                    if (allowAll) return null;
                    WriteError("There's no default selection in data-only mode (RUNS_PER_DOCUMENT_TYPE is 0). Enter run ids.");
                    continue;
                }
                if (defaults.Count == 0)
                {
                    WriteError("The default selection is empty (no finished runs). Enter run ids.");
                    continue;
                }
                return defaults;
            }

            if (string.Equals(input, "all", StringComparison.OrdinalIgnoreCase))
            {
                if (allowAll) return null;
                WriteError("'all' isn't available in data-only mode. Enter run ids.");
                continue;
            }

            if (TryParse(input, byId, out var selected, out var error)) return selected;
            WriteError(error);
        }
    }

    private static bool TryParse(string input, IReadOnlyDictionary<int, ProcessRunInfo> byId, out IReadOnlyList<int> selected, out string error)
    {
        var ids = new SortedSet<int>();
        selected = [];
        error = "";

        foreach (var token in input.Split([',', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var dash = token.IndexOf('-', 1);
            if (dash > 0)
            {
                if (!int.TryParse(token[..dash], out var from) || !int.TryParse(token[(dash + 1)..], out var to) || from > to)
                {
                    error = $"'{token}' isn't a valid range.";
                    return false;
                }
                // A range only takes the finished runs that exist within it.
                ids.UnionWith(byId.Values.Where(r => r.Id >= from && r.Id <= to && r.IsFinished).Select(r => r.Id));
                continue;
            }

            if (!int.TryParse(token, out var id))
            {
                error = $"'{token}' isn't a run id.";
                return false;
            }
            if (!byId.TryGetValue(id, out var run))
            {
                error = $"Run {id} doesn't exist in the source.";
                return false;
            }
            if (!run.IsFinished)
            {
                error = $"Run {id} is unfinished and can't be cloned.";
                return false;
            }
            ids.Add(id);
        }

        if (ids.Count == 0)
        {
            error = "No finished runs were selected.";
            return false;
        }

        selected = ids.ToList();
        return true;
    }

    private static string FormatDate(DateTime? value) => value?.ToString("yyyy-MM-dd HH:mm") ?? "        -       ";

    private static void WriteError(string message)
    {
        Console.ForegroundColor = ConsoleColor.Red;
        Console.WriteLine($"  {message}");
        Console.ResetColor();
    }
}
