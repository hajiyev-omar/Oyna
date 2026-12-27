using System.Net;
using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Common.Files;

/// <summary>
/// Section <c>Files</c>: an S3-compatible storage (SeaweedFS in docker-compose). The keys are secrets outside Development:
/// environment variables only. The bucket is private and is created with the storage, not by the app.
/// </summary>
public sealed class FileStorageOptions
{
    public const string SectionName = "Files";

    /// <summary>The key of docker-compose.yml. It is in the public repo, so the app refuses it outside Development.</summary>
    public const string DevelopmentAccessKey = "oyna_dev";

    public string Endpoint { get; set; } = string.Empty;

    public string Bucket { get; set; } = string.Empty;

    public string AccessKey { get; set; } = string.Empty;

    public string SecretKey { get; set; } = string.Empty;

    public string Region { get; set; } = "us-east-1";
}

public static class FileStorageRegistration
{
    public static IServiceCollection AddFileStorage(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<FileStorageOptions>()
            .Bind(configuration.GetSection(FileStorageOptions.SectionName))
            .Validate(
                o => Uri.TryCreate(o.Endpoint, UriKind.Absolute, out _) && o.Bucket.Length > 0
                     && o.AccessKey.Length > 0 && o.SecretKey.Length > 0,
                "Files:Endpoint, Files:Bucket, Files:AccessKey and Files:SecretKey are required.")
            .Validate<IHostEnvironment>(
                (o, environment) => environment.IsDevelopment() || o.AccessKey != FileStorageOptions.DevelopmentAccessKey,
                "Files:AccessKey is the public development key. Set real keys in environment variables.")
            .ValidateOnStart();

        services.AddSingleton<IAmazonS3>(provider =>
        {
            var options = provider.GetRequiredService<IOptions<FileStorageOptions>>().Value;
            return new AmazonS3Client(
                new BasicAWSCredentials(options.AccessKey, options.SecretKey),
                new AmazonS3Config
                {
                    ServiceURL = options.Endpoint,
                    AuthenticationRegion = options.Region,
                    ForcePathStyle = true,   // one host for every bucket: no wildcard DNS for the storage
                    RequestChecksumCalculation = RequestChecksumCalculation.WHEN_REQUIRED,
                    ResponseChecksumValidation = ResponseChecksumValidation.WHEN_REQUIRED,
                    Timeout = TimeSpan.FromSeconds(30),
                    MaxErrorRetry = 2,
                });
        });
        services.AddSingleton<IFileStorage, S3FileStorage>();
        return services;
    }
}

internal sealed class S3FileStorage(IAmazonS3 s3, IOptions<FileStorageOptions> options) : IFileStorage
{
    private readonly string _bucket = options.Value.Bucket;

    public async Task SaveAsync(
        string key, ReadOnlyMemory<byte> content, string contentType, CancellationToken cancellationToken)
    {
        using var stream = new MemoryStream(content.ToArray(), writable: false);
        await SaveAsync(key, stream, contentType, cancellationToken);
    }

    public Task SaveAsync(string key, Stream content, string contentType, CancellationToken cancellationToken) =>
        s3.PutObjectAsync(
            new PutObjectRequest
            {
                BucketName = _bucket, Key = key, InputStream = content, ContentType = contentType, AutoCloseStream = false,
            },
            cancellationToken);

    public async Task<Stream?> OpenAsync(string key, CancellationToken cancellationToken)
    {
        try
        {
            var response = await s3.GetObjectAsync(_bucket, key, cancellationToken);
            return response.ResponseStream;
        }
        catch (AmazonS3Exception ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }
    }

    public Task DeleteAsync(string key, CancellationToken cancellationToken) =>
        s3.DeleteObjectAsync(_bucket, key, cancellationToken);
}
