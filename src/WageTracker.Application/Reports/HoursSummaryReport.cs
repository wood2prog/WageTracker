using WageTracker.Application.Abstractions;
using WageTracker.Application.Payroll;

namespace WageTracker.Application.Reports;

/// <summary>Each employee's total compensated hours for the period. An open period gives a preview.</summary>
public sealed class HoursSummaryReport(PayrollService payroll, ITableReportWriter writer) : IPeriodReport
{
    public string Name => "Hours summary";

    public bool RequiresFinalizedPeriod => false;

    public async Task<string> CreateAsync(DateOnly date)
    {
        var report = await payroll.GetReportAsync(date);
        return await writer.WriteAsync(report, new ReportTable("Hours", "Hours Summary", "Employee",
            [new("Paid hours", ReportFormat.Hours)],
            report.Run.Statements.Select(s => new ReportRow(s.EmployeeName, [s.CompensatedHours])).ToList()));
    }
}
