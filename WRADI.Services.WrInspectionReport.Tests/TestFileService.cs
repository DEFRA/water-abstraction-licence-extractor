using WALE.ProcessFile.Core.Interfaces;
using WALE.ProcessFile.Tests.Shared;
using WRADI.Services.WrInspectionReport.Tests.Config;

namespace WRADI.Services.WrInspectionReport.Tests;

public static class TestFileService
{
    public static FixtureStore Store { get; } = new(
        TestConfig.FixtureBucketRegion,
        TestConfig.FixtureBucket,
        TestConfig.FixtureS3Prefix,
        TestConfig.FixtureS3AccessKey,
        TestConfig.FixtureS3SecretKey,
        TestConfig.FixtureS3SessionToken);

    public static IFileService For(string pdfFolder) => FixtureFileService.For(pdfFolder, Store);

    public static Task<bool> TryEnsureLocalAsync(string pdfFolder, string fileName) =>
        FixtureFileService.TryEnsureLocalAsync(pdfFolder, fileName, Store);
}
