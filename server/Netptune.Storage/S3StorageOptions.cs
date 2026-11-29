using System.ComponentModel.DataAnnotations;

namespace Netptune.Storage;

public class S3StorageOptions
{
    public const string SectionName = "Storage:S3";

    [Required]
    public string BucketName { get; set; } = null!;

    [Required]
    public string Region { get; set; } = null!;

    [Required]
    public string AccessKeyId { get; set; } = null!;

    [Required]
    public string SecretAccessKey { get; set; } = null!;

    public string? AuditArchiveBucketName { get; set; }

    public string? ServiceUrl { get; set; }

    public bool ForcePathStyle { get; set; }

    public bool HasServiceUrl => !string.IsNullOrWhiteSpace(ServiceUrl);

    public Uri? ServiceUri
    {
        get
        {
            var isAbsolute = Uri.TryCreate(ServiceUrl, UriKind.Absolute, out var uri);

            return isAbsolute ? uri : null;
        }
    }

    public bool HasHttpServiceUrl
    {
        get
        {
            var uri = ServiceUri;
            var isHttp = uri is not null && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);

            return isHttp;
        }
    }

    // CloudFront only fronts the AWS bucket, so its URLs would point somewhere a custom endpoint never serves.
    public bool CombinesCloudFrontWithServiceUrl => CloudFront.IsEnabled && HasServiceUrl;

    public CloudFrontOptions CloudFront { get; set; } = new();
}
