using Netptune.Core.Entities;

namespace Netptune.Core.Services.Relations;

public interface ITaskRelationRules
{
    Task<string?> FindViolation(RelationType relationType, int sourceTaskId, int targetTaskId, CancellationToken cancellationToken);
}
