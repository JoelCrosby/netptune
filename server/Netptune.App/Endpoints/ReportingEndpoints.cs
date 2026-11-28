using Mediator;

using Netptune.App.Utility;
using Netptune.Core.Authorization;
using Netptune.Core.Models.Reporting;
using Netptune.Core.Requests;
using Netptune.Handlers.Reporting.Queries;

namespace Netptune.App.Endpoints;

public static class ReportingEndpoints
{
    internal sealed record FlowReportRequest
    {
        public int? ProjectId { get; init; }

        public DateTime? From { get; init; }

        public DateTime? To { get; init; }

        public ReportingUnit? Unit { get; init; }

        public string? TimeZone { get; init; }

        public ReportingGrouping? Grouping { get; init; }

        public ReportingFilter ToFilter() => new()
        {
            ProjectId = ProjectId,
            From = From,
            To = To,
            Unit = Unit ?? ReportingUnit.Tasks,
            TimeZone = TimeZone ?? "UTC",
            Grouping = Grouping ?? ReportingGrouping.Day,
        };
    }

    internal sealed record WorkloadReportRequest(int? ProjectId, ReportingUnit? Unit)
    {
        public ReportingFilter ToFilter() => new()
        {
            ProjectId = ProjectId,
            Unit = Unit ?? ReportingUnit.Tasks,
        };
    }

    internal sealed record SprintBurndownReportRequest(int SprintId, ReportingUnit? Unit, string? TimeZone)
    {
        public SprintBurndownFilter ToFilter() => new()
        {
            SprintId = SprintId,
            Unit = Unit ?? ReportingUnit.Tasks,
            TimeZone = TimeZone ?? "UTC",
        };
    }

    internal sealed record VelocityReportRequest(int ProjectId, ReportingUnit? Unit, int? Take)
    {
        public VelocityFilter ToFilter() => new()
        {
            ProjectId = ProjectId,
            Unit = Unit ?? ReportingUnit.Tasks,
            Take = Take ?? 12,
        };
    }

    public static RouteGroupBuilder MapReportingEndpoints(this RouteGroupBuilder builder)
    {
        var group = builder.MapGroup("reports");

        group.MapGet("/flow", GetFlow)
            .RequireAuthorization(NetptunePermissions.Reports.Read)
            .RequireAuthorization(NetptunePermissions.Tasks.Read);

        group.MapGet("/flow/throughput", GetFlowThroughput)
            .RequireAuthorization(NetptunePermissions.Reports.Read)
            .RequireAuthorization(NetptunePermissions.Tasks.Read);

        group.MapGet("/flow/cycle-time", GetFlowCycleTime)
            .RequireAuthorization(NetptunePermissions.Reports.Read)
            .RequireAuthorization(NetptunePermissions.Tasks.Read);

        group.MapGet("/workload", GetWorkload)
            .RequireAuthorization(NetptunePermissions.Reports.Read)
            .RequireAuthorization(NetptunePermissions.Tasks.Read)
            .RequireAuthorization(NetptunePermissions.Members.Read);

        group.MapGet("/workload/rows", GetWorkloadRows)
            .RequireAuthorization(NetptunePermissions.Reports.Read)
            .RequireAuthorization(NetptunePermissions.Tasks.Read)
            .RequireAuthorization(NetptunePermissions.Members.Read);

        group.MapGet("/sprints/{sprintId:int}/burndown", GetBurndown)
            .RequireAuthorization(NetptunePermissions.Reports.Read)
            .RequireAuthorization(NetptunePermissions.Tasks.Read)
            .RequireAuthorization(NetptunePermissions.Sprints.Read);

        group.MapGet("/sprints/{sprintId:int}/burndown/points", GetBurndownPoints)
            .RequireAuthorization(NetptunePermissions.Reports.Read)
            .RequireAuthorization(NetptunePermissions.Tasks.Read)
            .RequireAuthorization(NetptunePermissions.Sprints.Read);

        group.MapGet("/velocity", GetVelocity)
            .RequireAuthorization(NetptunePermissions.Reports.Read)
            .RequireAuthorization(NetptunePermissions.Tasks.Read)
            .RequireAuthorization(NetptunePermissions.Sprints.Read);

        group.MapGet("/velocity/sprints", GetVelocitySprints)
            .RequireAuthorization(NetptunePermissions.Reports.Read)
            .RequireAuthorization(NetptunePermissions.Tasks.Read)
            .RequireAuthorization(NetptunePermissions.Sprints.Read);

        return group;
    }

