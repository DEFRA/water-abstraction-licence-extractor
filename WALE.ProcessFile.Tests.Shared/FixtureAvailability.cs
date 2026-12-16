using System.Text.RegularExpressions;
using WALE.ProcessFile.Core.Enums;

namespace WALE.ProcessFile.Tests.Shared;

/// Forgetting to upload a new fixture is invisible to whoever did it: their own run finds the
/// file on disk and stays green while everyone else's fails, so this asks the store instead.
/// Reads names from source, so one a test derives at run time is past it.
public static class FixtureAvailability
{
    private static readonly Regex PdfLiteral = new(
        "\"([^\"\\r\\n]+\\.pdf)\"",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static async Task<FixtureAvailabilityResult> CheckAsync(
        string projectDirectory,
        string pdfFolder,
        FixtureStore store)
    {
        var named = NamesInSource(projectDirectory);

        if (named.Count == 0)
        {
            return FixtureAvailabilityResult.Skip("no fixture names found in the test source");
        }

        List<string> inStore;

        try
        {
            var keys = await FixtureFileService.Raw(store)
                .GetFileNamesWithPrefixAsync(store.Prefix, StorageFolder.Ingress);

            inStore = keys
                .Select(key => key.StartsWith(store.Prefix, StringComparison.Ordinal)
                    ? key[store.Prefix.Length..]
                    : key)
                .ToList();
        }
        catch (Exception exception)
        {
            // No credentials, or no route to the store. Reporting that as a failure would make
            // every build without access red for a reason that is nothing to do with the code.
            return FixtureAvailabilityResult.Skip($"the store could not be listed: {exception.Message}");
        }

        // Either test holds: a name the ingest shaped is a fixture wherever it lives, which is
        // what catches one missing from this machine as well as the store - the case that fails a
        // fresh checkout. A name on this machine was put there deliberately, which catches the
        // hand-named fixtures that WALE's tests use and the ingest shape does not describe.
        var fixtures = named
            .Where(name => IsFixtureName(name) || File.Exists(Path.Combine(pdfFolder, name)))
            .ToList();

        var present = new HashSet<string>(inStore, StringComparer.OrdinalIgnoreCase);

        return new FixtureAvailabilityResult(
            Skipped: false,
            SkipReason: null,
            NamedInSource: named.Count,
            Checked: fixtures.Count,
            InStore: inStore.Count,
            Missing: fixtures.Where(name => !present.Contains(name)).OrderBy(name => name).ToList(),
            Store: store);
    }

    /// "<permit>__<file id>.pdf", as the ingest names them. The file id is a whole guid: a
    /// shorter hex tail belongs to a name a test made up, such as a ProcessRunFile's.
    private static bool IsFixtureName(string name) => FixtureName.IsMatch(name);

    private static readonly Regex FixtureName = new(
        @"^[0-9a-z*/]+__[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}\.pdf$",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static List<string> NamesInSource(string projectDirectory)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var separator = Path.DirectorySeparatorChar;

        foreach (var file in Directory.EnumerateFiles(projectDirectory, "*.cs", SearchOption.AllDirectories))
        {
            if (file.Contains($"{separator}bin{separator}") || file.Contains($"{separator}obj{separator}"))
            {
                continue;
            }

            foreach (Match match in PdfLiteral.Matches(File.ReadAllText(file)))
            {
                var name = match.Groups[1].Value;

                // A path is a subfolder the store does not mirror; a wildcard or a brace is not a name.
                if (!name.Contains('/') && !name.Contains('\\')
                    && !name.Contains('*') && !name.Contains('{'))
                {
                    names.Add(name);
                }
            }
        }

        return names.ToList();
    }
}

public sealed record FixtureAvailabilityResult(
    bool Skipped,
    string? SkipReason,
    int NamedInSource,
    int Checked,
    int InStore,
    IReadOnlyList<string> Missing,
    FixtureStore? Store)
{
    public static FixtureAvailabilityResult Skip(string reason) =>
        new(true, reason, 0, 0, 0, [], null);

    public string Summary =>
        Skipped
            ? $"Skipped - {SkipReason}"
            : $"{NamedInSource} names in source, {Checked} of those asked after, "
              + $"{InStore} under the prefix, {Missing.Count} missing";

    public string FailureMessage =>
        $"{Missing.Count} fixture(s) are named by these tests but are not in the store - upload them "
        + $"to {Store?.Bucket}/{Store?.Prefix} or a checkout without them cannot run: "
        + string.Join(", ", Missing.Take(10));
}
