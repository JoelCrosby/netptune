using Netptune.Core.Entities;
using Netptune.Core.Models.Pins;
using Netptune.Core.ViewModels.Pins;

namespace Netptune.Core.Services.Pins;

public interface IPinnedTaskProjection
{
    Task<List<PinnedTaskViewModel>> Build(IReadOnlyCollection<TaskPin> pins, PinProjectionScope scope, CancellationToken cancellationToken);

    Task<ScopeNameLookup> ResolveScopeNames(IReadOnlyCollection<TaskPin> pins, int workspaceId, CancellationToken cancellationToken);

    TaskPinViewModel ToViewModel(TaskPin pin, ScopeNameLookup names, PinProjectionScope scope);
}
