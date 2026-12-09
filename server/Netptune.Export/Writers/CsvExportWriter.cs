using System.Text;

using CsvHelper;

using Netptune.Transfer;
using Netptune.Transfer.Definitions;
using Netptune.Transfer.Enums;
using Netptune.Transfer.Records;
using Netptune.Transfer.Services;

namespace Netptune.Export.Writers;

public sealed class CsvExportWriter : IExportWriter
{
    public CsvExportWriter(ExportFormat format)
    {
        Format = format;
    }

    public ExportFormat Format { get; }

    public string ContentType => Format == ExportFormat.Tsv ? "text/tab-separated-values" : "text/csv";

    public string FileExtension => Format == ExportFormat.Tsv ? "tsv" : "csv";

    public async Task<long> Write(ExportWriteRequest request, Stream output, CancellationToken cancellationToken = default)
    {
        var options = request.Options;
        var formatter = new ExportValueFormatter(options);
        var csvOptions = new CsvWriterOptions
        {
            Separator = ResolveDelimiter(options),
            Quoting = CsvQuoting.WhenNeededOrWhitespace,
        };

        await using var writer = new StreamWriter(output, new UTF8Encoding(false), leaveOpen: true);
        await using var csv = CsvWriter.Create(writer, csvOptions, leaveOpen: true);

        if (options.IncludeHeaderRow)
        {
            foreach (var field in request.Fields)
            {
                csv.WriteField(TransferFieldLabels.Header(field));
            }

            await csv.EndRecordAsync(cancellationToken);
        }

        var rowCount = 0L;

        await foreach (var record in request.Records.WithCancellation(cancellationToken))
        {
            rowCount += await WriteRecord(csv, record, request.Fields, formatter, options, cancellationToken);
        }

        await csv.FlushAsync(cancellationToken);
        await writer.FlushAsync(cancellationToken);

        return rowCount;
    }

    private static async Task<long> WriteRecord(
        CsvWriter csv,
        ExportRecord record,
        IReadOnlyList<TransferField> fields,
        ExportValueFormatter formatter,
        ExportOptionsModel options,
        CancellationToken cancellationToken)
    {
        var rows = BuildRows(record, fields, formatter, options);

        foreach (var row in rows)
        {
            foreach (var value in row)
            {
                csv.WriteField(formatter.Format(value));
            }

            await csv.EndRecordAsync(cancellationToken);
        }

        return rows.Count;
    }

    // With expansion on, a record becomes the cross product of its collection fields — a task with
    // three assignees and four tags is twelve rows — so the row count grows multiplicatively with the
    // number of collection fields selected, not just with their length.
    private static List<List<object?>> BuildRows(
        ExportRecord record,
        IReadOnlyList<TransferField> fields,
        ExportValueFormatter formatter,
        ExportOptionsModel options)
    {
        if (!options.ExpandCollectionsToRows)
        {
            return [fields.Select(field => record.Values.GetValueOrDefault(field.Key)).ToList()];
        }

        var rows = new List<List<object?>> { new() };

        foreach (var field in fields)
        {
            var value = record.Values.GetValueOrDefault(field.Key);
            IReadOnlyList<object?> alternatives = field.IsCollection ? formatter.Expand(value) : [value];
            var expanded = new List<List<object?>>(rows.Count * alternatives.Count);

            foreach (var row in rows)
            {
                foreach (var alternative in alternatives)
                {
                    expanded.Add([.. row, alternative]);
                }
            }

            rows = expanded;
        }

        return rows;
    }

    private char ResolveDelimiter(ExportOptionsModel options)
    {
        if (Format == ExportFormat.Tsv)
        {
            return '\t';
        }

        return options.Delimiter;
    }
}
