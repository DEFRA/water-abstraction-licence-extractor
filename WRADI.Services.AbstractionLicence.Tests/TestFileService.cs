using WALE.ProcessFile.Core.Interfaces;
using WALE.ProcessFile.Tests.Fixtures;
using WRADI.Services.AbstractionLicence.Tests.Config;

namespace WRADI.Services.AbstractionLicence.Tests;

/// This project's own view of the shared fixture store: the bucket details come from user secrets,
/// which resolve against the calling assembly and so cannot be read from the shared project.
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
