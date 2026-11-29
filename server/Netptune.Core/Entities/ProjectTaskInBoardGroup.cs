using System.Text.Json.Serialization;

using Netptune.Core.BaseEntities;

namespace Netptune.Core.Entities;

public record ProjectTaskInBoardGroup : KeyedEntity<int>
{
    public int ProjectTaskId { get; set; }

    public int BoardGroupId { get; set; }

    public double SortOrder { get; set; }

    #region NavigationProperties

    [JsonIgnore]
    public ProjectTask? ProjectTask { get; set; }

    [JsonIgnore]
    public BoardGroup? BoardGroup { get; set; }

    #endregion
}
