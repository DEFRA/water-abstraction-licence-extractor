using System.Text.RegularExpressions;
using WALE.ProcessFile.Core.Enums;

namespace WALE.ProcessFile.Tests.Fixtures;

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

        // Only what is in the fixture folder. A name on this machine was put there deliberately,
        // so its absence from the store is a forgotten upload; a name in neither place is a
        // synthetic string, and one only in a subfolder belongs to a set the store does not mirror.
        var local = named
            .Where(name => File.Exists(Path.Combine(pdfFolder, name)))
            .ToList();

        var present = new HashSet<string>(inStore, StringComparer.OrdinalIgnoreCase);

        return new FixtureAvailabilityResult(
            Skipped: false,
            SkipReason: null,
            NamedInSource: named.Count,
            InFixtureFolder: local.Count,
            InStore: inStore.Count,
            Missing: local.Where(name => !present.Contains(name)).OrderBy(name => name).ToList(),
            Store: store);
    }

    private static List<string> NamesInSource(string projectDirectory)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var separator = Path.DirectorySeparatorChar;

        foreach (var file in Directory.EnumerateFiles(projectDirectory, "*.cs", SearchOption.AllDirectories))
        {
            // bin and obj hold generated copies.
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
    int InFixtureFolder,
    int InStore,
    IReadOnlyList<string> Missing,
    FixtureStore? Store)
{
    public static FixtureAvailabilityResult Skip(string reason) =>
        new(true, reason, 0, 0, 0, [], null);

    public string Summary =>
        Skipped
            ? $"Skipped - {SkipReason}"
            : $"{NamedInSource} named in source, {InFixtureFolder} of those in the fixture folder, "
              + $"{InStore} under the prefix, {Missing.Count} missing";

    public string FailureMessage =>
        $"{Missing.Count} fixture(s) are named by these tests but are not in the store - upload them "
        + $"to {Store?.Bucket}/{Store?.Prefix} or a checkout without them cannot run: "
        + string.Join(", ", Missing.Take(10));
}
