using System.Runtime.CompilerServices;
using WALE.ProcessFile.Tests.Fixtures;
using WRADI.Services.WrInspectionReport.Tests.Config;
using Xunit;
using Xunit.Abstractions;

namespace WRADI.Services.WrInspectionReport.Tests;

public class FixtureAvailabilityTests(ITestOutputHelper testOutputHelper)
{
    [Fact]
    public async Task EveryFixtureNamedInTheseTestsIsInTheStore()
    {
        var result = await FixtureAvailability.CheckAsync(
            ProjectDirectory(),
            TestConfig.PdfFolder,
            TestFileService.Store);

        testOutputHelper.WriteLine(result.Summary);

        foreach (var name in result.Missing)
        {
            testOutputHelper.WriteLine($"  missing: {name}");
        }

        Assert.True(result.Missing.Count == 0, result.FailureMessage);
    }

    // Resolved at compile time: the tests run from bin, which cannot see the source.
    private static string ProjectDirectory([CallerFilePath] string callerFilePath = "") =>
        Path.GetDirectoryName(callerFilePath)!;
}
