using WageTracker.WinForms.Common;

namespace WageTracker.WinForms.Home;

/// <summary>One step of the guided path: a heading, a line of explanation, the step's content, and its buttons at the bottom.</summary>
internal abstract class StepPage : UserControl
{
    private readonly Label _heading = new() { AutoSize = true, Dock = DockStyle.Top, Padding = new Padding(0, 4, 0, 2) };
    private readonly Label _explanation = new() { AutoSize = true, Dock = DockStyle.Top, ForeColor = Theme.Muted, Padding = new Padding(0, 0, 0, 8) };
    private readonly Label _hint = new() { AutoSize = true, ForeColor = Theme.Muted, Anchor = AnchorStyles.Right, Margin = new Padding(3, 3, 12, 3) };
    private readonly FlowLayoutPanel _buttons;

    protected StepPage()
    {
        Dock = DockStyle.Fill;
        _heading.Font = new Font("Segoe UI Semibold", 14f);
        _buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.RightToLeft,
            Padding = new Padding(0, 10, 0, 0),
        };
        // Long explanations wrap at the width of the page.
        SizeChanged += (_, _) => _heading.MaximumSize = _explanation.MaximumSize = new Size(Math.Max(1, ClientSize.Width), 0);
    }

    /// <summary>Lays out the page. Docked controls go from the top down, the one that fills last.</summary>
    /// <param name="buttons">The next action first, then the others.</param>
    protected void Compose(Control[] content, params Button[] buttons)
    {
        _buttons.Controls.AddRange(buttons);
        _buttons.Controls.Add(_hint);
        // Docked controls are laid out last-added first.
        for (var i = content.Length - 1; i >= 0; i--)
            Controls.Add(content[i]);
        Controls.Add(_buttons);
        Controls.Add(_explanation);
        Controls.Add(_heading);
    }

    protected void Explain(string heading, string explanation, string hint = "")
    {
        _heading.Text = heading;
        _explanation.Text = explanation;
        _hint.Text = hint;
    }
}
