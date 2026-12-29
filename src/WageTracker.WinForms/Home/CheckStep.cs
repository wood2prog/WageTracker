using WageTracker.Application.Payroll;
using WageTracker.WinForms.Common;

namespace WageTracker.WinForms.Home;

/// <summary>
/// Questions about anything unusual, each with a way to fix it or say it is fine, next to everyone's pay with how it was worked out.
/// </summary>
internal sealed class CheckStep : StepPage
{
    private const float QuestionsShare = 45;

    private readonly TableLayoutPanel _questions = new()
    {
        Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 1, Margin = Padding.Empty,
    };
    private readonly Panel _questionsArea = new() { Dock = DockStyle.Fill, AutoScroll = true, Margin = new Padding(0, 0, 10, 0) };
    private readonly TableLayoutPanel _columns = new() { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
    private readonly DataGridView _pay;
    private readonly Label _total = new() { Dock = DockStyle.Bottom, AutoSize = true, Padding = new Padding(0, 8, 0, 0) };
    private readonly Button _next;

    public CheckStep()
    {
        _questions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        _questionsArea.Controls.Add(_questions);

        _pay = Build.Grid()
            .Column("Person", nameof(PayRow.Person), 110)
            .Column("How we got this", nameof(PayRow.Math), 300)
            .Column("Pay before taxes", nameof(PayRow.Pay), 130, right: true)
            .Remember("Check and fix");
        _pay.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCells;
        _pay.DefaultCellStyle.WrapMode = DataGridViewTriState.True;
        _pay.RowsDefaultCellStyle.Padding = new Padding(0, 4, 0, 4);
        // The table is only for reading, so the selected row doesn't stand out.
        _pay.DefaultCellStyle.SelectionBackColor = SystemColors.Window;
        _pay.DefaultCellStyle.SelectionForeColor = SystemColors.WindowText;
        _pay.AccessibleName = "Each person's pay";
        _total.Font = new Font("Segoe UI Semibold", 11f);

        _next = Build.Primary("Next: approve", (_, _) => Next?.Invoke());
        _pay.Margin = Padding.Empty;
        _columns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, QuestionsShare));
        _columns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100 - QuestionsShare));
        _columns.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        _columns.Controls.Add(_questionsArea, 0, 0);
        _columns.Controls.Add(_pay, 1, 0);
        Compose([_total, _columns], _next, Build.Button("Back to hours", (_, _) => Back?.Invoke()));
    }

    public event Action? Next;

    public event Action? Back;

    public event Action<PayrollCheckDto>? FixWanted;

    /// <summary>The user says a check is fine, or takes that back.</summary>
    public event Action<PayrollCheckDto, bool>? Answered;

    public void Show(PayrollPathDto path)
    {
        var open = path.Checks.Count(c => !c.IsAnswered);
        Explain(
            open == 1 ? "1 thing to look at" : open > 0 ? $"{open} things to look at" : path.HasEnded ? "Everything looks good" : "Looks good so far",
            open > 0 ? "Fix each one, or say that it's right." : "Nothing looks unusual. Read through the pay before you go on.",
            !path.HasEnded ? $"You can approve this pay period from {Formats.LongDay(path.ReadyOn)}, once it's over."
                : open > 0 ? "Answer the questions to continue." : "");
        _next.Enabled = path.HasEnded && open == 0;

        _questions.SuspendLayout();
        while (_questions.Controls.Count > 0)
            _questions.Controls[0].Dispose();
        foreach (var check in path.Checks.OrderBy(c => c.IsAnswered))
            _questions.Controls.Add(Question(check));
        _questions.ResumeLayout();
        // With nothing to ask, the pay takes the whole width.
        _questionsArea.Visible = path.Checks.Count > 0;
        _columns.ColumnStyles[0].Width = path.Checks.Count > 0 ? QuestionsShare : 0;

        _pay.Bind(path.Run.Statements.Select(s => new PayRow(s.EmployeeName, PayMath.Explain(s), Formats.Money(s.GrossPay))).ToList());
        _total.Text = $"Total before taxes: {Formats.Money(path.Run.TotalGrossPay)}";
    }

    private Control Question(PayrollCheckDto check)
    {
        var row = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            Dock = DockStyle.Top,
            BackColor = check.IsAnswered ? Theme.Good : Theme.Question,
            Padding = new Padding(8, 4, 8, 4),
            Margin = new Padding(0, 0, 0, 6),
        };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        var (more, fix, fine) = Wording(check.Kind);
        var text = check.IsAnswered ? $"✓  {check.Message}" : $"{check.Message}{more}";
        row.Controls.Add(new Label { Text = text, AutoSize = true, Anchor = AnchorStyles.Left | AnchorStyles.Right, UseMnemonic = false });

        var buttons = Build.Row();
        buttons.Anchor = AnchorStyles.Right;
        if (check.IsAnswered)
            buttons.Controls.Add(Named("Undo", () => Answered?.Invoke(check, false)));
        else
        {
            if (fix is not null)
                buttons.Controls.Add(Named(fix, () => FixWanted?.Invoke(check)));
            buttons.Controls.Add(Named(fine, () => Answered?.Invoke(check, true)));
        }
        row.Controls.Add(buttons);
        return row;

        // A screen reader reads the question along with the button.
        // The click rebuilds the questions, so wait until the button is done with it.
        Button Named(string label, Action click)
        {
            var button = Build.Button(label, (_, _) => BeginInvoke(click));
            button.AccessibleName = $"{label}: {check.Message}";
            button.UseVisualStyleBackColor = true;
            return button;
        }
    }

    /// <returns>What to add to the check's message, the button that fixes it, and the one that says it is fine.</returns>
    private static (string More, string? Fix, string Fine) Wording(PayrollCheckKind kind) => kind switch
    {
        PayrollCheckKind.NoHours => ("", "Fix hours", "Didn't work"),
        PayrollCheckKind.LongWeek => (" That's unusually high. Is it right?", "Fix hours", "It's right"),
        PayrollCheckKind.ZeroPay => ("", "Change pay", "It's right"),
        PayrollCheckKind.LowOvertimeRate => (" That's usually the least the law allows. Is it right?", "Change pay", "It's right"),
        PayrollCheckKind.DailyOvertimeUnknown => (" Did they work any days that long?", null, "No long days"),
        PayrollCheckKind.VacationPayout =>
            (" Unused vacation is paid at the end of the year and when someone leaves. Were all days off entered?", "Add days off", "It's right"),
        PayrollCheckKind.VacationYearEnd =>
            (" You can change this in Settings. Were all days off entered?", "Add days off", "It's right"),
        PayrollCheckKind.NobodyEmployed => ("", "Open People", "That's right"),
        _ => (" Is this where you want to start?", null, "That's right"),
    };

    private sealed record PayRow(string Person, string Math, string Pay);
}
