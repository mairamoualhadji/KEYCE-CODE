using KeyceCode.Services;

namespace KeyceCode.Views;

/// <summary>Fenêtre de préférences visuelles de KeyceCode.</summary>
public sealed class SettingsView : Form
{
    private readonly ComboBox themeSelector = new()
    {
        DropDownStyle = ComboBoxStyle.DropDownList,
        Width = 220
    };

    public AppTheme SelectedTheme => themeSelector.SelectedIndex == 1 ? AppTheme.Light : AppTheme.Dark;

    public SettingsView(AppTheme currentTheme)
    {
        Text = "Paramètres d'apparence";
        FormBorderStyle = FormBorderStyle.Sizable;
        StartPosition = FormStartPosition.CenterParent;
        AutoScaleMode = AutoScaleMode.Font;
        MinimizeBox = false;
        MaximizeBox = true;
        ShowInTaskbar = false;
        ClientSize = new Size(460, 220);
        MinimumSize = new Size(400, 200);

        var bottomPanel = new Panel { Dock = DockStyle.Bottom, Height = 56, Padding = new Padding(16, 8, 16, 12) };
        var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Fill, AutoSize = false, WrapContents = false };
        var apply = new Button { Text = "Appliquer", DialogResult = DialogResult.OK, Width = 110, Height = 34, Font = new Font("Segoe UI", 9.5F, FontStyle.Bold) };
        var cancel = new Button { Text = "Annuler", DialogResult = DialogResult.Cancel, Width = 100, Height = 34 };
        buttons.Controls.Add(apply);
        buttons.Controls.Add(cancel);
        bottomPanel.Controls.Add(buttons);

        var content = new Panel { Dock = DockStyle.Fill, Padding = new Padding(20, 16, 20, 10), AutoScroll = true };
        var title = new Label
        {
            Text = "Apparence",
            AutoSize = true,
            Font = new Font("Segoe UI", 12, FontStyle.Bold),
            Dock = DockStyle.Top,
            Padding = new Padding(0, 0, 0, 14)
        };
        var row = new Panel { Dock = DockStyle.Top, Height = 36 };
        var themeLabel = new Label { Text = "Thème de l’application :", AutoSize = true, Dock = DockStyle.Left, TextAlign = ContentAlignment.MiddleLeft };
        themeSelector.Items.AddRange(["Sombre", "Clair"]);
        themeSelector.SelectedIndex = currentTheme == AppTheme.Dark ? 0 : 1;
        themeSelector.Dock = DockStyle.Right;
        themeSelector.Width = 200;
        row.Controls.Add(themeSelector);
        row.Controls.Add(themeLabel);

        content.Controls.Add(row);
        content.Controls.Add(title);

        Controls.Add(content);
        Controls.Add(bottomPanel);
        AcceptButton = apply;
        CancelButton = cancel;
    }
}
