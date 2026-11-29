using Netptune.Core.Entities;

namespace Netptune.Core.Models.Pages;

public sealed record PagePlacementResult(Page? Parent, int? ProjectId, string? Error);
