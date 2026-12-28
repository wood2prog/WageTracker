using WageTracker.Application.Abstractions;
using WageTracker.Application.Payroll;

namespace WageTracker.Application.Reports;

/// <summary>
/// Each employee's hourly rate and compensated hours for the period, split into regular and overtime. An open period gives a
/// preview. Salaried employees show the hours their salary covers, not the hours recorded, and their equivalent hourly rate.
/// </summary>
public sealed class RegularAndOvertimeHoursReport(PayrollService payroll, ITableReportWriter writer) : IPeriodReport
{
    public string Name => "Regular and overtime hours";

    public bool RequiresFinalizedPeriod => false;

    public async Task<string> CreateAsync(DateOnly date)
    {
        var report = await payroll.GetReportAsync(date);
        return await writer.WriteAsync(report, new ReportTable(Name, "Regular and Overtime Hours", "Employee",
            [
                new("Hourly rate", ReportFormat.Money, HasTotal: false),
                new("Regular", ReportFormat.Hours),
                new("Overtime", ReportFormat.Hours),
                new("Total hours", ReportFormat.Hours),
            ],
            report.Run.Statements.Select(s => new ReportRow(s.EmployeeName,
                [s.HourlyRate, s.CompensatedRegularHours, s.CompensatedOvertimeHours, s.CompensatedHours])).ToList()));
    }
}
