using WageTracker.Application.Settings;
using WageTracker.WinForms.Common;

namespace WageTracker.WinForms.Settings;

/// <summary>Offers the common holidays that aren't in the calendar yet, so they don't have to be built by hand.</summary>
internal sealed class CommonHolidaysForm : DialogForm
{
    private readonly Func<IReadOnlyList<HolidayInput>, Task> _save;
    private readonly CheckedListBox _list = new()
    {
        Size = new Size(360, 240), CheckOnClick = true, IntegralHeight = false, AccessibleName = "Holidays to add",
    };

    public CommonHolidaysForm(IReadOnlyList<CommonHolidayDto> holidays, Func<IReadOnlyList<HolidayInput>, Task> save)
        : base("Add common holidays")
    {
        _save = save;
        foreach (var holiday in holidays)
            _list.Items.Add(new Choice<CommonHolidayDto>($"{holiday.Name}  ({Formats.Date(holiday.NextDate)})", holiday));
        Field("Holidays", _list);
        Note("Tick each one you give as a paid day off. Full-time people are paid for it in every pay period that isn't approved yet.");
    }

    protected override Task SaveAsync() => _list.CheckedItems.Count == 0
        ? throw new InputException("Tick at least one holiday.")
        : _save(_list.CheckedItems.Cast<Choice<CommonHolidayDto>>().Select(c => new HolidayInput(c.Value.Name, c.Value.Rule)).ToList());
}
