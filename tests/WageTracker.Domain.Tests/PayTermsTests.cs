using WageTracker.Domain.Common;
using WageTracker.Domain.Employees;
using WageTracker.Domain.Payroll;
using static WageTracker.Domain.Tests.TestData;

namespace WageTracker.Domain.Tests;

public class PayTermsTests
{
    private static PayTerms Rate(decimal rate) => new(EmploymentType.FullTime, Compensation.Hourly(rate), 50m);

    private static decimal RateOn(Employee e, DateOnly date) => e.PayTermsOn(date).Compensation.Amount;

    [Fact]
    public void A_change_keeps_the_terms_before_it()
    {
        var ada = Hourly(20m);

        ada.ChangePayTerms(Rate(25m), Sunday);
        ada.ChangePayTerms(Rate(30m), Sunday.AddDays(14));

        Assert.Equal([20m, 25m, 25m, 30m],
            new[] { -1, 0, 13, 14 }.Select(days => RateOn(ada, Sunday.AddDays(days))));
        Assert.Equal(30m, ada.Compensation.Amount);
    }

    [Fact]
    public void An_earlier_change_replaces_later_ones()
    {
        var ada = Hourly(20m);
        ada.ChangePayTerms(Rate(25m), Sunday.AddDays(14));

        ada.ChangePayTerms(Rate(22m), Sunday);

        Assert.Equal([20m, 22m, 22m], new[] { -1, 0, 14 }.Select(days => RateOn(ada, Sunday.AddDays(days))));
        Assert.Single(ada.PastPayTerms);
    }

    [Fact]
    public void Changing_the_same_day_again_replaces_the_change()
    {
        var ada = Hourly(20m);
        ada.ChangePayTerms(Rate(25m), Sunday);

        ada.ChangePayTerms(Rate(26m), Sunday);
        Assert.Equal((20m, 26m), (RateOn(ada, Sunday.AddDays(-1)), RateOn(ada, Sunday)));

        ada.ChangePayTerms(Rate(20m), Sunday); // undone
        Assert.Empty(ada.PastPayTerms);
    }

    [Fact]
    public void A_change_from_the_hire_date_leaves_no_history()
    {
        var ada = Hourly(20m);
        ada.ChangePayTerms(Rate(25m), Sunday);

        ada.ChangePayTerms(Rate(30m), ada.HireDate);

        Assert.Empty(ada.PastPayTerms);
        Assert.Equal(30m, RateOn(ada, Sunday.AddDays(-1)));
    }

    [Fact]
    public void A_statement_uses_the_terms_on_the_first_day_of_the_period()
    {
        var ada = Hourly(20m);
        ada.ChangePayTerms(new PayTerms(EmploymentType.FullTime, Compensation.Hourly(30m), 100m), Sunday.AddDays(7));
        var settings = Settings();
        var entries = WorkWeek(ada, 9m).Concat(WorkWeek(ada, 9m, Sunday.AddDays(7))).ToList();

        decimal Gross(DateOnly day) => PayStatement.Calculate(
            ada, settings.PeriodContaining(day), settings, new PayInputs(entries, [], [], null, 0)).GrossPay;

        Assert.Equal(40m * 20m + 5m * 30m, Gross(Sunday));
        Assert.Equal(40m * 30m + 5m * 60m, Gross(Sunday.AddDays(7)));
    }

    [Fact]
    public void The_overtime_percentage_cannot_be_negative() =>
        Assert.Throws<DomainException>(() => new PayTerms(EmploymentType.FullTime, Compensation.Hourly(20m), -1m));
}
