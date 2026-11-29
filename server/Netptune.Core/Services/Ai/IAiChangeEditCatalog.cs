using Netptune.Core.Entities;
using Netptune.Core.Models.Ai;

namespace Netptune.Core.Services.Ai;

public interface IAiChangeEditCatalog
{
    AiChangeFieldEditor? FindEditor(AiProposedChange change, string fieldName);

    Task<AiChangeEditResult> Apply(AiProposedChange change, IReadOnlyList<AiProposedChange> changeSet, IReadOnlyList<AiChangeFieldEdit> edits, CancellationToken cancellationToken);
}
