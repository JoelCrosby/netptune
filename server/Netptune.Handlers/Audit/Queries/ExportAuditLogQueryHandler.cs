using System.Globalization;
using System.Text;

using CsvHelper;

using Mediator;

using Netptune.Core.Localization;
using Netptune.Core.Models.Audit;
using Netptune.Core.Models.Files;
using Netptune.Core.Services;
using Netptune.Core.UnitOfWork;
using Netptune.Core.ViewModels.Audit;

namespace Netptune.Handlers.Audit.Queries;

public sealed record ExportAuditLogQuery(AuditLogFilter Filter) : IRequest<FileResponse>;

public sealed class ExportAuditLogQueryHandler : IRequestHandler<ExportAuditLogQuery, FileResponse>
{
    private readonly INetptuneUnitOfWork UnitOfWork;
    private readonly IIdentityService Identity;

    public ExportAuditLogQueryHandler(INetptuneUnitOfWork unitOfWork, IIdentityService identity)
    {
        UnitOfWork = unitOfWork;
        Identity = identity;
    }

    public async ValueTask<FileResponse> Handle(ExportAuditLogQuery request, CancellationToken cancellationToken)
    {
        var workspaceId = await Identity.GetWorkspaceId();
        var filter = request.Filter;

        var ceiling = DateTime.UtcNow;
        var floor = ceiling.AddMonths(-12);

        filter.From ??= floor;
        filter.To ??= ceiling;

        if (filter.From < floor)
        {
            filter.From = floor;
        }

        var rows = await UnitOfWork.EventRecords.GetAuditLogForExport(workspaceId, filter, cancellationToken);
        var stream = await ToAuditCsvStream(rows, cancellationToken);

        var workspaceKey = Identity.GetWorkspaceKey();
        var filename = $"Netptune-Audit-Export_{workspaceKey}-{DateTime.UtcNow:yy-MMM-dd-HH-mm}.csv";

        return new FileResponse
        {
            Stream = stream,
            ContentType = "text/csv",
            Filename = filename,
        };
    }

    private static string[] Headers =>
    [
        AppText.AuditExportHeaderId,
        AppText.AuditExportHeaderOccurredAt,
        AppText.AuditExportHeaderUserId,
        AppText.AuditExportHeaderUserDisplayName,
        AppText.AuditExportHeaderType,
        AppText.AuditExportHeaderEntityType,
        AppText.AuditExportHeaderEntityId,
        AppText.AuditExportHeaderWorkspace,
        AppText.AuditExportHeaderProject,
        AppText.AuditExportHeaderBoard,
        AppText.AuditExportHeaderMeta,
    ];

    private static async Task<MemoryStream> ToAuditCsvStream(
        IEnumerable<AuditLogViewModel> rows,
        CancellationToken cancellationToken)
    {
        var memoryStream = new MemoryStream();
        var writer = new StreamWriter(memoryStream, Encoding.UTF8);
        var csvOptions = new CsvWriterOptions { Quoting = CsvQuoting.WhenNeededOrWhitespace };

        await using (var csv = CsvWriter.Create(writer, csvOptions, leaveOpen: true))
        {
            await csv.WriteRecordAsync(Headers, cancellationToken);

            foreach (var row in rows)
            {
                string[] fields =
                [
                    row.Id.ToString(CultureInfo.InvariantCulture),
                    row.OccurredAt.ToString(CultureInfo.InvariantCulture),
                    row.UserId ?? string.Empty,
                    row.UserDisplayName,
                    row.Type.ToString(),
                    row.EntityType.ToString(),
                    row.EntityId?.ToString(CultureInfo.InvariantCulture) ?? string.Empty,
                    row.WorkspaceSlug ?? string.Empty,
                    row.ProjectSlug ?? string.Empty,
                    row.BoardSlug ?? string.Empty,
                    row.Meta?.RootElement.ToString() ?? string.Empty,
                ];

                await csv.WriteRecordAsync(fields, cancellationToken);
            }
        }

        await writer.FlushAsync(cancellationToken);

        memoryStream.Seek(0, SeekOrigin.Begin);

        return memoryStream;
    }
}
