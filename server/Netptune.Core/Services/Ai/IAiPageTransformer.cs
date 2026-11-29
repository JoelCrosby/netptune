using Netptune.Core.Models.Ai;

namespace Netptune.Core.Services.Ai;

public interface IAiPageTransformer
{
    Task<AiPageTransformResult> Transform(AiPageTransformRequest request, CancellationToken cancellationToken);
}
