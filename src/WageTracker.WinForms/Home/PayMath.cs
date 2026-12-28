using WageTracker.Application.Payroll;
using WageTracker.Domain.Common;
using WageTracker.Domain.Employees;
using WageTracker.WinForms.Common;

namespace WageTracker.WinForms.Home;

/// <summary>Explains how someone's pay was worked out, in plain sentences.</summary>
internal static class PayMath
{
    public static string Explain(PayStatementDto s)
    {
        var lines = new List<string>();
        if (s.CompensationType == CompensationType.Salary)
        {
            lines.Add($"Salary for this pay period: {Formats.Money(s.BasePay)}.");
            if (s.OvertimePay > 0)
                lines.Add($"Overtime: {Formats.Money(s.OvertimePay)}.");
            if (s.DeferredOvertimePay > 0)
                lines.Add($"{Formats.Money(s.DeferredOvertimePay)} of overtime from this pay period is paid next time.");
        }
        else
        {
            var regular = s.WorkedHours + s.TimeOffHours - s.OvertimeHours;
            lines.Add($"{Hours(s.WorkedHours)} worked"
                + (s.TimeOffHours > 0 ? $" + {Hours(s.TimeOffHours)} of holidays and time off" : "")
                + (regular > 0 ? $". {Hours(regular)} at {Formats.Money(s.HourlyRate)}: {Formats.Money(s.BasePay)}." : "."));
            var overtimeRate = s.HourlyRate * s.OvertimeMultiplier;
            var overtime = Rounding.Money(s.OvertimeHours * overtimeRate);
            if (s.OvertimeHours > 0)
                lines.Add($"{Hours(s.OvertimeHours)} of overtime at {Formats.Money(overtimeRate)}: {Formats.Money(overtime)}.");
            if (s.OvertimePay > overtime)
                lines.Add($"Overtime from the last pay period: {Formats.Money(s.OvertimePay - overtime)}.");
        }
        if (s.VacationDaysPaidOut > 0)
            lines.Add($"{s.VacationDaysPaidOut} unused vacation {(s.VacationDaysPaidOut == 1 ? "day" : "days")}: {Formats.Money(s.VacationPayout)}.");
        return string.Join("\n", lines);
    }

    private static string Hours(decimal hours) => $"{hours:0.##} {(hours == 1 ? "hour" : "hours")}";
}
