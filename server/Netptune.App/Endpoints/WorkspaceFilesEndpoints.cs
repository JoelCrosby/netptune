using Mediator;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

using Netptune.App.Configuration;
using Netptune.App.Utility;
using Netptune.Core.Authorization;
using Netptune.Core.Models.Files;
using Netptune.Core.Services.Realtime;
using Netptune.Core.Storage;
using Netptune.Handlers.Storage.Commands;
using Netptune.Handlers.Storage.Queries;

namespace Netptune.App.Endpoints;

public static class WorkspaceFilesEndpoints
{
    public static IEndpointRouteBuilder MapWorkspaceFilesEndpoints(this IEndpointRouteBuilder builder)
    {
        var tasks = builder.MapGroup("tasks");

        tasks
            .MapGet("/{systemId}/files", GetTaskFiles)
            .RequireAuthorization(NetptunePermissions.Tasks.Read, NetptunePermissions.Files.Read);
        tasks
            .MapPost("/{systemId}/files", UploadTaskFile)
            .WithMetadata(new RequestSizeLimitAttribute(UploadLimits.MaximumRequestBytes))
            .RequireAuthorization(NetptunePermissions.Tasks.Update, NetptunePermissions.Files.Upload)
            .Broadcasts(WorkspaceEventScopes.Task);
        tasks
            .MapDelete("/{systemId}/files/{fileId:int}", DeleteTaskFile)
            .RequireAuthorization(NetptunePermissions.Tasks.Update)
            .Broadcasts(WorkspaceEventScopes.Task);

        builder
            .MapGet("workspaces/{workspaceKey}/files/{contentId}/content", GetContent)
            .RequireAuthorization(NetptunePolicies.WorkspaceViewer);

        return builder;
    }

    private static async Task<IResult> GetTaskFiles(string systemId, IMediator mediator, CancellationToken cancellationToken)
    {
        var result = await mediator.Send(new GetTaskFilesQuery(systemId), cancellationToken);

        return result.ToResult();
    }

    private static async Task<IResult> UploadTaskFile(string systemId, HttpRequest request, IMediator mediator, CancellationToken cancellationToken)
    {
        if (!request.HasFormContentType)
        {
            return Results.BadRequest("Multipart form data is required.");
        }

        var maxFileSize = await mediator.Send(new GetWorkspaceUploadLimitQuery(), cancellationToken);

        request.ApplyMaxFileSize(maxFileSize);

        var form = await request.ReadFormAsync(cancellationToken);

        if (form.Files.Count != 1)
        {
            return Results.BadRequest("Exactly one file is required.");
        }

        var file = form.Files.Single();

        await using var stream = file.OpenReadStream();

        var upload = new TaskFileUpload
        {
            Content = stream,
            FileName = file.FileName,
            ContentType = file.ContentType,
            Length = file.Length,
        };

        var result = await mediator.Send(new UploadTaskFileCommand(systemId, upload), cancellationToken);

        return result.ToResult();
    }

    private static async Task<IResult> DeleteTaskFile(string systemId, int fileId, IMediator mediator, CancellationToken cancellationToken)
    {
        var result = await mediator.Send(new DeleteTaskFileCommand(systemId, fileId), cancellationToken);

        return result.ToNoContentResult();
    }

    private static async Task<IResult> GetContent(string workspaceKey, string contentId, string? disposition, IMediator mediator, IAuthorizationService authorization, HttpContext http, CancellationToken cancellationToken)
    {
        var canReadFiles = await authorization.AuthorizeAsync(http.User, NetptunePermissions.Files.Read);
        var canReadTasks = await authorization.AuthorizeAsync(http.User, NetptunePermissions.Tasks.Read);
        var canReadProjects = await authorization.AuthorizeAsync(http.User, NetptunePermissions.Projects.Read);
        var query = new GetWorkspaceFileContentQuery
        {
            ContentId = contentId,
            WorkspaceKey = workspaceKey,
            Disposition = disposition,
            CanReadFiles = canReadFiles.Succeeded,
            CanReadTasks = canReadTasks.Succeeded,
            CanReadProjects = canReadProjects.Succeeded,
        };
        var result = await mediator.Send(query, cancellationToken);

        if (result.IsNotFound)
        {
            return Results.NotFound();
        }

        if (result.IsForbidden)
        {
            return Results.Forbid();
        }

        http.Response.Headers.XContentTypeOptions = "nosniff";

        // Uri.ToString() unescapes the query, and CloudFront rejects a signed URL that differs from what was signed.
        return Results.Redirect(result.Payload!.AbsoluteUri);
    }

}
