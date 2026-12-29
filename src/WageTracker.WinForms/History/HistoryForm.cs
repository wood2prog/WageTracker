using WageTracker.Application.History;
using WageTracker.WinForms.Common;

namespace WageTracker.WinForms.History;

/// <summary>Shows what was changed, when, and by whom. Nothing in it can be edited.</summary>
internal sealed class HistoryForm : AppForm
{
    private readonly HistoryService _history;
    private readonly TextBox _find = new() { Width = 220, AccessibleName = "Show only changes with" };
    private readonly Label _count = Build.Text();
    private readonly DataGridView _grid;

    public HistoryForm(HistoryService history)
    {
        _history = history;
        Text = "Change history";
        Size = new Size(1000, 640);
        MinimumSize = new Size(700, 400);
        MinimizeBox = false;
        ShowInTaskbar = false;
        Padding = new Padding(12);

        _grid = Build.Grid()
            .Column("When", nameof(Row.When), 110)
            .Column("Windows user", nameof(Row.User), 70)
            .Column("About", nameof(Row.About), 90)
            .Column("What", nameof(Row.What), 120)
            .Column("Before", nameof(Row.Before), 180)
            .Column("After", nameof(Row.After), 180)
            .Remember("Change history");
        _grid.DefaultCellStyle.WrapMode = DataGridViewTriState.True;
        _grid.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.DisplayedCells;
        _grid.AccessibleName = "Changes, newest first";

        var find = Build.Button("Find", async (_, _) => await ShowAsync());
        var close = Build.Button("Close", (_, _) => Close());
        var bottom = Build.Bar(close);
        bottom.Dock = DockStyle.Bottom;
        bottom.FlowDirection = FlowDirection.RightToLeft;
        Controls.Add(_grid);
        Controls.Add(Build.Bar(Build.Text("Show only changes with"), _find, find, _count));
        Controls.Add(bottom);
        AcceptButton = find;
        CancelButton = close;
    }

    protected override async void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        await ShowAsync();
    }

    private Task ShowAsync() => Ui.RunAsync(this, async () =>
    {
        var changes = await _history.ListAsync(_find.Text);
        _grid.Bind(changes.Select(c => new Row(Formats.When(c.At), c.User, c.About, c.What, c.Before ?? "", c.After ?? "")).ToList());
        _count.Text = changes.Count switch
        {
            0 => "No changes found.",
            HistoryService.PageSize => $"The newest {HistoryService.PageSize} changes. Type a name or date to find older ones.",
            _ => "",
        };
    });

    private sealed record Row(string When, string User, string About, string What, string Before, string After);
}
