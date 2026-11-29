namespace Netptune.Ai.Web;

public interface IWebContentFetcher
{
    Task<WebFetchResult> Fetch(string url, CancellationToken cancellationToken);
}
