using System.Drawing.Drawing2D;
using WageTracker.WinForms.Common;

namespace WageTracker.WinForms.Home;

internal enum PathStep
{
    Hours,
    Check,
    Approve,
    Send,
}

internal enum StepState
{
    /// <summary>Not reached yet.</summary>
    Ahead,
    Now,
    Done,
}

/// <summary>The four steps of a payroll as numbered circles joined by a line. A step that can be opened is a button.</summary>
internal sealed class PathBar : TableLayoutPanel
{
    private static readonly string[] Titles = ["Enter hours", "Check and fix", "Approve", "Send to accountant"];
    private readonly StepButton[] _steps;

    public PathBar(Action<PathStep> open)
    {
        Dock = DockStyle.Top;
        Height = 92;
        ColumnCount = Titles.Length;
        RowCount = 1;
        RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        _steps = Titles.Select((title, i) => new StepButton(i, title, i == Titles.Length - 1)).ToArray();
        foreach (var step in _steps)
        {
            ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / Titles.Length));
            step.Click += (_, _) => open((PathStep)step.Number);
            Controls.Add(step);
        }
    }

    /// <param name="state">How far each step is.</param>
    /// <param name="canOpen">Whether each step can be opened now.</param>
    public void Show(Func<PathStep, StepState> state, Func<PathStep, bool> canOpen)
    {
        foreach (var step in _steps)
        {
            step.Enabled = canOpen((PathStep)step.Number);
            step.Show(state((PathStep)step.Number), reachedNext: !step.IsLast && state((PathStep)step.Number + 1) != StepState.Ahead);
        }
    }

    private sealed class StepButton : Button
    {
        private readonly string _title;
        private StepState _state;
        private bool _reachedNext;

        public StepButton(int number, string title, bool isLast)
        {
            Number = number;
            IsLast = isLast;
            _title = title;
            Text = title;
            Dock = DockStyle.Fill;
            Margin = Padding.Empty;
            Cursor = Cursors.Hand;
        }

        public int Number { get; }

        public bool IsLast { get; }

        public void Show(StepState state, bool reachedNext)
        {
            _state = state;
            _reachedNext = reachedNext;
            AccessibleName = $"Step {Number + 1}, {_title}{(state == StepState.Done ? ", done" : state == StepState.Now ? ", current step" : "")}";
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent?.Parent?.BackColor ?? SystemColors.Window);
            g.SmoothingMode = SmoothingMode.AntiAlias;

            var size = LogicalToDeviceUnits(42);
            var top = LogicalToDeviceUnits(6);
            var gap = LogicalToDeviceUnits(6);
            var circle = new Rectangle((Width - size) / 2, top, size, size);
            var middle = circle.Top + size / 2;

            if (Number > 0)
                DrawLine(0, circle.Left - gap, reached: _state != StepState.Ahead);
            if (!IsLast)
                DrawLine(circle.Right + gap, Width, _reachedNext);

            var fill = _state switch { StepState.Done => Theme.Done, StepState.Now => Theme.Accent, _ => SystemColors.Window };
            using (var brush = new SolidBrush(fill))
                g.FillEllipse(brush, circle);
            using (var pen = new Pen(_state == StepState.Ahead ? Theme.Line : fill, LogicalToDeviceUnits(2)))
                g.DrawEllipse(pen, circle);

            var onFill = _state switch { StepState.Done => Theme.OnDone, StepState.Now => Theme.OnAccent, _ => Theme.Muted };
            using var bold = new Font(Font.FontFamily, Font.Size + 2, FontStyle.Bold);
            const TextFormatFlags centered = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter;
            TextRenderer.DrawText(g, _state == StepState.Done ? "✓" : $"{Number + 1}", bold, circle, onFill, centered);

            using var titleFont = new Font(Font, _state == StepState.Now ? FontStyle.Bold : FontStyle.Regular);
            var title = new Rectangle(0, circle.Bottom + gap / 2, Width, Height - circle.Bottom - gap / 2);
            TextRenderer.DrawText(g, _title, titleFont, title, _state == StepState.Now ? Theme.Text : Theme.Muted, centered);

            if (Focused && ShowFocusCues)
                ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(ClientRectangle, -2, -2));

            void DrawLine(int from, int to, bool reached)
            {
                using var pen = new Pen(reached ? Theme.Done : Theme.Line, LogicalToDeviceUnits(3));
                g.DrawLine(pen, from, middle, to, middle);
            }
        }
    }
}
