using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

using Netptune.Core.Models.Hosting;
using Netptune.Core.Models.Options;
using Netptune.Core.Services;
using Netptune.Core.Services.Activity;
using Netptune.Core.Services.Ai;
using Netptune.Core.Services.Localization;
using Netptune.Core.Services.Notifications;
using Netptune.Core.Services.Onboarding;
using Netptune.Core.Services.Pages;
using Netptune.Core.Services.Pins;
using Netptune.Core.Services.ProjectTasks;
using Netptune.Core.Services.Relations;
using Netptune.Core.Services.Reporting;
using Netptune.Core.Services.Storage;
using Netptune.Core.Services.Workspaces;
using Netptune.Services.Activity;
using Netptune.Services.Ai;
using Netptune.Services.Http;
using Netptune.Services.Integration;
using Netptune.Services.Localization;
using Netptune.Services.Notifications;
using Netptune.Services.Onboarding;
using Netptune.Services.Pages;
using Netptune.Services.Pins;
using Netptune.Services.Preferences;
using Netptune.Services.ProjectTasks;
using Netptune.Services.Relations;
using Netptune.Services.Reporting;
using Netptune.Services.Storage;
using Netptune.Services.Workspaces;

namespace Netptune.Services.Configuration;

public static class NetptuneServicesConfiguration
{
    public static IServiceCollection AddNetptuneServices(this IServiceCollection services, Action<HostingOptions> action)
    {
        ConfigureServices(services, action);

        services.AddHttpClient();
        services.AddMemoryCache();
        services.AddNetptuneEventRecording();
        services.AddNetptuneNotifications();

        services.AddTransient<IHostingService, HostingService>();
        services.AddTransient<IPublicWorkspaceService, PublicWorkspaceService>();
        services.AddTransient<IWebService, WebService>();
        services.AddTransient<IReportingScopeResolver, ReportingScopeResolver>();

        services.AddSafeHttpClient<IHtmlDocumentService, HtmlDocumentService>(options =>
        {
            options.UserAgent = "Netptune/1.0 (+link-preview)";
        });

        services.AddTransient<IActivityLogger, ActivityLogger>();
        services.AddScoped<ITaskMutationPipeline, TaskMutationPipeline>();
        services.AddScoped<ITaskPlacementService, TaskPlacementService>();
        services.AddScoped<ITaskRelationLinker, TaskRelationLinker>();
        services.AddScoped<ITaskReferenceResolver, TaskReferenceResolver>();
        services.AddScoped<ITaskStatusResolver, TaskStatusResolver>();
        services.AddScoped<IPageVisibilityService, PageVisibilityService>();
        services.AddScoped<IWorkspaceSetupTemplateApplicator, WorkspaceSetupTemplateApplicator>();
        services.AddScoped<IWorkspaceFactory, WorkspaceFactory>();
        services.AddScoped<IPagePlacement, PagePlacement>();
        services.AddScoped<IPagePermissions, PagePermissions>();
        services.AddScoped<IPageSearchIndex, PageSearchIndex>();
        services.AddScoped<IPageVersionRecorder, PageVersionRecorder>();
        services.AddScoped<IPageContentWriter, PageContentWriter>();
        services.AddScoped<IPinsPermissions, PinsPermissions>();
        services.AddScoped<IPinnedTaskProjection, PinnedTaskProjection>();
        services.AddScoped<IBrandingSlots, BrandingSlots>();
        services.AddScoped<IBrandingFileRelease, BrandingFileRelease>();
        services.AddScoped<ITaskRelationRules, TaskRelationRules>();
        services.AddScoped<IAiUsageRecorder, AiUsageRecorder>();
        services.AddScoped<IAiChangeRouteIdReader, AiChangeRouteIdReader>();
        services.AddScoped<PreferenceValueResolver>();
        services.AddNetptuneUserLocales();
        services.AddOptions<TurnstileOptions>()
            .BindConfiguration(TurnstileOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddTransient<ITurnstileService, TurnstileService>();

        services.AddSingleton<IAiCredentialProtector, AiCredentialProtector>();
        services.AddScoped<IAiExecutionContext, AiExecutionContext>();

        return services;
    }

    public static IServiceCollection AddNetptuneEventRecording(this IServiceCollection services)
    {
        services.AddHttpContextAccessor();
        services.AddScoped<ICanonicalEventCapture, CanonicalEventCapture>();
        services.AddTransient<IEventRecordWriter, EventRecordWriter>();

        return services;
    }

    public static IServiceCollection AddNetptuneNotifications(this IServiceCollection services)
    {
        services.AddTransient<INotificationDispatcher, NotificationDispatcher>();
        services.AddNetptuneNotificationRecipients();

        return services;
    }

    public static IServiceCollection AddNetptuneNotificationRecipients(this IServiceCollection services)
    {
        services.TryAddScoped<INotificationRecipientResolver, NotificationRecipientResolver>();
        services.TryAddScoped<INotificationSubscriptionMatcher, NotificationSubscriptionMatcher>();

        return services;
    }

    public static IServiceCollection AddNetptuneBackgroundIdentity(this IServiceCollection services)
    {
        services.AddScoped<IActorContext, ActorContext>();
        services.AddScoped<IIdentityService, BackgroundIdentityService>();
        services.AddTransient<IActivityLogger, ActivityLogger>();

        return services;
    }

    public static IServiceCollection AddNetptuneUserLocales(this IServiceCollection services)
    {
        services.AddScoped<IUserLocaleReader, UserLocaleReader>();

        return services;
    }

    private static void ConfigureServices(IServiceCollection services, Action<HostingOptions> action)
    {

        if (action is null)
        {
            throw new ArgumentNullException(nameof(action));
        }

        var options = new HostingOptions();

        action(options);

        services.Configure(action);
    }
}
