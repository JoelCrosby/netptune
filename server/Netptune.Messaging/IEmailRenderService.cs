using Netptune.Core.Models.Messaging;

namespace Netptune.Messaging;

public interface IEmailRenderService
{
    Task<string> Render(SendEmailModel model);
}
