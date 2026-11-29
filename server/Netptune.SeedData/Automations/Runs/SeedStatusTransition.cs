using Netptune.Core.Entities;

namespace Netptune.SeedData.Automations.Runs;

public sealed record SeedStatusTransition(EventRecord Record, ProjectTask Task);
