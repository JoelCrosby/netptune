using Amazon.S3;
using Amazon.S3.Model;

using Microsoft.Extensions.Options;

using Netptune.Core.Storage;
using Netptune.Storage;

namespace Netptune.SeedData;

public sealed class LocalStorageBootstrap : IDisposable
{
    private readonly AmazonS3Client S3Client;
    private readonly S3StorageOptions Options;
    private readonly ILogger<LocalStorageBootstrap> Logger;

    public LocalStorageBootstrap(IOptions<S3StorageOptions> options, ILogger<LocalStorageBootstrap> logger)
    {
        Options = options.Value;
        Logger = logger;
        S3Client = S3ClientFactory.Create(Options);
    }

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        SeedTargetGuard.EnsureLocalStorage(Options.ServiceUrl);

        var existingBuckets = await ListBucketNames(cancellationToken);

        await EnsureBucket(Options.BucketName, existingBuckets, cancellationToken);

        if (!string.IsNullOrWhiteSpace(Options.AuditArchiveBucketName))
        {
            await EnsureBucket(Options.AuditArchiveBucketName, existingBuckets, cancellationToken);
        }

        await ApplyPublicReadPolicy(cancellationToken);
    }

    private async Task<HashSet<string>> ListBucketNames(CancellationToken cancellationToken)
    {
        var response = await S3Client.ListBucketsAsync(cancellationToken);
        var buckets = response.Buckets ?? [];

        return buckets.Select(bucket => bucket.BucketName).ToHashSet(StringComparer.Ordinal);
    }

    private async Task EnsureBucket(string bucketName, HashSet<string> existingBuckets, CancellationToken cancellationToken)
    {
        if (existingBuckets.Contains(bucketName))
        {
            return;
        }

        var request = new PutBucketRequest
        {
            BucketName = bucketName,
        };

        await S3Client.PutBucketAsync(request, cancellationToken);

        Logger.LogInformation("Created local storage bucket {BucketName}", bucketName);
    }

    // RustFS ignores canned ACLs, so the objects production serves publicly are opened up by policy instead.
    private async Task ApplyPublicReadPolicy(CancellationToken cancellationToken)
    {
        var bucketArn = $"arn:aws:s3:::{Options.BucketName}";
        var profilePictures = $"{bucketArn}/{PathConstants.ProfilePicturePath}*";
        var branding = $"{bucketArn}/workspace/*/branding/*";

        var policy = $$"""
            {
              "Version": "2012-10-17",
              "Statement": [
                {
                  "Effect": "Allow",
                  "Principal": { "AWS": ["*"] },
                  "Action": ["s3:GetObject"],
                  "Resource": ["{{profilePictures}}", "{{branding}}"]
                }
              ]
            }
            """;

        var request = new PutBucketPolicyRequest
        {
            BucketName = Options.BucketName,
            Policy = policy,
        };

        await S3Client.PutBucketPolicyAsync(request, cancellationToken);
    }

    public void Dispose()
    {
        S3Client.Dispose();
    }
}
