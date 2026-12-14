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
    /// A test that reads the fixture's path directly needs it on disk, which a fetch is what
    /// puts it there. Returns false when it is in neither place, so the caller can keep its own
    /// message rather than failing on an open.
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

    /// The store on its own, with no local folder in front of it. A check that an upload has
    /// happened has to ask the store directly: through the local-first service it would find the
    /// file on the machine that forgot to upload it and report everything as fine.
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
                // Null unless configured, and AwsS3FileService then builds its client on the
                // default credential chain - an `aws login` SSO session locally, or whatever a
                // runner's own AWS setup has put in the environment.
                TestConfig.FixtureS3AccessKey,
                TestConfig.FixtureS3SecretKey,
                TestConfig.FixtureS3SessionToken),
            TestConfig.FixtureS3Prefix);
    }
}
