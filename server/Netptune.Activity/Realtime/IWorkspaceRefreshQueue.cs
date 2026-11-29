namespace Netptune.Activity.Realtime;

public interface IWorkspaceRefreshQueue
{
    void Enqueue(int workspaceId, IReadOnlyCollection<string> scopes);
}
