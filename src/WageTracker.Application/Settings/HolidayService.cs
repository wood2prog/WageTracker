using WageTracker.Application.Abstractions;
using WageTracker.Application.Common;
using WageTracker.Domain.TimeOff;

namespace WageTracker.Application.Settings;

/// <summary>The company holiday calendar on the settings page. Every change returns the updated list.</summary>
public sealed class HolidayService(IPayrollSettingsRepository settings)
{
    /// <summary>The holidays offered at first-time setup, in calendar order, each with its next date from <paramref name="today"/>.</summary>
    public static IReadOnlyList<CommonHolidayDto> ListCommon(DateOnly today) =>
        CommonHoliday.All.Select(h => new CommonHolidayDto(h.Name, HolidayRuleDto.From(h.Rule), h.NextFrom(today), h.IsUsual)).ToList();

    public async Task<IReadOnlyList<CompanyHolidayDto>> ListAsync() =>
        (await settings.RequireAsync()).Holidays.Holidays.Select(CompanyHolidayDto.From).ToList();

    /// <summary>Holidays credited from <paramref name="from"/> through <paramref name="to"/>, in date order.</summary>
    public async Task<IReadOnlyList<ObservedHolidayDto>> ListObservedAsync(DateOnly from, DateOnly to) =>
        (await settings.RequireAsync()).Holidays.Between(from, to)
            .Select(h => new ObservedHolidayDto(h.HolidayId, h.Name, h.Date))
            .ToList();

    /// <summary>Each holiday with the date it is credited for <paramref name="year"/>: the observed date if set, otherwise the rule's date.</summary>
    public async Task<IReadOnlyList<ObservedHolidayDto>> ListForYearAsync(int year) =>
        (await settings.RequireAsync()).Holidays.Holidays
            .Select(h => new ObservedHolidayDto(h.Id, h.Name, h.DateIn(year)))
            .ToList();

    public Task<IReadOnlyList<CompanyHolidayDto>> AddAsync(string name, HolidayRuleDto rule) =>
        ChangeAsync(c => c.Add(name, rule.ToRule()));

    /// <summary>Adds several holidays at once, or none if any of them can't be.</summary>
    public Task<IReadOnlyList<CompanyHolidayDto>> AddAsync(IReadOnlyList<HolidayInput> holidays) => ChangeAsync(c =>
    {
        foreach (var holiday in holidays)
            c.Add(holiday.Name, holiday.Rule.ToRule());
    });

    /// <summary>The common holidays that aren't in the calendar, by name or by rule.</summary>
    public async Task<IReadOnlyList<CommonHolidayDto>> ListMissingCommonAsync(DateOnly today)
    {
        var existing = await ListAsync();
        return ListCommon(today)
            .Where(c => !existing.Any(e => e.Rule == c.Rule || string.Equals(e.Name, c.Name, StringComparison.OrdinalIgnoreCase)))
            .ToList();
    }

    public Task<IReadOnlyList<CompanyHolidayDto>> RenameAsync(Guid id, string name) =>
        ChangeAsync(c => c.Rename(id, name));

    /// <summary>Changing the rule clears the holiday's observed dates.</summary>
    public Task<IReadOnlyList<CompanyHolidayDto>> ChangeRuleAsync(Guid id, HolidayRuleDto rule) =>
        ChangeAsync(c => c.ChangeRule(id, rule.ToRule()));

    public Task<IReadOnlyList<CompanyHolidayDto>> SetObservedDateAsync(Guid id, int year, DateOnly date) =>
        ChangeAsync(c => c.SetObservedDate(id, year, date));

    public Task<IReadOnlyList<CompanyHolidayDto>> ClearObservedDateAsync(Guid id, int year) =>
        ChangeAsync(c => c.ClearObservedDate(id, year));

    public Task<IReadOnlyList<CompanyHolidayDto>> RemoveAsync(Guid id) =>
        ChangeAsync(c => c.Remove(id));

    private async Task<IReadOnlyList<CompanyHolidayDto>> ChangeAsync(Action<HolidayCalendar> change) =>
        (await settings.ChangeAsync(s => change(s.Holidays))).Holidays.Holidays.Select(CompanyHolidayDto.From).ToList();
}
