using WALE.ProcessFile.Core.Interfaces;
using WALE.ProcessFile.Services.AwsS3;
using WALE.ProcessFile.Services.Services;
using WRADI.Services.WrInspectionReport.Tests.Config;

namespace WRADI.Services.WrInspectionReport.Tests;

/// The fixture PDFs are not in the repository, so a checkout alone cannot run the integration
/// tests. This serves whatever is in the local folder and fetches the rest from the ingress
/// bucket once, which needs AWS credentials only until the folder has caught up.
public static class TestFileService
{
    /// A test that reads the fixture's path directly needs it on disk, and fetching is what puts
    /// it there. False when it is in neither place, so the caller keeps its own message.
    public static async Task<bool> TryEnsureLocalAsync(string pdfFolder, string fileName)
    {
        var path = Path.Combine(pdfFolder, fileName);

        if (File.Exists(path))
        {
            return true;
        }

        try
        {
            await using var stream = await For(pdfFolder).GetFileAsStreamAsync(fileName, false);
        }
        catch (FileNotFoundException)
        {
            return false;
        }

        return File.Exists(path);
    }

    /// The store alone, no local folder in front. A check that an upload happened has to ask the
    /// store: through the local-first service it would find the file on the machine that forgot.
    public static IFileService Store()
    {
        return new AwsS3FileService(
            TestConfig.FixtureBucketRegion,
            TestConfig.FixtureBucket,
            TestConfig.FixtureBucket,
            TestConfig.FixtureBucket,
            TestConfig.FixtureS3AccessKey,
            TestConfig.FixtureS3SecretKey,
            TestConfig.FixtureS3SessionToken);
    }

    public static IFileService For(string pdfFolder)
    {
        return new LocalFirstFileService(
            pdfFolder,
            new AwsS3FileService(
                TestConfig.FixtureBucketRegion,
                TestConfig.FixtureBucket,
                TestConfig.FixtureBucket,
                TestConfig.FixtureBucket,
                TestConfig.FixtureS3AccessKey,
                TestConfig.FixtureS3SecretKey,
                TestConfig.FixtureS3SessionToken),
            TestConfig.FixtureS3Prefix);
    }
}
