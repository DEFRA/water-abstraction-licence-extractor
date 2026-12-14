using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.Configuration;

namespace WRADI.Services.WrInspectionReport.Tests.Config;

public static class TestConfig
{
    [field: AllowNull, MaybeNull]
    private static IConfigurationRoot Config
    {
        get
        {
            if (field != null)
            {
                return field;
            }

            field = new ConfigurationBuilder()
                .AddUserSecrets(typeof(TestConfig).Assembly)
                .Build();

            return field;
        }
    }

    [field: AllowNull, MaybeNull]
    public static string PdfFolder
    {
        get
        {
            if (field != null)
            {
                return field;
            }

            field = Config["PdfFolder"]
                ?? throw new InvalidOperationException(
                    "PdfFolder user secret not set for WRADI.Services.WrInspectionReport.Tests. " +
                    "Run: dotnet user-secrets set PdfFolder \"<path>\" --project WRADI.Services.WrInspectionReport.Tests");

            return field;
        }
    }

    // Only needed for the opt-in table-based grid extraction golden-set run
    // (Wr51GroundTruthAccuracyTests) - null (not thrown) when unset, so every other test in
    // this project is unaffected by whether these are configured.
    [field: AllowNull, MaybeNull]
    public static string? AiServicesEndpoint => field ??= Config["AiServicesEndpoint"];

    [field: AllowNull, MaybeNull]
    public static string? AiServicesKey => field ??= Config["AiServicesKey"];

    // The fixture PDFs are not in the repository. PdfFolder says where they are kept; these say
    // where to fetch one that is not there yet.
    [field: AllowNull, MaybeNull]
    public static string FixtureBucket
    {
        get
        {
            if (field != null)
            {
                return field;
            }

            field = Config["FixtureS3BucketName"] ?? "wradi-s3-ingress-dev";
            return field;
        }
    }

    [field: AllowNull, MaybeNull]
    public static string FixtureBucketRegion
    {
        get
        {
            if (field != null)
            {
                return field;
            }

            field = Config["FixtureS3Region"] ?? "eu-west-2";
            return field;
        }
    }

    // Left unset locally, where the default credential chain picks up an `aws login` SSO session.
    // Set them where that chain has nothing to find and the caller must pass keys itself.
    // "Cache/" is the extraction cache the integration tests read and write. Point this at an
    // empty folder for a cold run - the populated one is hundreds of megabytes and expensive to
    // rebuild, since filling it again means paying for OCR a second time.
    // The environment variable comes first so one run can go cold without touching secrets.
    public static string CacheFolder =>
        Environment.GetEnvironmentVariable("CacheFolder") ?? Config["CacheFolder"] ?? "Cache/";

    // Fixtures sit under their own prefix in a bucket that also holds the real ingress files.
    public static string FixtureS3Prefix => Config["FixtureS3Prefix"] ?? "TestLicences/";

    public static string? FixtureS3AccessKey => Config["FixtureS3AccessKey"];

    public static string? FixtureS3SecretKey => Config["FixtureS3SecretKey"];

    public static string? FixtureS3SessionToken => Config["FixtureS3SessionToken"];
}
