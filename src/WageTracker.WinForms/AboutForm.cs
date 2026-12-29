using WageTracker.WinForms.Common;

namespace WageTracker.WinForms;

/// <summary>Shows which version of the app is running.</summary>
internal sealed class AboutForm : AppForm
{
    public AboutForm()
    {
        Text = $"About {Ui.AppName}";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(16);

        var logo = new PictureBox
        {
            Image = new Icon(Icon!, 64, 64).ToBitmap(),
            SizeMode = PictureBoxSizeMode.Zoom,
            Size = new Size(64, 64),
            Margin = new Padding(3, 3, 16, 3),
        };
        var name = new Label { Text = Ui.AppName, AutoSize = true, Font = new Font(Font.FontFamily, 14, FontStyle.Bold) };
        var version = new Label { Text = $"Version {AppVersion}", AutoSize = true, Margin = new Padding(3, 6, 3, 3) };
        var close = new Button
        {
            Text = "Close",
            AutoSize = true,
            MinimumSize = new Size(88, 0),
            Anchor = AnchorStyles.Right,
            Margin = new Padding(3, 16, 3, 3),
            DialogResult = DialogResult.Cancel,
        };

        var words = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, MinimumSize = new Size(200, 0) };
        words.Controls.AddRange([name, version]);
        var root = new TableLayoutPanel { AutoSize = true, ColumnCount = 2, Location = new Point(16, 16) };
        root.Controls.Add(logo, 0, 0);
        root.Controls.Add(words, 1, 0);
        root.Controls.Add(close, 1, 1);
        Controls.Add(root);

        AcceptButton = close;
        CancelButton = close;
    }

    /// <summary>The version set in the project file, such as 1.4.1.</summary>
    public static string AppVersion => typeof(AboutForm).Assembly.GetName().Version!.ToString(3);
}
