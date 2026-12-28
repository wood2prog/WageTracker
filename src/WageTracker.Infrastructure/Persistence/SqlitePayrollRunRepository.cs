using Microsoft.Data.Sqlite;
using WageTracker.Application.Abstractions;
using WageTracker.Domain.Calendar;
using WageTracker.Domain.Employees;
using WageTracker.Domain.Payroll;

namespace WageTracker.Infrastructure.Persistence;

/// <summary>
/// Saves payroll runs with their statements, which are the snapshot kept when a period is locked. The status column is always
/// 'Locked', since only finalized runs are saved.
/// </summary>
public sealed class SqlitePayrollRunRepository(SqliteConnectionFactory db) : IPayrollRunRepository
{
    public async Task<PayrollRun?> GetContainingAsync(DateOnly date) =>
        (await LoadAsync("WHERE period_start <= $d AND period_end >= $d", ("$d", date))).SingleOrDefault();

    public async Task<PayrollRun?> GetEndingOnAsync(DateOnly end) =>
        (await LoadAsync("WHERE period_end = $d", ("$d", end))).SingleOrDefault();

    public async Task<IReadOnlyList<PayPeriod>> ListLockedPeriodsAsync(DateOnly from, DateOnly to) =>
        await ListPeriodsAsync("WHERE period_start <= $to AND period_end >= $from ORDER BY period_start", ("$from", from), ("$to", to));

    public async Task<PayPeriod?> GetLatestLockedPeriodAsync() =>
        (await ListPeriodsAsync("ORDER BY period_start DESC LIMIT 1")).SingleOrDefault();

    public async Task<PayrollRun?> GetOldestUnsentAsync() =>
        (await LoadAsync("WHERE sent_at IS NULL ORDER BY period_start LIMIT 1")).SingleOrDefault();

    public async Task<bool> HasStatementForAsync(Guid employeeId)
    {
        await using var connection = await db.OpenAsync();
        return (await connection.QueryAsync(
            "SELECT run_id FROM pay_statements WHERE employee_id = $e LIMIT 1", r => r.Guid("run_id"), ("$e", employeeId))).Count > 0;
    }

    public async Task SaveSentAsync(PayrollRun run)
    {
        await using var connection = await db.OpenAsync();
        connection.Execute(null, "UPDATE payroll_runs SET sent_at = $sentAt WHERE id = $id", ("$sentAt", run.SentAt), ("$id", run.Id));
    }

    public async Task AddAsync(PayrollRun run)
    {
        await using var connection = await db.OpenAsync();
        using var tx = connection.BeginTransaction();

        connection.Execute(tx, """
            INSERT INTO payroll_runs (id, period_start, period_end, week_count, payout_date, status, locked_at,
                company_name, company_logo, sent_at)
            VALUES ($id, $start, $end, $weeks, $payout, 'Locked', $lockedAt, $companyName, $companyLogo, $sentAt)
            """,
            ("$id", run.Id), ("$start", run.Period.Start), ("$end", run.Period.End), ("$weeks", run.Period.WeekCount),
            ("$payout", run.PayoutDate), ("$lockedAt", run.LockedAt),
            ("$companyName", run.CompanyName), ("$companyLogo", run.CompanyLogo), ("$sentAt", run.SentAt));

        foreach (var s in run.Statements)
        {
            connection.Execute(tx, """
                INSERT INTO pay_statements (run_id, employee_id, employee_name, compensation_type, hourly_rate, overtime_multiplier,
                    overtime_eligible, base_pay, overtime_pay, deferred_overtime_pay, vacation_days_paid_out, vacation_payout,
                    vacation_days_carried_over, vacation_days_expired)
                VALUES ($run, $e, $name, $type, $rate, $multiplier, $otEligible, $base, $ot, $deferred, $vacationDays, $vacationPay, $carried, $expired)
                """,
                ("$run", run.Id), ("$e", s.EmployeeId), ("$name", s.EmployeeName), ("$type", s.CompensationType), ("$rate", s.HourlyRate),
                ("$multiplier", s.OvertimeMultiplier), ("$otEligible", s.OvertimeEligible), ("$base", s.BasePay), ("$ot", s.OvertimePay),
                ("$deferred", s.DeferredOvertimePay), ("$vacationDays", s.VacationDaysPaidOut), ("$vacationPay", s.VacationPayout),
                ("$carried", s.VacationDaysCarriedOver), ("$expired", s.VacationDaysExpired));

            foreach (var w in s.Weeks)
            {
                connection.Execute(tx, """
                    INSERT INTO pay_statement_weeks (run_id, employee_id, week_start, worked_hours, time_off_hours, overtime_hours, salary_hours)
                    VALUES ($run, $e, $week, $worked, $timeOff, $ot, $salary)
                    """,
                    ("$run", run.Id), ("$e", s.EmployeeId), ("$week", w.Week.Start), ("$worked", w.WorkedHours),
                    ("$timeOff", w.TimeOffHours), ("$ot", w.OvertimeHours), ("$salary", w.SalaryHours));
            }
        }
        tx.Commit();
    }