    private static async Task<IResult> GetFlow(
        IMediator mediator,
        [AsParameters] FlowReportRequest request,
        CancellationToken cancellationToken = default)
    {
        var filter = request.ToFilter();
        var result = await mediator.Send(new GetFlowReportQuery(filter), cancellationToken);

        return result.ToResult();
    }

    private static async Task<IResult> GetFlowThroughput(
        IMediator mediator,
        [AsParameters] FlowReportRequest request,
        [AsParameters] PageRequest page,
        CancellationToken cancellationToken = default)
    {
        var query = new GetFlowThroughputQuery(request.ToFilter(), page);
        var result = await mediator.Send(query, cancellationToken);

        return result.ToResult();
    }

    private static async Task<IResult> GetFlowCycleTime(
        IMediator mediator,
        [AsParameters] FlowReportRequest request,
        [AsParameters] PageRequest page,
        CancellationToken cancellationToken = default)
    {
        var query = new GetFlowCycleTimeQuery(request.ToFilter(), page);
        var result = await mediator.Send(query, cancellationToken);

        return result.ToResult();
    }

    private static async Task<IResult> GetWorkloadRows(
        IMediator mediator,
        [AsParameters] WorkloadReportRequest request,
        [AsParameters] PageRequest page,
        CancellationToken cancellationToken = default)
    {
        var query = new GetWorkloadRowsQuery(request.ToFilter(), page);
        var result = await mediator.Send(query, cancellationToken);

        return result.ToResult();
    }

    private static async Task<IResult> GetBurndownPoints(
        IMediator mediator,
        [AsParameters] SprintBurndownReportRequest request,
        [AsParameters] PageRequest page,
        CancellationToken cancellationToken = default)
    {
        var query = new GetSprintBurndownPointsQuery(request.ToFilter(), page);
        var result = await mediator.Send(query, cancellationToken);

        return result.ToResult();
    }

    private static async Task<IResult> GetVelocitySprints(
        IMediator mediator,
        [AsParameters] VelocityReportRequest request,
        [AsParameters] PageRequest page,
        CancellationToken cancellationToken = default)
    {
        var query = new GetVelocitySprintsQuery(request.ToFilter(), page);
        var result = await mediator.Send(query, cancellationToken);

        return result.ToResult();
    }

    private static async Task<IResult> GetWorkload(
        IMediator mediator,
        [AsParameters] WorkloadReportRequest request,
        CancellationToken cancellationToken = default)
    {
        var filter = request.ToFilter();
        var result = await mediator.Send(new GetWorkloadReportQuery(filter), cancellationToken);

        return result.ToResult();
    }

    private static async Task<IResult> GetBurndown(
        IMediator mediator,
        [AsParameters] SprintBurndownReportRequest request,
        CancellationToken cancellationToken = default)
    {
        var filter = request.ToFilter();
        var query = new GetSprintBurndownReportQuery(filter);
        var result = await mediator.Send(query, cancellationToken);

        return result.ToResult();
    }

    private static async Task<IResult> GetVelocity(
        IMediator mediator,
        [AsParameters] VelocityReportRequest request,
        CancellationToken cancellationToken = default)
    {
        var filter = request.ToFilter();
        var query = new GetVelocityReportQuery(filter);
        var result = await mediator.Send(query, cancellationToken);

        return result.ToResult();
    }
}
