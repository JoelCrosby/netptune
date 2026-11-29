namespace Netptune.Ai.Web;

public interface IWebSearchProvider
{
    Task<WebSearchResult> Search(string query, int take, CancellationToken cancellationToken);
}
