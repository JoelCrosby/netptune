using Amazon;
using Amazon.S3;

namespace Netptune.Storage;

public static class S3ClientFactory
{
    public static AmazonS3Client Create(S3StorageOptions options)
    {
        if (!options.HasServiceUrl)
        {
            var region = RegionEndpoint.GetBySystemName(options.Region);

            return new AmazonS3Client(options.AccessKeyId, options.SecretAccessKey, region);
        }

        var config = new AmazonS3Config
        {
            ServiceURL = options.ServiceUrl,
            ForcePathStyle = options.ForcePathStyle,
            AuthenticationRegion = options.Region,
        };

        return new AmazonS3Client(options.AccessKeyId, options.SecretAccessKey, config);
    }
}
