using WageTracker.Application.Payroll;
using WageTracker.Application.Reports;

namespace WageTracker.Application.Abstractions;

/// <summary>Produces a report that is one table. The format is up to Infrastructure.</summary>
public interface ITableReportWriter
{
    /// <param name="report">The pay period and company for the page header.</param>
    /// <returns>Where the report was written, such as a file path, to show the user.</returns>
    Task<string> WriteAsync(PayrollReport report, ReportTable table);
}
