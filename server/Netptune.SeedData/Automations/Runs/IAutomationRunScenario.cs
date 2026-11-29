namespace Netptune.SeedData.Automations.Runs;

public interface IAutomationRunScenario
{
    void Seed(SeedContext context, DateTime now);
}
