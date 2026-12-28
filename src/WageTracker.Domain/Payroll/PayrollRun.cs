using WageTracker.Domain.Common;

namespace WageTracker.Domain.Payroll;

/// <summary>
/// The record kept when a finalized period is opened again to correct it, because the run itself is removed.
/// </summary>
/// <param name="GrossPay">The total the period was finalized with.</param>
public sealed record PayrollReopening(
    Guid Id, DateOnly PeriodStart, DateOnly PeriodEnd, DateTime? FinalizedAt, DateTime ReopenedAt, string Reason, decimal GrossPay)
{
    public const int MaxReasonLength = 500;
}

/// <summary>
/// Finalized payroll for one pay period. It is made when the report for the payroll accountant is created, and stores every
/// employee's statement and the company details for the report header as a snapshot. While it exists its period is locked:
/// nothing dated inside it can change.
/// </summary>
public sealed class PayrollRun(
    Guid id,
    PayPeriod period,
    DateOnly payoutDate,
    DateTime? lockedAt,
    string? companyName,
    byte[]? companyLogo,
    IReadOnlyList<PayStatement> statements,
    DateTime? sentAt = null)
{
    public Guid Id { get; } = id;

    public PayPeriod Period { get; } = period;

    public DateOnly PayoutDate { get; } = payoutDate;

    public DateTime? LockedAt { get; } = lockedAt;

    /// <summary>When the user said the report went to the payroll accountant, or null if it hasn't yet.</summary>
    public DateTime? SentAt { get; private set; } = sentAt;

    /// <summary>The company name when the run was locked.</summary>
    public string? CompanyName { get; } = companyName;

    /// <summary>The company logo when the run was locked.</summary>
    public byte[]? CompanyLogo { get; } = companyLogo;

    public IReadOnlyList<PayStatement> Statements { get; } = statements;

    public PayStatement? StatementFor(Guid employeeId) => Statements.SingleOrDefault(s => s.EmployeeId == employeeId);

    /// <summary>Finalizes a period with everyone's statements and the company details for the report header.</summary>
    public static PayrollRun Lock(
        PayPeriod period, DateOnly payoutDate, IReadOnlyList<PayStatement> statements, DateTime lockedAt, string? companyName, byte[]? companyLogo)
    {
        if (statements.Any(s => s.Period != period))
            throw new DomainException($"Every statement must be for pay period {period}.");
        if (statements.GroupBy(s => s.EmployeeId).Any(g => g.Count() > 1))
            throw new DomainException("An employee can have only one statement per pay period.");
        return new PayrollRun(Guid.NewGuid(), period, payoutDate, lockedAt, companyName, companyLogo, statements);
    }

    /// <summary>Notes that the report was sent to the payroll accountant, or with null that it wasn't after all.</summary>
    public void SetSent(DateTime? sentAt) => SentAt = sentAt;

    /// <summary>The record to keep when the run is removed to open its period again.</summary>
    public PayrollReopening Reopen(string reason, DateTime reopenedAt)
    {
        var trimmed = reason.Trim();
        if (trimmed.Length == 0)
            throw new DomainException("Enter the reason for reopening the pay period.");
        if (trimmed.Length > PayrollReopening.MaxReasonLength)
            throw new DomainException($"The reason can be at most {PayrollReopening.MaxReasonLength} characters.");
        return new PayrollReopening(
            Guid.NewGuid(), Period.Start, Period.End, LockedAt, reopenedAt, trimmed, Statements.Sum(s => s.GrossPay));
    }
}
