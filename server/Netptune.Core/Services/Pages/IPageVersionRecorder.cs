using Netptune.Core.Models.Pages;

namespace Netptune.Core.Services.Pages;

public interface IPageVersionRecorder
{
    Task Record(PageVersionSnapshot snapshot, CancellationToken cancellationToken);
}
