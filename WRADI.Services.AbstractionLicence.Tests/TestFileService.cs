using WALE.ProcessFile.Core.Interfaces;
using WALE.ProcessFile.Services.AwsS3;
using WALE.ProcessFile.Services.Services;
using WRADI.Services.AbstractionLicence.Tests.Config;

namespace WRADI.Services.AbstractionLicence.Tests;

/// The fixture PDFs are not in the repository, so a checkout alone cannot run the integration
/// tests. This serves whatever is in the local folder and fetches the rest from the ingress
/// bucket once, which needs AWS credentials only until the folder has caught up.
public static class TestFileService
{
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