    public async Task ReopenAsync(PayrollRun run, PayrollReopening reopening)
    {
        await using var connection = await db.OpenAsync();
        using var tx = connection.BeginTransaction();
        connection.Execute(tx, """
            INSERT INTO payroll_reopenings (id, period_start, period_end, finalized_at, reopened_at, reason, gross_pay)
            VALUES ($id, $start, $end, $finalizedAt, $reopenedAt, $reason, $gross)
            """,
            ("$id", reopening.Id), ("$start", reopening.PeriodStart), ("$end", reopening.PeriodEnd),
            ("$finalizedAt", reopening.FinalizedAt), ("$reopenedAt", reopening.ReopenedAt), ("$reason", reopening.Reason),
            ("$gross", reopening.GrossPay));
        connection.Execute(tx, "DELETE FROM payroll_runs WHERE id = $id", ("$id", run.Id)); // its statements cascade
        tx.Commit();
    }

    public async Task<IReadOnlyList<PayrollReopening>> ListReopeningsAsync(DateOnly periodStart)
    {
        await using var connection = await db.OpenAsync();
        return await connection.QueryAsync(
            "SELECT * FROM payroll_reopenings WHERE period_start = $start ORDER BY reopened_at",
            r => new PayrollReopening(r.Guid("id"), r.Date("period_start"), r.Date("period_end"), r.DateTimeOrNull("finalized_at"),
                r.DateTime("reopened_at"), r.Text("reason"), r.Decimal("gross_pay")),
            ("$start", periodStart));
    }

    private async Task<List<PayPeriod>> ListPeriodsAsync(string whereAndOrder, params (string, object?)[] parameters)
    {
        await using var connection = await db.OpenAsync();
        return await connection.QueryAsync($"SELECT period_start, week_count FROM payroll_runs {whereAndOrder}",
            r => new PayPeriod(new WorkWeek(r.Date("period_start")), r.Int("week_count")), parameters);
    }

    private async Task<List<PayrollRun>> LoadAsync(string whereAndOrder, params (string, object?)[] parameters)
    {
        await using var connection = await db.OpenAsync();
        var runs = await connection.QueryAsync($"SELECT * FROM payroll_runs {whereAndOrder}", r => new
        {
            Id = r.Guid("id"),
            Period = new PayPeriod(new WorkWeek(r.Date("period_start")), r.Int("week_count")),
            PayoutDate = r.Date("payout_date"),
            LockedAt = r.DateTimeOrNull("locked_at"),
            CompanyName = r.TextOrNull("company_name"),
            CompanyLogo = r.BlobOrNull("company_logo"),
            SentAt = r.DateTimeOrNull("sent_at"),
        }, parameters);

        var result = new List<PayrollRun>();
        foreach (var run in runs)
        {
            var statements = await LoadStatementsAsync(connection, run.Id, run.Period, run.PayoutDate);
            result.Add(new PayrollRun(run.Id, run.Period, run.PayoutDate, run.LockedAt,
                run.CompanyName, run.CompanyLogo, statements, run.SentAt));
        }
        return result;
    }

    private static async Task<List<PayStatement>> LoadStatementsAsync(
        SqliteConnection connection, Guid runId, PayPeriod period, DateOnly payoutDate)
    {
        var weeks = (await connection.QueryAsync("SELECT * FROM pay_statement_weeks WHERE run_id = $run ORDER BY week_start",
                r => (EmployeeId: r.Guid("employee_id"), Week: new WeekSummary(
                    new WorkWeek(r.Date("week_start")), r.Decimal("worked_hours"), r.Decimal("time_off_hours"), r.Decimal("overtime_hours"),
                    r.DecimalOrNull("salary_hours"))),
                ("$run", runId)))
            .ToLookup(w => w.EmployeeId, w => w.Week);

        return await connection.QueryAsync("SELECT * FROM pay_statements WHERE run_id = $run", r =>
        {
            var employeeId = r.Guid("employee_id");
            return new PayStatement(
                employeeId,
                r.Text("employee_name"),
                period,
                payoutDate,
                weeks[employeeId].ToList(),
                r.Enum<CompensationType>("compensation_type"),
                r.Decimal("hourly_rate"),
                r.Decimal("overtime_multiplier"),
                r.Bool("overtime_eligible"),
                r.Decimal("base_pay"),
                r.Decimal("overtime_pay"),
                r.Decimal("deferred_overtime_pay"),
                r.Int("vacation_days_paid_out"),
                r.Decimal("vacation_payout"),
                r.Int("vacation_days_carried_over"),
                r.Int("vacation_days_expired"));
        }, ("$run", runId));
    }
}
