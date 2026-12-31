using WALE.Api.ModelBinding;
using WALE.ProcessFile.Services.Services;
using System.IO.Compression;
using Microsoft.AspNetCore.ResponseCompression;
using Scalar.AspNetCore;
using WALE.Api.Areas.BFF.Models;
using WALE.Api.Areas.BFF.SignalR;
using WALE.Api.Interfaces;
using WALE.Api.Services;
using WALE.ProcessFile.Core.Interfaces;
using WALE.ProcessFile.Database.PostgreSQL;
using WALE.ProcessFile.Services.AwsS3;
using WALE.ProcessFile.Services.AwsSqs;
using WALE.ProcessFile.Services.Cache;
using WALE.ProcessFile.Services.Docnet;
using WALE.ProcessFile.Services.Output;
using WALE.ProcessFile.Services.PdfPig;
using WRADI.Core.AbstractionLicence.Interfaces;
using WRADI.Database.PostgreSQL.AbstractionLicence;
using WRADI.Database.PostgreSQL.WrInspectionReport;
using WRADI.Services.Cache.AbstractionLicence;
using WRADI.Services.Cache.WrInspectionReport;
using WRADI.Services.Cache.WrInspectionReport.Interfaces;
using WRADI.Services.Output.AbstractionLicence;

var builder = WebApplication.CreateBuilder(args);
builder.Configuration.AddUserSecrets<Program>();

builder.Services.AddResponseCompression(options =>
{
    options.EnableForHttps = true;
    options.Providers.Add<BrotliCompressionProvider>();
    options.Providers.Add<GzipCompressionProvider>();
});

builder.Services.Configure<BrotliCompressionProviderOptions>(options =>
{
    options.Level = CompressionLevel.Fastest;
});

builder.Services.Configure<GzipCompressionProviderOptions>(options =>
{
    options.Level = CompressionLevel.Fastest;
});

builder.Services.AddOutputCache();
builder.Services.AddSignalR();

ConfigureServices(builder.Services, builder.Configuration);

var app = builder.Build();

if (true || app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference();
}

app.UseHttpsRedirection();

app.UseCors();
app.UseResponseCaching();
app.UseResponseCompression();
app.UseOutputCache();
app.MapControllers();
app.MapHealthChecks("/healthz");
app.MapHub<ProcessHub>("/notificationshub/process");
app.Run();

return;

