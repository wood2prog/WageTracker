using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using WageTracker.Application.Abstractions;
using WageTracker.Application.Payroll;
using WageTracker.Application.Reports;
using static WageTracker.Infrastructure.Reports.PdfLayout;

namespace WageTracker.Infrastructure.Reports;

/// <summary>Writes any <see cref="ReportTable"/> as a PDF: a row for each label, then a row of totals.</summary>
public sealed class PdfTableReportWriter(StorageOptions options) : ITableReportWriter
{
    public Task<string> WriteAsync(PayrollReport report, ReportTable table) =>
        Task.FromResult(PdfLayout.Write(options, table.Name, report, table.Title, content =>
            content.Item().PaddingTop(8).Table(t => Draw(t, table))));

    private static void Draw(TableDescriptor drawing, ReportTable table)
    {
        drawing.ColumnsDefinition(c =>
        {
            c.RelativeColumn(3);
            foreach (var _ in table.Columns)
                c.RelativeColumn(1);
        });
        drawing.Header(h =>
        {
            h.Cell().Element(Heading).Text(table.RowHeading).Bold();
            foreach (var column in table.Columns)
                h.Cell().Element(Heading).AlignRight().Text(column.Title).Bold();
        });
        foreach (var row in table.Rows)
        {
            drawing.Cell().Element(Body).Text(row.Label);
            for (var i = 0; i < table.Columns.Count; i++)
                drawing.Cell().Element(Body).AlignRight().Text(Show(table.Columns[i], row.Values[i]));
        }

        if (!table.Columns.Any(c => c.HasTotal))
            return;
        drawing.Cell().Padding(5).Text("Total").Bold();
        for (var i = 0; i < table.Columns.Count; i++)
        {
            var column = table.Columns[i];
            drawing.Cell().Padding(5).AlignRight()
                .Text(column.HasTotal ? Show(column, table.Rows.Sum(r => r.Values[i])) : "").Bold();
        }
    }

    private static IContainer Heading(IContainer cell) => cell.Background(Colors.Grey.Lighten3).Padding(5);

    private static IContainer Body(IContainer cell) => cell.BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(5);

    private static string Show(ReportColumn column, decimal value) =>
        column.Format == ReportFormat.Money ? Money(value) : Hours(value);
}
