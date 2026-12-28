using Microsoft.Data.Sqlite;
using WageTracker.Application.Abstractions;
using WageTracker.Domain.Employees;

namespace WageTracker.Infrastructure.Persistence;

public sealed class SqliteEmployeeRepository(SqliteConnectionFactory db) : IEmployeeRepository
{
    public async Task<Employee?> GetAsync(Guid id) =>
        (await LoadAsync("WHERE e.id = $id", ("$id", id))).SingleOrDefault();

    public async Task<IReadOnlyList<Employee>> ListAsync() => await LoadAsync("");

    public async Task AddAsync(Employee employee)
    {
        await using var connection = await db.OpenAsync();
        using var tx = connection.BeginTransaction();
        connection.Execute(tx, """
            INSERT INTO employees (id, first_name, last_name, birth_date, hire_date, end_date, employment_type,
                compensation_type, compensation_amount, overtime_eligible, overtime_percentage, vacation_days_permitted,
                time_recording)
            VALUES ($id, $first, $last, $birth, $hire, $end, $employment, $compType, $amount, $otEligible, $otPct, $vacation,
                $recording)
            """, Parameters(employee));
        SaveTimeOffHours(connection, tx, employee);
        SavePastPayTerms(connection, tx, employee);
        tx.Commit();
    }

    public async Task UpdateAsync(Employee employee)
    {
        await using var connection = await db.OpenAsync();
        using var tx = connection.BeginTransaction();
        connection.Execute(tx, """
            UPDATE employees SET first_name = $first, last_name = $last, birth_date = $birth, hire_date = $hire,
                end_date = $end, employment_type = $employment, compensation_type = $compType,
                compensation_amount = $amount, overtime_eligible = $otEligible, overtime_percentage = $otPct,
                vacation_days_permitted = $vacation, time_recording = $recording
            WHERE id = $id
            """, Parameters(employee));
        connection.Execute(tx, "DELETE FROM employee_time_off_hours WHERE employee_id = $id", ("$id", employee.Id));
        SaveTimeOffHours(connection, tx, employee);
        connection.Execute(tx, "DELETE FROM employee_past_pay_terms WHERE employee_id = $id", ("$id", employee.Id));
        SavePastPayTerms(connection, tx, employee);
        tx.Commit();
    }

    public async Task RemoveAsync(Guid id)
    {
        await using var connection = await db.OpenAsync();
        connection.Execute(null, "DELETE FROM employees WHERE id = $id", ("$id", id)); // time-off hours and past pay cascade
    }

    private async Task<List<Employee>> LoadAsync(string where, params (string, object?)[] parameters)
    {
        await using var connection = await db.OpenAsync();
        var pastTerms = (await connection.QueryAsync(
                $"SELECT p.* FROM employee_past_pay_terms p JOIN employees e ON e.id = p.employee_id {where}",
                r => (EmployeeId: r.Guid("employee_id"), Terms: new PastPayTerms(r.Date("through_date"), MapPayTerms(r))),
                parameters))
            .ToLookup(p => p.EmployeeId, p => p.Terms);
        var employees = await connection.QueryAsync($"SELECT e.* FROM employees e {where}", r => Map(r, pastTerms), parameters);
        var overrides = (await connection.QueryAsync(
                $"SELECT h.* FROM employee_time_off_hours h JOIN employees e ON e.id = h.employee_id {where}",
                r => (EmployeeId: r.Guid("employee_id"), TypeId: r.Guid("time_off_type_id"), Hours: r.Decimal("hours_per_day")),
                parameters))
            .ToLookup(o => o.EmployeeId);

        foreach (var employee in employees)
        {
            foreach (var o in overrides[employee.Id])
                employee.TimeOffHours.Set(o.TypeId, o.Hours);
        }
        return employees;
    }

    /// <summary>Reads the pay terms columns, which employees and employee_past_pay_terms share.</summary>
    private static PayTerms MapPayTerms(SqliteDataReader r)
    {
        var amount = r.Decimal("compensation_amount");
        var compensation = r.Enum<CompensationType>("compensation_type") == CompensationType.Salary
            ? Compensation.Salary(amount, r.Bool("overtime_eligible"))
            : Compensation.Hourly(amount);
        return new PayTerms(r.Enum<EmploymentType>("employment_type"), compensation, r.Decimal("overtime_percentage"));
    }

    private static Employee Map(SqliteDataReader r, ILookup<Guid, PastPayTerms> pastTerms)
    {
        var id = r.Guid("id");
        var terms = MapPayTerms(r);
        var employee = new Employee(
            id,
            r.Text("first_name"),
            r.Text("last_name"),
            r.DateOrNull("birth_date"),
            r.Date("hire_date"),
            r.DateOrNull("end_date"),
            terms.EmploymentType,
            terms.Compensation,
            terms.OvertimePercentage,
            r.Int("vacation_days_permitted"),
            pastTerms[id]);
        employee.ChangeTimeRecording(r.Enum<TimeRecording>("time_recording"));
        return employee;
    }

    private static (string, object?)[] Parameters(Employee e) =>
    [
        ("$id", e.Id), ("$first", e.FirstName), ("$last", e.LastName), ("$birth", e.BirthDate),
        ("$hire", e.HireDate), ("$end", e.EndDate), ("$employment", e.EmploymentType),
        ("$compType", e.Compensation.Type), ("$amount", e.Compensation.Amount),
        ("$otEligible", e.Compensation.OvertimeEligible), ("$otPct", e.OvertimePercentage),
        ("$vacation", e.VacationDaysPermitted), ("$recording", e.TimeRecording),
    ];

    private static void SavePastPayTerms(SqliteConnection connection, SqliteTransaction tx, Employee employee)
    {
        foreach (var (through, terms) in employee.PastPayTerms)
        {
            connection.Execute(tx, """
                INSERT INTO employee_past_pay_terms (employee_id, through_date, employment_type, compensation_type,
                    compensation_amount, overtime_eligible, overtime_percentage)
                VALUES ($e, $through, $employment, $compType, $amount, $otEligible, $otPct)
                """,
                ("$e", employee.Id), ("$through", through), ("$employment", terms.EmploymentType),
                ("$compType", terms.Compensation.Type), ("$amount", terms.Compensation.Amount),
                ("$otEligible", terms.Compensation.OvertimeEligible), ("$otPct", terms.OvertimePercentage));
        }
    }

    private static void SaveTimeOffHours(SqliteConnection connection, SqliteTransaction tx, Employee employee)
    {
        foreach (var (typeId, hours) in employee.TimeOffHours.Entries)
        {
            connection.Execute(tx,
                "INSERT INTO employee_time_off_hours (employee_id, time_off_type_id, hours_per_day) VALUES ($e, $t, $h)",
                ("$e", employee.Id), ("$t", typeId), ("$h", hours));
        }
    }
}
