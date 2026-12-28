using WageTracker.Domain.Common;
using WageTracker.Domain.TimeOff;

namespace WageTracker.Domain.Employees;

public sealed class Employee
{
    private readonly List<PastPayTerms> _pastPayTerms;

    public Employee(
        string firstName,
        string lastName,
        DateOnly? birthDate,
        DateOnly hireDate,
        EmploymentType employmentType,
        Compensation compensation,
        decimal overtimePercentage,
        int vacationDaysPermitted)
        : this(Guid.NewGuid(), firstName, lastName, birthDate, hireDate, null, employmentType, compensation,
            overtimePercentage, vacationDaysPermitted)
    {
    }

    public Employee(
        Guid id,
        string firstName,
        string lastName,
        DateOnly? birthDate,
        DateOnly hireDate,
        DateOnly? endDate,
        EmploymentType employmentType,
        Compensation compensation,
        decimal overtimePercentage,
        int vacationDaysPermitted,
        IEnumerable<PastPayTerms>? pastPayTerms = null)
    {
        Id = id;
        Rename(firstName, lastName);
        BirthDate = birthDate;
        ChangeEmploymentDates(hireDate, endDate);
        PayTerms = new PayTerms(employmentType, compensation, overtimePercentage);
        _pastPayTerms = pastPayTerms?.OrderBy(p => p.Through).ToList() ?? [];
        SetVacationDaysPermitted(vacationDaysPermitted);
    }

    public Guid Id { get; }

    public string FirstName { get; private set; } = "";

    public string LastName { get; private set; } = "";

    public string FullName => $"{FirstName} {LastName}";

    /// <summary>Optional, since pay doesn't depend on it.</summary>
    public DateOnly? BirthDate { get; private set; }

    /// <summary>The first day of employment.</summary>
    public DateOnly HireDate { get; private set; }

    /// <summary>The last day of employment (inclusive), or null while still employed.</summary>
    public DateOnly? EndDate { get; private set; }

    /// <summary>The newest pay terms. They may start on a later day; see <see cref="PayTermsOn"/>.</summary>
    public PayTerms PayTerms { get; private set; }

    /// <summary>The terms before <see cref="PayTerms"/>, oldest first.</summary>
    public IReadOnlyList<PastPayTerms> PastPayTerms => _pastPayTerms;

    public EmploymentType EmploymentType => PayTerms.EmploymentType;

    public Compensation Compensation => PayTerms.Compensation;

    /// <inheritdoc cref="Employees.PayTerms.OvertimePercentage"/>
    public decimal OvertimePercentage => PayTerms.OvertimePercentage;

    public decimal OvertimeMultiplier => 1m + OvertimePercentage / 100m;

    /// <summary>Vacation days allowed per calendar year.</summary>
    public int VacationDaysPermitted { get; private set; }

    /// <summary>
    /// Optional per-employee hours for each type of time off. Any type left unset falls back to the type's default.
    /// </summary>
    public TimeOffHoursTable TimeOffHours { get; } = new();

    /// <summary>Whether hours worked are entered as time entries each day, or as one total per week.</summary>
    public TimeRecording TimeRecording { get; private set; } = TimeRecording.Daily;

    /// <summary>Only full-time employees get compensated time off (holidays, vacation, and the like).</summary>
    public bool GetsCompensatedTimeOff => EmploymentType == EmploymentType.FullTime;

    /// <summary>
    /// Adds a new employee. Unlike the constructors, which also load saved employees, this refuses pay of zero and a birth
    /// date on or after the hire date.
    /// </summary>
    public static Employee Hire(
        string firstName,
        string lastName,
        DateOnly? birthDate,
        DateOnly hireDate,
        DateOnly? endDate,
        PayTerms payTerms,
        int vacationDaysPermitted,
        TimeRecording timeRecording)
    {
        var employee = new Employee(Guid.NewGuid(), firstName, lastName, null, hireDate, endDate, payTerms.EmploymentType,
            payTerms.Compensation, payTerms.OvertimePercentage, vacationDaysPermitted);
        employee.ChangeBirthDate(birthDate);
        employee.EnsurePaid(payTerms);
        employee.ChangeTimeRecording(timeRecording);
        return employee;
    }

    private void EnsurePaid(PayTerms terms)
    {
        if (terms.Compensation.Amount <= 0)
            throw new DomainException($"Enter {FullName}'s pay. It must be more than zero.");
    }

    public void Rename(string firstName, string lastName)
    {
        if (string.IsNullOrWhiteSpace(firstName) || string.IsNullOrWhiteSpace(lastName))
            throw new DomainException("An employee needs a first and last name.");
        FirstName = firstName.Trim();
        LastName = lastName.Trim();
    }

    /// <param name="birthDate">The new birth date, or null if it isn't recorded.</param>
    public void ChangeBirthDate(DateOnly? birthDate)
    {
        if (birthDate != BirthDate && birthDate >= HireDate)
            throw new DomainException("The birth date must be before the hire date.");
        BirthDate = birthDate;
    }

    /// <param name="endDate">The last day worked, or null while still employed.</param>
    public void ChangeEmploymentDates(DateOnly hireDate, DateOnly? endDate)
    {
        if (endDate < hireDate)
            throw new DomainException("The end date cannot be before the hire date.");
        HireDate = hireDate;
        EndDate = endDate;
    }

    public bool IsEmployedOn(DateOnly date) => date >= HireDate && !(date > EndDate);

