using Netptune.Core.Models.Pages;

namespace Netptune.Core.Services.Pages;

public interface IPageSearchIndex
{
    Task IndexAfterSave(PageIndexScope scope, bool renamed, CancellationToken cancellationToken);

    Task IndexSubtree(PageIndexScope scope, CancellationToken cancellationToken);
}
