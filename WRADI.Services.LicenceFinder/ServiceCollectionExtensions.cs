using System.Net;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using WRADI.Services.LicenceFinder.Implementations;
using WRADI.Services.LicenceFinder.Rules;
using WALE.ProcessFile.Core.Interfaces;
using WALE.ProcessFile.Services.AwsS3;

namespace WRADI.Services.LicenceFinder;

/// <summary>
/// Extension methods for configuring LicenceFinder services in the dependency injection container
/// </summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers all LicenceFinder services and dependencies
    /// </summary>
    /// <param name="services">The service collection to add services to</param>
    /// <param name="configuration">configuration.</param>
    /// <returns>The service collection for chaining</returns>
    public static IServiceCollection AddLicenceFinderServices(this IServiceCollection services, IConfiguration configuration)
    {
        // Register core services
        services.AddScoped<ILicenceFileProcessor, LicenceFileProcessor>();
        services.AddScoped<IReadExtract, FileReadExtractService>();
        services.AddScoped<ILicenceFileFinder, LicenceFileFinder>();
        services.AddScoped<IGeneralApiClient, GeneralApiClient>();
       
        services.AddHttpClient("GeneralApi", (_, client) =>
            {

                var apiBaseUrl = configuration["ApiBaseUrl"]
                                 ?? throw new InvalidOperationException("ApiBaseUrl is missing.");

                client.BaseAddress = new Uri(apiBaseUrl);
            })
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
            {
                AutomaticDecompression =
                    DecompressionMethods.GZip | DecompressionMethods.Deflate
            });

        services.AddTransient<IGeneralApiClient, GeneralApiClient>();
        // Register all matching rules
        services.AddScoped<ILicenceMatchingRule, ManualFolderPermitDocumentMatchRule>();
        services.AddScoped<ILicenceMatchingRule, ManualFolderFileNameMatchRule>();
        services.AddScoped<ILicenceMatchingRule, ApplicationOrRootFolderMatchRule>();
        services.AddScoped<ILicenceMatchingRule, ManualFolderApplicationOrRootFolderMatchRule>();
        services.AddScoped<ILicenceMatchingRule, PermitDocumentMatchRule>();
        services.AddScoped<ILicenceMatchingRule, FileNamePatternMatchRule>();

        var awsRegionName = configuration.GetValue<string>("AwsRegionName")
                            ?? configuration.GetValue<string>("AwsS3RegionName")
                            ?? throw new NullReferenceException("AwsRegionName");
        var s3IngressBucketName = configuration.GetValue<string>("AwsS3BucketName")
                                  ?? throw new NullReferenceException("AwsS3BucketName");
        var s3AssetsBucketName = configuration.GetValue<string>("AwsS3AssetsBucketName")
                                 ?? s3IngressBucketName.Replace("ingress", "assets");
        
        var s3LicenceFinderBucketName = configuration.GetValue<string>("AwsS3LicenceFinderBucketName")
                                        ?? s3IngressBucketName.Replace("ingress", "licencefiles");
        var awsAccessKey = configuration.GetValue<string>("AwsAccessKey");
        var awsSecretKey = configuration.GetValue<string>("AwsSecretKey");
        var awsSessionToken = configuration.GetValue<string>("AwsSessionToken");
        
        services.AddAwsS3Services(
            awsRegionName,
            s3IngressBucketName,
            s3AssetsBucketName,
            s3LicenceFinderBucketName,
            awsAccessKey,
            awsSecretKey,
            awsSessionToken);

        return services;
    }
}