using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

using Netptune.Automation.Actions;
using Netptune.Automation.Common;
using Netptune.Automation.Configuration;
using Netptune.Automation.Execution;
using Netptune.Automation.Execution.Actions;
using Netptune.Automation.Matching;
using Netptune.Automation.Notifications;
using Netptune.Automation.Persistence;
using Netptune.Automation.Persistence.Actions;
using Netptune.Automation.Planning;
using Netptune.Automation.Scheduling;
using Netptune.Core.Extensions;
using Netptune.Core.Services.Automations;
using Netptune.Core.Services.ProjectTasks;
using Netptune.Services.Configuration;
using Netptune.Services.ProjectTasks;

namespace Netptune.Automation;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddNetptuneAutomation(this IServiceCollection services)
    {
        return services.AddNetptuneAutomation(_ => { });
    }

    public static IServiceCollection AddNetptuneAutomation(this IServiceCollection services, IConfiguration configuration)
    {
        var limits = new LimitsOptions();
        var limitsSection = configuration.GetSection(LimitsOptions.SectionName);

        limits.CircuitBreakerEnabled = limitsSection.GetValue(nameof(LimitsOptions.CircuitBreakerEnabled), limits.CircuitBreakerEnabled);
        limits.Window = limitsSection.ReadTimeSpan(nameof(LimitsOptions.Window), limits.Window);
        limits.FailureThreshold = limitsSection.GetValue(nameof(LimitsOptions.FailureThreshold), limits.FailureThreshold);
        limits.RunThreshold = limitsSection.GetValue(nameof(LimitsOptions.RunThreshold), limits.RunThreshold);
        limits.WorkspaceRunQuota = limitsSection.GetValue(nameof(LimitsOptions.WorkspaceRunQuota), limits.WorkspaceRunQuota);
        limits.Validate();

        services.AddSingleton(Options.Create(limits));

        return services.AddNetptuneAutomation(options =>
        {
            var section = configuration.GetSection(ScheduleOptions.SectionName);

            options.StartupDelay = section.ReadTimeSpan(nameof(ScheduleOptions.StartupDelay), options.StartupDelay);
            options.RunInterval = section.ReadTimeSpan(nameof(ScheduleOptions.RunInterval), options.RunInterval);
            options.DelayedActionRunInterval = section.ReadTimeSpan(nameof(ScheduleOptions.DelayedActionRunInterval), options.DelayedActionRunInterval);
            options.DelayedActionClaimLease = section.ReadTimeSpan(nameof(ScheduleOptions.DelayedActionClaimLease), options.DelayedActionClaimLease);
            options.DelayedActionRetryDelay = section.ReadTimeSpan(nameof(ScheduleOptions.DelayedActionRetryDelay), options.DelayedActionRetryDelay);
            options.DelayedActionMaxAttempts = section.GetValue(nameof(ScheduleOptions.DelayedActionMaxAttempts), options.DelayedActionMaxAttempts);
            options.DelayedActionBatchSize = section.GetValue(nameof(ScheduleOptions.DelayedActionBatchSize), options.DelayedActionBatchSize);
        });
    }

    public static IServiceCollection AddNetptuneAutomationTriggers(this IServiceCollection services)
    {
        services.TryAddScoped<IAutomationTriggerEvaluator, AutomationTriggerEvaluator>();

        return services;
    }

    public static IServiceCollection AddNetptuneAutomation(this IServiceCollection services, Action<ScheduleOptions> configure)
    {
        var options = new ScheduleOptions();
        configure(options);
        options.Validate();

        services.AddNetptuneAutomationActions();
        services.TryAddScoped<ITaskMutationPipeline, TaskMutationPipeline>();
        services.TryAddScoped<ITaskStatusResolver, TaskStatusResolver>();
        services.TryAddScoped<ITaskPlacementService, TaskPlacementService>();

        services.AddSingleton(Options.Create(options));
        services.TryAddSingleton(Options.Create(new LimitsOptions()));

        services.AddScoped<IAutomationRuleMatcher, TaskCreatedRuleMatcher>();
        services.AddScoped<IAutomationRuleMatcher, TaskChangedRuleMatcher>();
        services.AddScoped<IAutomationRuleMatcher, UnassignedTaskRuleMatcher>();
        services.AddScoped<IAutomationRuleMatcher, DueDateRuleMatcher>();
        services.AddScoped<IAutomationRuleMatcher, OverdueTaskRuleMatcher>();
        services.AddScoped<IAutomationRuleMatcher, NoDueDateTaskRuleMatcher>();
        services.AddScoped<IAutomationRuleMatcher, InactiveTaskRuleMatcher>();
        services.AddScoped<IAutomationRuleMatcher, SprintStartedRuleMatcher>();
        services.AddScoped<IAutomationRuleMatcher, SprintCompletedRuleMatcher>();
        services.AddScoped<IAutomationRuleMatcher, SprintEndingSoonRuleMatcher>();
        services.AddScoped<IAutomationRuleMatcher, TaskBlockedRuleMatcher>();
        services.AddScoped<IAutomationRuleMatcher, TaskUnblockedRuleMatcher>();
        services.AddScoped<IAutomationRuleMatcher, SubtasksCompletedRuleMatcher>();
        services.AddScoped<IAutomationRuleMatcher, PullRequestOpenedRuleMatcher>();
        services.AddScoped<IAutomationRuleMatcher, PullRequestMergedRuleMatcher>();
        services.AddScoped<IAutomationRuleMatcher, ChecksFailedRuleMatcher>();
        services.AddScoped<AutomationTriggerRegistry>();

        services.AddNetptuneAutomationTriggers();

        services.AddScoped<AutomationLimitGuard>();
        services.AddScoped<RuleExecutor>();
        services.AddScoped<ActionPlanner>();
        services.AddScoped<FlagPlanner>();
        services.AddScoped<ActionHandlerRegistry>();
        services.AddScoped<RunPersistenceService>();
        services.AddScoped<NotificationPublisher>();
        services.AddScoped<ExecutionService>();
        services.AddScoped<ScheduledActionService>();
        services.AddScoped<IAutomationManualRunService, ManualRunService>();
        services.AddScoped<ScheduledActionEligibilityEvaluator>();
        services.AddScoped<IScheduledActionHandler, ScheduledDeleteTaskHandler>();
        services.AddScoped<ScheduledActionHandlerRegistry>();

        services.AddScoped<IExecutionService>(provider => provider.GetRequiredService<ExecutionService>());

        services.AddScoped<IActionExecutionHandler, NotifyTaskAssigneesHandler>();
        services.AddNetptuneNotificationRecipients();
        services.AddScoped<IActionExecutionHandler, FlagTaskHandler>();
        services.AddScoped<IActionExecutionHandler, UpdateTaskHandler>();
        services.AddScoped<IActionExecutionHandler, AddCommentHandler>();
        services.AddScoped<IActionExecutionHandler, DeleteTaskHandler>();
        services.AddScoped<IActionExecutionHandler, CreateTaskHandler>();
        services.AddScoped<IActionExecutionHandler, ManageTaskRelationHandler>();

        services.AddHostedService<ScheduleService>();
        services.AddHostedService<DelayedActionScheduleService>();

        return services;
    }
}
