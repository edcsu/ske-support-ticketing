using System.Drawing;
using System.Globalization;
using CsvHelper;
using NetPdf;
using NetPdf.Fluent;
using NetPdf.Layout;
using SpreadCheetah;
using SpreadCheetah.Styling;
using SpreadCheetah.Worksheets;

namespace SupportDesk.Reporting;

internal enum ExportFormat { Pdf, Xlsx, Csv }

/// <param name="Width">How wide the column is, compared with the others.</param>
internal record ExportColumn(string Title, int Width);

/// <summary>One table, ready to write in any format. Rows are read one at a time, so big exports stay light on memory.</summary>
internal record ExportTable(string Title, string Subtitle, IReadOnlyList<ExportColumn> Columns, IAsyncEnumerable<object?[]> Rows);

internal interface IExportWriter
{
    ExportFormat Format { get; }
    string ContentType { get; }
    Task WriteAsync(ExportTable table, Stream output, CancellationToken ct);
}

internal class CsvWriterForExports : IExportWriter
{
    public ExportFormat Format => ExportFormat.Csv;
    public string ContentType => "text/csv; charset=utf-8";

    public async Task WriteAsync(ExportTable table, Stream output, CancellationToken ct)
    {
        await using var csv = CsvWriter.Create(output, new CsvWriterOptions
        {
            // Tells Excel the file is UTF-8, so accents show up right.
            WriteByteOrderMark = true,
            // Stops Excel from running a cell that starts with =, +, - or @ as a formula.
            Injection = CsvInjection.Escape
        }, leaveOpen: true);

        await csv.WriteRecordAsync([.. table.Columns.Select(x => x.Title)], ct);
        await foreach (var row in table.Rows.WithCancellation(ct))
            await csv.WriteRecordAsync([.. row.Select(CellText.For)], ct);
    }
}

internal class XlsxWriterForExports : IExportWriter
{
    public ExportFormat Format => ExportFormat.Xlsx;
    public string ContentType => "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    public async Task WriteAsync(ExportTable table, Stream output, CancellationToken ct)
    {
        await using var sheet = await Spreadsheet.CreateNewAsync(output, new SpreadCheetahOptions(), ct);
        var bold = sheet.AddStyle(new Style { Font = { Bold = true } });
        var date = sheet.AddStyle(new Style { Format = NumberFormat.Custom("yyyy-mm-dd hh:mm") });

        var options = new WorksheetOptions { FrozenRows = 1 };
        for (var i = 0; i < table.Columns.Count; i++) options.Column(i + 1).Width = table.Columns[i].Width;
        await sheet.StartWorksheetAsync("Sheet1", options, ct);

        await sheet.AddHeaderRowAsync([.. table.Columns.Select(x => x.Title)], bold, ct);
        await foreach (var row in table.Rows.WithCancellation(ct))
        {
            await sheet.AddRowAsync(row.Select(value => value switch
            {
                null => default,
                long n => new StyledCell(n, null),
                int n => new StyledCell(n, null),
                double n => new StyledCell(n, null),
                DateTime d => new StyledCell(d, date),
                _ => new StyledCell(CellText.For(value), null)
            }).ToArray(), ct);
        }
        await sheet.FinishAsync(ct);
    }
}

internal class PdfWriterForExports : IExportWriter
{
    /// <summary>A longer PDF is slow to make and nobody reads it.</summary>
    public const int MaxRows = 2000;

    public ExportFormat Format => ExportFormat.Pdf;
    public string ContentType => "application/pdf";

    public async Task WriteAsync(ExportTable table, Stream output, CancellationToken ct)
    {
        var rows = new List<string[]>();
        await foreach (var row in table.Rows.WithCancellation(ct)) rows.Add([.. row.Select(CellText.For)]);

        var small = new TextStyle { FontSize = 8 };
        var heading = new TextStyle { FontSize = 8, Bold = true };
        var muted = new TextStyle { FontSize = 9, Color = Color.FromArgb(100, 105, 115) };

        var bytes = Document.Create(doc => doc.Page(page => page
            .Size(PageSizes.A4.Height, PageSizes.A4.Width)
            .Margin(32)
            .Header(h => h.Padding(0, 0, 0, 12).Column(c =>
            {
                c.Item().Text(table.Title, new TextStyle { FontSize = 16, Bold = true });
                c.Item().Text(table.Subtitle, muted);
            }))
            .Content(c => c.Table(t =>
            {
                t.ColumnsDefinition(x => { foreach (var column in table.Columns) x.RelativeColumn(column.Width); });
                t.Header(h =>
                {
                    foreach (var column in table.Columns) h.Cell().Element().Background(Color.FromArgb(235, 237, 241)).ExtendHorizontal().Padding(4).Text(column.Title, heading);
                });
                foreach (var value in rows.SelectMany(x => x)) t.Cell().Element().Padding(4).Text(value, small);
            }))
            .Footer(f => f.AlignCenter().PageNumber("Page {number} of {total}", muted)))).ToBytes();
        await output.WriteAsync(bytes, ct);
    }
}

internal static class CellText
{
    public static string For(object? value) => value switch
    {
        null => "",
        DateTime d => d.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
        double n => n.ToString("0.##", CultureInfo.InvariantCulture),
        IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString() ?? ""
    };
}