    /// <summary>Whether the employee was employed on any day from <paramref name="from"/> through <paramref name="to"/>.</summary>
    public bool IsEmployedDuring(DateOnly from, DateOnly to) => HireDate <= to && !(EndDate < from);

    /// <summary>Monday–Friday days employed from <paramref name="from"/> through <paramref name="to"/>.</summary>
    public int WeekdaysEmployed(DateOnly from, DateOnly to)
    {
        var count = 0;
        for (var date = from; date <= to; date = date.AddDays(1))
        {
            if (date.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday) && IsEmployedOn(date))
                count++;
        }
        return count;
    }

    public void EnsureEmployedOn(DateOnly date)
    {
        if (!IsEmployedOn(date))
            throw new DomainException($"{FullName} doesn't work for you on {date:MMM d, yyyy}.");
    }

    public PayTerms PayTermsOn(DateOnly date) =>
        _pastPayTerms.FirstOrDefault(p => date <= p.Through)?.Terms ?? PayTerms;

    /// <summary>
    /// Changes the pay terms from <paramref name="startingOn"/> on. Earlier days keep the terms they had, and any change
    /// that was to start on or after that day is replaced. A start on or before the hire date replaces the terms entirely.
    /// </summary>
    public void ChangePayTerms(PayTerms terms, DateOnly startingOn)
    {
        EnsurePaid(terms);
        var dayBefore = startingOn.AddDays(-1);
        var before = PayTermsOn(dayBefore);
        _pastPayTerms.RemoveAll(p => p.Through >= dayBefore);
        if (startingOn <= HireDate)
            _pastPayTerms.Clear();
        else if (before != terms)
            _pastPayTerms.Add(new PastPayTerms(dayBefore, before));
        PayTerms = terms;
    }

    /// <summary>A copy of the employee whose only pay terms are the ones that apply on <paramref name="date"/>.</summary>
    public Employee AsOf(DateOnly date)
    {
        var terms = PayTermsOn(date);
        var copy = new Employee(Id, FirstName, LastName, BirthDate, HireDate, EndDate, terms.EmploymentType,
            terms.Compensation, terms.OvertimePercentage, VacationDaysPermitted);
        copy.ChangeTimeRecording(TimeRecording);
        foreach (var (typeId, hours) in TimeOffHours.Entries)
            copy.TimeOffHours.Set(typeId, hours);
        return copy;
    }

    /// <summary>Hours already entered the other way are kept and still paid.</summary>
    public void ChangeTimeRecording(TimeRecording timeRecording) => TimeRecording = timeRecording;


    public void SetVacationDaysPermitted(int days)
    {
        if (days < 0)
            throw new DomainException("Vacation days permitted cannot be negative.");
        VacationDaysPermitted = days;
    }

    /// <summary>
    /// Hours one day of <paramref name="type"/> is worth for this employee: their own value if set,
    /// otherwise the type's global default.
    /// </summary>
    public decimal ResolveTimeOffHours(TimeOffType type) =>
        TimeOffHours.HoursFor(type.Id) ?? type.DefaultHoursPerDay;

    /// <param name="timeOff">This employee's time off; records outside <paramref name="year"/> are ignored.</param>
    /// <param name="carriedIn">Days brought from the year before.</param>
    public VacationBalance VacationBalance(int year, TimeOffType vacationType, IEnumerable<CompensatedTimeOff> timeOff, int carriedIn = 0)
    {
        if (!vacationType.IsVacation)
            throw new DomainException($"{vacationType.Name} is not the vacation type.");
        var used = timeOff.Count(t =>
            t.EmployeeId == Id && t.TimeOffTypeId == vacationType.Id && t.Date.Year == year);
        return new VacationBalance(year, VacationDaysPermitted, used, carriedIn);
    }

    /// <summary>
    /// Books one day of compensated time off. Only full-time employees can book. Holidays come from the
    /// company calendar and cannot be booked, and nothing can be booked on a company holiday. Archived
    /// types cannot be booked, an employee can have only one day off per date, and vacation days cannot
    /// go over the yearly allowance.
    /// </summary>
    /// <param name="existingTimeOff">This employee's time off, including at least the calendar year of <paramref name="date"/>.</param>
    /// <param name="vacationCarriedIn">Vacation days brought into that year.</param>
    public CompensatedTimeOff BookTimeOff(
        DateOnly date, TimeOffType type, IEnumerable<CompensatedTimeOff> existingTimeOff, HolidayCalendar holidays,
        int vacationCarriedIn = 0)
    {
        EnsureEmployedOn(date);
        if (PayTermsOn(date).EmploymentType != EmploymentType.FullTime)
            throw new DomainException($"{FullName} is part-time and does not get compensated time off.");
        if (type.IsHoliday)
            throw new DomainException("Holidays come from the company holiday calendar and cannot be booked.");
        if (type.IsArchived)
            throw new DomainException($"{type.Name} is archived and can no longer be booked.");
        if (holidays.IsHoliday(date))
            throw new DomainException($"{date:MMM d, yyyy} is a company holiday.");

        var existing = existingTimeOff.Where(t => t.EmployeeId == Id).ToList();
        if (existing.Any(t => t.Date == date))
            throw new DomainException($"{FullName} already has time off on {date:MMM d, yyyy}.");
        if (type.IsVacation && VacationBalance(date.Year, type, existing, vacationCarriedIn).Remaining == 0)
            throw new DomainException($"{FullName} has no vacation days left in {date.Year}.");

        return new CompensatedTimeOff(Guid.NewGuid(), Id, date, type.Id);
    }
}
