using WageTracker.Domain.Common;

namespace WageTracker.Domain.Employees;

/// <summary>
/// What an employee's pay is figured from. A change starts on a given day, and the terms before it are kept on the
/// <see cref="Employee"/>, so hours already worked keep the pay they were worked for.
/// </summary>
public sealed record PayTerms
{
    /// <summary>Time and a half, the least the law usually allows for overtime.</summary>
    public const decimal UsualLeastOvertimePercentage = 50m;

    public PayTerms(EmploymentType employmentType, Compensation compensation, decimal overtimePercentage)
    {
        if (overtimePercentage < 0)
            throw new DomainException("Overtime percentage cannot be negative.");
        EmploymentType = employmentType;
        Compensation = compensation;
        OvertimePercentage = overtimePercentage;
    }

    public EmploymentType EmploymentType { get; }

    public Compensation Compensation { get; }

    /// <summary>
    /// The premium on top of the regular rate for overtime hours, as a percentage.
    /// 50 means overtime is paid at 1.5 times the regular rate.
    /// </summary>
    public decimal OvertimePercentage { get; }
}

/// <summary>Terms that have been replaced.</summary>
/// <param name="Through">The last day they applied.</param>
public sealed record PastPayTerms(DateOnly Through, PayTerms Terms);
