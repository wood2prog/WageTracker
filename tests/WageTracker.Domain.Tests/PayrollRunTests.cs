using WageTracker.Domain.Common;
using WageTracker.Domain.Payroll;
using static WageTracker.Domain.Tests.TestData;

namespace WageTracker.Domain.Tests;

public class PayrollRunTests
{
    private static readonly PayPeriod Period = Settings().PeriodContaining(Sunday);

    private static PayStatement Statement() =>
        PayStatement.Calculate(Hourly(), Period, Settings(), new PayInputs([], [], [], null, 0));

    private static PayrollRun Lock(PayPeriod period, params PayStatement[] statements) =>
        PayrollRun.Lock(period, new DateOnly(2026, 10, 10), statements, new DateTime(2026, 9, 14, 9, 0, 0), null, null);

    [Fact]
    public void Locking_stores_the_statements()
    {
        var statement = Statement();

        Assert.Same(statement, Lock(Period, statement).StatementFor(statement.EmployeeId));
    }

    [Fact]
    public void Statements_must_be_for_the_runs_period() =>
        Assert.Throws<DomainException>(() => Lock(Settings().PeriodContaining(Sunday.AddDays(7)), Statement()));

    [Fact]
    public void An_employee_has_one_statement_per_period()
    {
        var statement = Statement();

        Assert.Throws<DomainException>(() => Lock(Period, statement, statement));
    }

    [Fact]
    public void Time_that_reaches_into_a_period_overlaps_it()
    {
        var saturdayNight = new DateTime(2026, 9, 12, 22, 0, 0);

        Assert.True(Period.Overlaps(saturdayNight, saturdayNight.AddHours(5)));
        Assert.False(Period.Overlaps(saturdayNight.AddHours(2), saturdayNight.AddHours(5)));
    }
}
