using System.Text.Json;

using Netptune.Core.Constants;
using Netptune.Core.Encoding;
using Netptune.Core.Enums;
using Netptune.Data.Contexts;
using Netptune.Transfer;
using Netptune.Transfer.Definitions;
using Netptune.Transfer.Entities;
using Netptune.Transfer.Enums;

namespace Netptune.SeedData.Seeders;

public sealed class ExportDefinitionSeeder : ISeeder
{
    private sealed record DefinitionSeed
    {
        public required string Name { get; init; }

        public required string Description { get; init; }

        public required bool IsShared { get; init; }

        public required ExportDefinitionModel Definition { get; init; }
    }

    public async Task SeedAsync(DataContext dbContext, SeedContext context, CancellationToken ct)
    {
        var acme = context.WorkspaceBySlug("acme-corp");
        var loginUser = context.Users[0];
        var createdAt = context.Now.AddDays(-16);
        var seeds = BuildSeeds();

        foreach (var (seed, index) in seeds.Select((seed, index) => (seed, index)))
        {
            var validation = ExportDefinitionValidator.Validate(seed.Definition);

            if (!validation.IsValid)
            {
                var errors = string.Join(" ", validation.Errors);

                throw new InvalidOperationException($"Seeded export '{seed.Name}' is invalid: {errors}");
            }

            context.ExportDefinitions.Add(new ExportDefinition
            {
                Name = seed.Name,
                Description = seed.Description,
                RecordType = seed.Definition.RecordType,
                Format = seed.Definition.Format,
                Definition = JsonSerializer.SerializeToDocument(seed.Definition, JsonOptions.Default),
                IsShared = seed.IsShared,
                Workspace = acme,
                WorkspaceId = acme.Id,
                CreatedByUserId = loginUser.Id,
                ModifiedByUserId = loginUser.Id,
                OwnerId = loginUser.Id,
                CreatedAt = createdAt.AddDays(index * 5),
            });
        }

        await dbContext.ExportDefinitions.AddRangeAsync(context.ExportDefinitions, ct);
    }

    private static List<DefinitionSeed> BuildSeeds()
    {
        var openCategories = Enum.GetValues<StatusCategory>()
            .Where(category => category != StatusCategory.Done)
            .Select(category => (int)category)
            .ToList();
        var allTaskFields = TransferFieldCatalog.Task.Fields
            .Where(field => !field.IsImportOnly)
            .Select(field => field.Key)
            .ToList();

        return
        [
            new DefinitionSeed
            {
                Name = "Open Platform and Mobile work",
                Description = "Everything not yet done in Platform API and Mobile App, for the Monday planning sheet.",
                IsShared = true,
                Definition = new ExportDefinitionModel
                {
                    RecordType = TransferFieldCatalog.Task.Key,
                    Format = ExportFormat.Csv,
                    Fields =
                    [
                        TaskFieldKeys.SystemId,
                        TaskFieldKeys.Name,
                        TaskFieldKeys.Status,
                        TaskFieldKeys.Priority,
                        TaskFieldKeys.Assignees,
                        TaskFieldKeys.DueDate,
                    ],
                    Filter = new ExportFilterModel
                    {
                        ProjectKeys = ["PAT", "MOB"],
                        StatusCategories = openCategories,
                    },
                    Options = new ExportOptionsModel { TimeZoneId = "Europe/London" },
                },
            },
            new DefinitionSeed
            {
                Name = "Full task dump",
                Description = "Every task field as JSON, for loading into the reporting notebook.",
                IsShared = false,
                Definition = new ExportDefinitionModel
                {
                    RecordType = TransferFieldCatalog.Task.Key,
                    Format = ExportFormat.Json,
                    Fields = allTaskFields,
                },
            },
        ];
    }
}
