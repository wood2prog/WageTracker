using System.ComponentModel;

namespace WageTracker.WinForms.Common;

/// <summary>A date picker that starts blank, so no date is saved that the user didn't choose. Its box is ticked once it has one.</summary>
internal sealed class OptionalDatePicker : DateTimePicker
{
    public OptionalDatePicker()
    {
        Format = DateTimePickerFormat.Custom;
        Width = 180;
        ShowCheckBox = true;
        Date = null;
    }

    /// <summary>The chosen date, or null while blank.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public DateOnly? Date
    {
        get => Checked ? this.ToDateOnly() : null;
        set
        {
            if (value is { } date)
                this.SetDate(date);
            Checked = value is not null;
            ShowOrHide();
        }
    }

    protected override void OnValueChanged(EventArgs e)
    {
        base.OnValueChanged(e); // also raised when the user ticks or clears the box
        ShowOrHide();
    }

    private void ShowOrHide() => CustomFormat = Checked ? Formats.DatePickerFormat : " ";
}
