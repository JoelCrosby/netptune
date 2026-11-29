namespace Netptune.SeedData.Files;

public static class SeedAssets
{
    public static readonly SeedAssetFile BoardOverview = new("Screenshots", "board-overview.png", "image/png");

    public static readonly SeedAssetFile LatencyDashboard = new("Screenshots", "latency-dashboard.png", "image/png");

    public static readonly SeedAssetFile CheckoutError = new("Screenshots", "checkout-error.png", "image/png");

    public static readonly SeedAssetFile IdempotencySpec = new("Documents", "payments-idempotency-spec.pdf", "application/pdf");

    public static readonly SeedAssetFile LoadTestResults = new("Documents", "rate-limit-load-test.csv", "text/csv");

    public static readonly SeedAssetFile GatewayLog = new("Documents", "gateway-timeouts.txt", "text/plain");

    public static SeedAssetFile Logo(string workspaceSlug) => new("Logos", $"{workspaceSlug}.png", "image/png");

    public static SeedAssetFile Avatar(string firstname) => new("Avatars", $"{firstname.ToLowerInvariant()}.png", "image/png");

    public static byte[] Read(SeedAssetFile asset)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Assets", asset.Folder, asset.FileName);

        return File.ReadAllBytes(path);
    }
}
