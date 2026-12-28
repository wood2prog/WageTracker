namespace WageTracker.Application.Reports;

/// <summary>A report that is one table, described without saying how it is drawn. Infrastructure turns it into a file.</summary>
/// <param name="Name">Starts the file name.</param>
/// <param name="Title">The heading on the page.</param>
/// <param name="RowHeading">The heading over the rows' labels, such as "Employee".</param>
public sealed record ReportTable(
    string Name, string Title, string RowHeading, IReadOnlyList<ReportColumn> Columns, IReadOnlyList<ReportRow> Rows);

public enum ReportFormat
{
    Hours,
    Money,
}

/// <param name="HasTotal">Whether the column is added up in a last row.</param>
public sealed record ReportColumn(string Title, ReportFormat Format, bool HasTotal = true);

/// <param name="Values">One value for each column.</param>
public sealed record ReportRow(string Label, IReadOnlyList<decimal> Values);
