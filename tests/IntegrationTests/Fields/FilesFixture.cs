using System.Security.Cryptography;
using Amazon.S3;
using Amazon.S3.Model;
using Common.Files;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace IntegrationTests.Fields;

/// <summary>A real SeaweedFS with a private bucket, the same image as in docker-compose.yml.</summary>
public sealed class FilesFixture : IAsyncLifetime
{
    private const ushort Port = 8333;
    private const string Bucket = "oyna-test";

    private readonly string _accessKey = Convert.ToHexString(RandomNumberGenerator.GetBytes(8));
    private readonly string _secretKey = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
    private readonly IContainer _container;
    private ServiceProvider _services = null!;

    public FilesFixture() =>
        _container = new ContainerBuilder("chrislusf/seaweedfs:4.59")
            .WithEnvironment("AWS_ACCESS_KEY_ID", _accessKey)
            .WithEnvironment("AWS_SECRET_ACCESS_KEY", _secretKey)
            .WithEnvironment("S3_BUCKET", Bucket)
            .WithPortBinding(Port, assignRandomHostPort: true)
            .WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(r => r.ForPort(Port).ForPath("/healthz")))
            .Build();

    public string BucketUrl => $"{Endpoint}/{Bucket}";

    internal Dictionary<string, string?> Settings => new()
    {
        ["Files:Endpoint"] = Endpoint,
        ["Files:Bucket"] = Bucket,
        ["Files:AccessKey"] = _accessKey,
        ["Files:SecretKey"] = _secretKey,
    };

    private string Endpoint => $"http://{_container.Hostname}:{_container.GetMappedPublicPort(Port)}";

    private IAmazonS3 S3 => _services.GetRequiredService<IAmazonS3>();

    public async Task InitializeAsync()
    {
        await _container.StartAsync();
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(Settings).Build();
        _services = new ServiceCollection()
            .AddSingleton<IHostEnvironment>(new HostingEnvironment())
            .AddFileStorage(configuration)
            .BuildServiceProvider();

        // The bucket appears a moment after the server answers.
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                await KeysAsync(string.Empty);
                return;
            }
            catch (AmazonS3Exception) when (attempt < 50)
            {
                await Task.Delay(200);
            }
        }
    }

    public async Task<string[]> KeysAsync(string prefix)
    {
        var response = await S3.ListObjectsV2Async(new ListObjectsV2Request { BucketName = Bucket, Prefix = prefix });
        return [.. (response.S3Objects ?? []).Select(o => o.Key)];
    }

    public async Task DisposeAsync()
    {
        await _services.DisposeAsync();
        await _container.DisposeAsync();
    }

    private sealed class HostingEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Testing";

        public string ApplicationName { get; set; } = "Tests";

        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;

        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } =
            new Microsoft.Extensions.FileProviders.NullFileProvider();
    }
}
