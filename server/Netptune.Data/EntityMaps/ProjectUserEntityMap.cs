using Microsoft.EntityFrameworkCore.Metadata.Builders;

using Netptune.Core.Entities;
using Netptune.Data.EntityMaps.BaseMaps;

namespace Netptune.Data.EntityMaps;

public class ProjectUserEntityMap : KeyedEntityMap<ProjectUser, int>
{
    public override void Configure(EntityTypeBuilder<ProjectUser> builder)
    {
        base.Configure(builder);

        // (Many-to-many) Project > AppUser

        builder
            .HasAlternateKey(projectUser => new { projectUser.ProjectId, projectUser.UserId });

        builder
            .HasOne(projectUser => projectUser.Project)
            .WithMany(project => project.ProjectUsers)
            .HasForeignKey(projectUser => projectUser.ProjectId);

        builder
            .HasOne(projectUser => projectUser.User)
            .WithMany(user => user.ProjectUsers)
            .HasForeignKey(projectUser => projectUser.UserId);
    }
}
