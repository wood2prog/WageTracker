using WageTracker.WinForms.Common;

namespace WageTracker.WinForms.Settings;

/// <summary>A settings tab of labeled fields that is edited and then saved as a whole with its Save button.</summary>
internal abstract class SavedPage : UserControl
{
    private readonly TableLayoutPanel _fields = new() { AutoSize = true, ColumnCount = 2, Dock = DockStyle.Top, Padding = new Padding(4) };
    private bool _loading;

    protected SavedPage()
    {
        AutoScroll = true;
        _fields.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        Controls.Add(_fields);
    }

    /// <summary>Whether something was changed and not saved.</summary>
    public bool IsChanged { get; private set; }

    /// <summary>Shows what is saved, dropping any changes.</summary>
    public async Task ReloadAsync()
    {
        _loading = true;
        try
        {
            await LoadFieldsAsync();
            IsChanged = false;
        }
        finally
        {
            _loading = false;
        }
    }

    /// <returns>False if the changes couldn't be saved, in which case the user has been told why.</returns>
    public Task<bool> SaveAsync() => !IsChanged
        ? Task.FromResult(true)
        : Ui.RunAsync(this, async () =>
        {
            await SaveFieldsAsync();
            await ReloadAsync();
        });

    protected abstract Task LoadFieldsAsync();

    /// <summary>Reads the fields and saves them. Throw to keep the changes unsaved.</summary>
    protected abstract Task SaveFieldsAsync();

    protected void MarkChanged()
    {
        if (!_loading)
            IsChanged = true;
    }

    /// <summary>Adds a labeled field on its own row.</summary>
    protected void Field(string label, Control control)
    {
        control.Anchor = AnchorStyles.Left;
        _fields.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 6, 12, 3) });
        _fields.Controls.Add(control);
    }

    /// <summary>Adds explanatory text under the last field.</summary>
    protected Label Note(string text)
    {
        var note = new Label
        {
            Text = text,
            AutoSize = true,
            MaximumSize = new Size(440, 0),
            ForeColor = SystemColors.GrayText,
            Margin = new Padding(3, 0, 3, 8),
        };
        _fields.Controls.Add(new Label { AutoSize = true });
        _fields.Controls.Add(note);
        return note;
    }

    /// <summary>Adds the Save button and starts watching the fields for changes.</summary>
    protected void SaveButton(params Control[] watched)
    {
        Field("", Build.Button("Save", async (_, _) => await SaveAsync()));
        foreach (var control in watched)
        {
            switch (control)
            {
                case ComboBox c: c.SelectedIndexChanged += (_, _) => MarkChanged(); break;
                case DateTimePicker d: d.ValueChanged += (_, _) => MarkChanged(); break;
                case NumericUpDown n: n.ValueChanged += (_, _) => MarkChanged(); break;
                case CheckBox c: c.CheckedChanged += (_, _) => MarkChanged(); break;
                default: control.TextChanged += (_, _) => MarkChanged(); break;
            }
        }
    }
}
