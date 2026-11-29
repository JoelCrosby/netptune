using Netptune.Core.Models.Pages;

namespace Netptune.Core.Services.Pages;

public interface IPageContentWriter
{
    Task<bool> TryWrite(PageContentUpdate update, CancellationToken cancellationToken);
}
