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

public enum PayrollRunStatus
{
    Open,
    Locked,
}

/// <summary>
/// Payroll for one pay period. It is locked when the report for the payroll accountant is created,
/// which stores every employee's statement and the company details for the report header as a
/// snapshot. After that, nothing dated inside the period can change.
/// </summary>
public sealed class PayrollRun
{
    private readonly List<PayStatement> _statements;

    public PayrollRun(PayPeriod period, DateOnly payoutDate)
        : this(Guid.NewGuid(), period, payoutDate, PayrollRunStatus.Open, null, null, null, [])
    {
    }

    public PayrollRun(
        Guid id,
        PayPeriod period,
        DateOnly payoutDate,
        PayrollRunStatus status,
        DateTime? lockedAt,
        string? companyName,
        byte[]? companyLogo,
        IEnumerable<PayStatement> statements,
        DateTime? sentAt = null)
    {
        Id = id;
        Period = period;
        PayoutDate = payoutDate;
        Status = status;
        LockedAt = lockedAt;
        CompanyName = companyName;
        CompanyLogo = companyLogo;
        _statements = statements.ToList();
        SentAt = sentAt;
    }

    public Guid Id { get; }

    public PayPeriod Period { get; }

    public DateOnly PayoutDate { get; }

    public PayrollRunStatus Status { get; private set; }

    public bool IsLocked => Status == PayrollRunStatus.Locked;

    public DateTime? LockedAt { get; private set; }

    /// <summary>When the user said the report went to the payroll accountant, or null if it hasn't yet.</summary>
    public DateTime? SentAt { get; private set; }

    /// <summary>The company name when the run was locked.</summary>
    public string? CompanyName { get; private set; }

    /// <summary>The company logo when the run was locked.</summary>
    public byte[]? CompanyLogo { get; private set; }

    public IReadOnlyList<PayStatement> Statements => _statements;

    public PayStatement? StatementFor(Guid employeeId) => _statements.SingleOrDefault(s => s.EmployeeId == employeeId);

    /// <summary>
    /// Locks the run with the final statements and the company details for the report header. Called when
    /// the payroll report is created.
    /// </summary>
    public void Lock(IEnumerable<PayStatement> statements, DateTime lockedAt, string? companyName, byte[]? companyLogo)
    {
        if (IsLocked)
            throw new DomainException($"Pay period {Period} is already locked.");

        var final = statements.ToList();
        if (final.Any(s => s.Period != Period))
            throw new DomainException($"Every statement must be for pay period {Period}.");
        if (final.GroupBy(s => s.EmployeeId).Any(g => g.Count() > 1))
            throw new DomainException("An employee can have only one statement per pay period.");

        _statements.Clear();
        _statements.AddRange(final);
        Status = PayrollRunStatus.Locked;
        LockedAt = lockedAt;
        CompanyName = companyName;
        CompanyLogo = companyLogo;
    }

    /// <summary>Notes that the report was sent to the payroll accountant, or with null that it wasn't after all.</summary>
    public void SetSent(DateTime? sentAt)
    {
        if (!IsLocked)
            throw new DomainException($"Pay period {Period} is not finalized, so there is no report to send.");
        SentAt = sentAt;
    }

    /// <summary>Checks that the run can be opened again, and returns the record of it to keep.</summary>
    public PayrollReopening Reopen(string reason, DateTime reopenedAt)
    {
        if (!IsLocked)
            throw new DomainException($"Pay period {Period} is not finalized.");
        var trimmed = reason.Trim();
        if (trimmed.Length == 0)
            throw new DomainException("Enter the reason for reopening the pay period.");
        if (trimmed.Length > PayrollReopening.MaxReasonLength)
            throw new DomainException($"The reason can be at most {PayrollReopening.MaxReasonLength} characters.");
        return new PayrollReopening(
            Guid.NewGuid(), Period.Start, Period.End, LockedAt, reopenedAt, trimmed, _statements.Sum(s => s.GrossPay));
    }

    /// <summary>Throws if <paramref name="date"/> is inside this period and the period is locked.</summary>
    public void EnsureCanChange(DateOnly date)
    {
        if (IsLocked && Period.Contains(date))
            throw new DomainException($"Pay period {Period} is locked, so {date:yyyy-MM-dd} cannot be changed.");
    }

    /// <summary>Throws if any part of [start, end) is inside this period and the period is locked.</summary>
    public void EnsureCanChange(DateTime start, DateTime end)
    {
        if (IsLocked && start < Period.EndsAt && Period.StartsAt < end)
            throw new DomainException($"Pay period {Period} is locked, so time inside it cannot be changed.");
    }
}
