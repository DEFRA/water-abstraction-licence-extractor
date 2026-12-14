using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using WALE.ProcessFile.Core.Enums;
using WRADI.Services.WrInspectionReport.Tests.Config;
using Xunit;
using Xunit.Abstractions;

namespace WRADI.Services.WrInspectionReport.Tests;

/// Forgetting to upload a new fixture is invisible to whoever did it: their own run finds the
/// file on disk and stays green while everyone else's fails, so this asks the store instead.
/// Reads names from source, so one a test derives at run time is past it.
public class FixtureAvailabilityTests(ITestOutputHelper testOutputHelper)
{
    private static readonly Regex PdfLiteral = new(
        "\"([^\"\\r\\n]+\\.pdf)\"",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    [Fact]
    public async Task EveryFixtureNamedInTheseTestsIsInTheStore()
    {
        var names = FixtureNamesInSource();

        if (names.Count == 0)
        {
            testOutputHelper.WriteLine("Skipped - no fixture names found in the test source");
            return;
        }

        List<string> inStore;

        try
        {
            var keys = await TestFileService.Store()
                .GetFileNamesWithPrefixAsync(TestConfig.FixtureS3Prefix, StorageFolder.Ingress);

            inStore = keys
                .Select(key => key.StartsWith(TestConfig.FixtureS3Prefix, StringComparison.Ordinal)
                    ? key[TestConfig.FixtureS3Prefix.Length..]
                    : key)
                .ToList();
        }
        catch (Exception exception)
        {
            // No credentials, or no route to the store. Reporting that as a failure would make
            // every build without AWS access red for a reason that is nothing to do with the code.
            testOutputHelper.WriteLine($"Skipped - the store could not be listed: {exception.Message}");
            return;
        }

        var present = new HashSet<string>(inStore, StringComparer.OrdinalIgnoreCase);

        // Only what is in the fixture folder. A name on this machine was put there deliberately,
        // so its absence from the store is a forgotten upload; a name in neither place is a
        // synthetic string, and one only in a subfolder belongs to a set the store does not mirror.
        var local = names
            .Where(name => File.Exists(Path.Combine(TestConfig.PdfFolder, name)))
            .ToList();

        var missing = local.Where(name => !present.Contains(name)).OrderBy(name => name).ToList();

        testOutputHelper.WriteLine(
            $"{names.Count} named in source, {local.Count} of those in the fixture folder, "
            + $"{inStore.Count} under the prefix, {missing.Count} missing");

        foreach (var name in missing)
        {
            testOutputHelper.WriteLine($"  missing: {name}");
        }

        Assert.True(
            missing.Count == 0,
            $"{missing.Count} fixture(s) are named by these tests but are not in the store - upload them to "
            + $"{TestConfig.FixtureBucket}/{TestConfig.FixtureS3Prefix} or a checkout without them cannot run: "
            + string.Join(", ", missing.Take(10)));
    }

    private static List<string> FixtureNamesInSource()
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var file in Directory.EnumerateFiles(ProjectDirectory(), "*.cs", SearchOption.AllDirectories))
        {
            // bin and obj hold generated copies; this file's own example strings are not fixtures.
            if (file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")
                || file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                || Path.GetFileName(file) == $"{nameof(FixtureAvailabilityTests)}.cs")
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

    // Resolved at compile time: the tests run from bin, which cannot see the source.
    private static string ProjectDirectory([CallerFilePath] string callerFilePath = "")
    {
        return Path.GetDirectoryName(callerFilePath)!;
    }
}
