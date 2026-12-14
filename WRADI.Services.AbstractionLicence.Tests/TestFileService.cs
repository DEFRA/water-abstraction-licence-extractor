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