static void ConfigureServices(IServiceCollection services, IConfigurationRoot config)
{
    services.AddResponseCaching();
    services.AddControllers(options =>
        options.ModelBinderProviders.Insert(0, new DateOnlyModelBinderProvider()));
    services.AddOpenApi();
    services.AddHealthChecks();
    services.AddMemoryCache();

    services.AddCors(options =>
    {
        options.AddDefaultPolicy(policy =>
        {
            policy
                .WithOrigins(
                    "https://wli-portal-dev.aws-int.defra.cloud",
                    "http://localhost:5173"
                )
                .AllowAnyHeader()
                .AllowAnyMethod()
                .AllowCredentials()
                .WithExposedHeaders(
                    "Content-Disposition",
                    "X-Has-More");
        });
    });

    var dbHost = config.GetValue<string>("POSTGRESQL_HOST")
        ?? throw new InvalidOperationException("POSTGRESQL_HOST connection string not configured");
    var dbPort = int.Parse(config.GetValue<string>("POSTGRESQL_PORT")
        ?? throw new InvalidOperationException("POSTGRESQL_PORT connection string not configured"));
    var dbDatabaseName = config.GetValue<string>("POSTGRESQL_DBNAME")
        ?? throw new InvalidOperationException("POSTGRESQL_DBNAME connection string not configured");
    var dbUsername = config.GetValue<string>("POSTGRESQL_USERNAME")
        ?? throw new InvalidOperationException("POSTGRESQL_USERNAME connection string not configured");
    var dbPassword = config.GetValue<string>("POSTGRESQL_PASSWORD")
        ?? throw new InvalidOperationException("POSTGRESQL_PASSWORD connection string not configured");
    
    var awsRegionName = config.GetValue<string>("AwsRegionName")
        ?? config.GetValue<string>("AwsS3RegionName")
        ?? throw new NullReferenceException("AwsRegionName");
    var s3IngressBucketName = config.GetValue<string>("AwsS3BucketName")
        ?? throw new NullReferenceException("AwsS3BucketName");
    var s3AssetsBucketName = config.GetValue<string>("AwsS3AssetsBucketName")
        ?? s3IngressBucketName.Replace("ingress", "assets");
    var s3LicenceFinderBucketName = config.GetValue<string>("AwsS3LicenceFinderBucketName")
                             ?? s3IngressBucketName.Replace("ingress", "licencefiles");
    var awsAccessKey = config.GetValue<string>("AwsAccessKey");
    var awsSecretKey = config.GetValue<string>("AwsSecretKey");
    var awsSessionToken = config.GetValue<string>("AwsSessionToken");

    // SQS and S3 are not necessarily in the same AWS account, so SQS takes its own credentials when
    // supplied. Resolved as a whole set rather than key by key: an override access key paired with
    // the shared session token is a credential for neither account, and long-term keys (AKIA) have
    // no session token at all, so an absent one must mean absent rather than "inherit".
    var awsSqsRegionName = config.GetValue<string>("AwsSqsRegionName") ?? awsRegionName;
    var awsSqsAccessKey = config.GetValue<string>("AwsSqsAccessKey");

    var (awsSqsSecretKey, awsSqsSessionToken) = string.IsNullOrEmpty(awsSqsAccessKey)
        ? (awsSecretKey, awsSessionToken)
        : (config.GetValue<string>("AwsSqsSecretKey"), config.GetValue<string>("AwsSqsSessionToken"));

    awsSqsAccessKey = string.IsNullOrEmpty(awsSqsAccessKey) ? awsAccessKey : awsSqsAccessKey;
    
    // Nothing here reads the match table, and matches_result holds the same data, so writing it can be turned off
    var saveToMatchTable = config.GetValue<bool?>("SaveToMatchTable") ?? false;

    services
        .AddPostgreSqlServices(dbHost, dbPort, dbDatabaseName, dbUsername, dbPassword)
        .AddAbstractionLicencePostgreSqlServices()
        .AddWrInspectionReportPostgreSqlServices()
        .AddAwsS3Services(
            awsRegionName,
            s3IngressBucketName,
            s3AssetsBucketName,
            s3LicenceFinderBucketName,
            awsAccessKey,
            awsSecretKey,
            awsSessionToken)
        .AddTransient<IImageService>(_ => new S3ImageService(
            awsRegionName,
            s3AssetsBucketName,
            awsAccessKey,
            awsSecretKey,
            awsSessionToken))
        .AddAwsSqsServices(
            awsSqsRegionName,
            awsSqsAccessKey,
            awsSqsSecretKey,
            awsSqsSessionToken)
        .AddTransient<IOutputService>(provider =>
            ActivatorUtilities.CreateInstance<DatabaseOutputService>(provider, saveToMatchTable))
        .AddTransient<IAbstractionLicenceOutputService, DatabaseAbstractionLicenceOutputService>()
        .AddTransient<ICacheService, DatabaseCacheService>()
        .AddTransient<IDocumentTextService, DocumentTextService>()
        .AddTransient<IInspectionReportFinderCacheService, DatabaseInspectionReportFinderCacheService>()
        .AddTransient<IAbstractionLicenceCacheService, DatabaseAbstractionLicenceCacheService>()
        .AddTransient<ILicenceListItemModelService, LicenceListItemModelService>()
        .AddTransient<IUiProcessRunService, UiProcessRunService>()
        .AddTransient<ILicenceEstateExportService, LicenceEstateExportService>()
        .AddTransient<ILicenceEstateExportRunner, LicenceEstateExportRunner>()
        .AddTransient<IThumbnailUrlService, ThumbnailUrlService>()
        .AddTransient<ILicenceRunComparisonService, LicenceRunComparisonService>()
        .AddTransient<ILicenceListRepository, DatabaseAbstractionLicenceOutputService>()
        .AddTransient<INoOcrDataExtractorService, PdfPigNoOcrDataExtractorService>()
        .AddTransient<INoOcrPdfDocumentService, PdfPigNoOcrPdfDocumentService>()
        .AddTransient<INoOcrAlternativePdfDocumentService, DocnetNoOcrAlternativePdfDocumentService>()
        .Configure<VerificationConfig>(options =>
        {
            options.PostgresqlHost = dbHost;
        });
}