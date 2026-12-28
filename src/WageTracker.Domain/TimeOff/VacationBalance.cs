using WageTracker.Domain.Payroll;

namespace WageTracker.Domain.TimeOff;

/// <summary>An employee's vacation days for one calendar year.</summary>
/// <param name="CarriedIn">Days left from the year before, on top of the permitted ones.</param>
public sealed record VacationBalance(int Year, int Permitted, int Used, int CarriedIn = 0)
{
    /// <summary>
    /// Days still available. <see cref="PayrollSettings.UnusedVacation"/> says what happens to them at the end of
    /// the year. If the employee leaves, they are paid out in the final period.
    /// </summary>
    public int Remaining => Math.Max(0, Permitted + CarriedIn - Used);
}
