namespace Netptune.Core.Models.Pages;

public sealed record PagePlacementRequest(int? ParentId, int? ProjectId, int WorkspaceId);
