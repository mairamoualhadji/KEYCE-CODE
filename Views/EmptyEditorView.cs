using System.Drawing;
using System.Windows.Forms;

namespace KeyceCode.Views;

/// <summary>
/// Vue affichée dans la zone centrale de l'éditeur lorsqu'aucun onglet n'est ouvert (Screenshot 194855.png).
/// Affiche le filigrane du logo officiel et les raccourcis d'accès rapide.
/// </summary>
public sealed class EmptyEditorView : UserControl
{
    private readonly PictureBox watermark;
    private readonly TableLayoutPanel shortcutsTable;
    private readonly Button openWelcomeButton;

    public event Action? OpenAiRequested;
    public event Action? ShowCommandsRequested;
    public event Action? OpenRecentRequested;
    public event Action? OpenFileRequested;
    public event Action? OpenFolderRequested;
    public event Action? OpenWelcomeRequested;

    public EmptyEditorView(Image? officialLogo)
    {
        Dock = DockStyle.Fill;
        BackColor = Color.FromArgb(28, 31, 38);

        var centerPanel = new FlowLayoutPanel
        {
            AutoSize = true,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            Anchor = AnchorStyles.None,
            Padding = new Padding(24)
        };

        watermark = new PictureBox
        {
            Image = officialLogo,
            SizeMode = PictureBoxSizeMode.Zoom,
            Size = new Size(160, 160),
            Margin = new Padding(0, 0, 0, 24),
            Anchor = AnchorStyles.Top
        };

        shortcutsTable = new TableLayoutPanel
        {
            AutoSize = true,
            ColumnCount = 2,
            RowCount = 5,
            Margin = new Padding(0, 0, 0, 16)
        };
        shortcutsTable.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        shortcutsTable.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        AddShortcutRow(0, "✦  Ouvrir le chat IA", "Ctrl + Alt + I", () => OpenAiRequested?.Invoke());
        AddShortcutRow(1, "⌕  Toutes les commandes", "Ctrl + Maj + P", () => ShowCommandsRequested?.Invoke());
        AddShortcutRow(2, "📂  Projets récents", "Ctrl + R", () => OpenRecentRequested?.Invoke());
        AddShortcutRow(3, "📄  Ouvrir un fichier", "Ctrl + O", () => OpenFileRequested?.Invoke());
        AddShortcutRow(4, "📁  Ouvrir un dossier", "Ctrl + K, Ctrl + O", () => OpenFolderRequested?.Invoke());

        openWelcomeButton = new Button
        {
            Text = "★  Afficher la page d'accueil",
            AutoSize = true,
            Height = 32,
            FlatStyle = FlatStyle.Flat,
            Cursor = Cursors.Hand,
            Margin = new Padding(0, 8, 0, 0),
            Anchor = AnchorStyles.Top
        };
        openWelcomeButton.Click += (_, _) => OpenWelcomeRequested?.Invoke();

        centerPanel.Controls.Add(watermark);
        centerPanel.Controls.Add(shortcutsTable);
        centerPanel.Controls.Add(openWelcomeButton);

        var host = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 1 };
        host.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        host.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        host.Controls.Add(centerPanel, 0, 0);
        host.Layout += (_, _) => centerPanel.Location = new Point(
            Math.Max(0, (host.ClientSize.Width - centerPanel.Width) / 2),
            Math.Max(0, (host.ClientSize.Height - centerPanel.Height) / 2));

        Controls.Add(host);
        ApplyTheme(dark: true);
    }

    public void ApplyTheme(bool dark)
    {
        var bg = dark ? Color.FromArgb(28, 31, 38) : Color.FromArgb(248, 249, 251);
        var fg = dark ? Color.FromArgb(200, 205, 215) : Color.FromArgb(40, 44, 52);
        var sec = dark ? Color.FromArgb(140, 146, 158) : Color.FromArgb(100, 106, 118);
        var badgeBg = dark ? Color.FromArgb(42, 46, 56) : Color.FromArgb(230, 234, 242);

        BackColor = bg;
        foreach (Control c in shortcutsTable.Controls)
        {
            if (c is Label lbl)
            {
                if (lbl.Tag is "key")
                {
                    lbl.BackColor = badgeBg;
                    lbl.ForeColor = fg;
                }
                else
                {
                    lbl.ForeColor = sec;
                }
            }
        }

        openWelcomeButton.BackColor = dark ? Color.FromArgb(37, 41, 50) : Color.FromArgb(235, 238, 244);
        openWelcomeButton.ForeColor = fg;
        openWelcomeButton.FlatAppearance.BorderColor = dark ? Color.FromArgb(60, 65, 78) : Color.FromArgb(210, 215, 225);
    }

    private void AddShortcutRow(int row, string action, string keys, Action clickHandler)
    {
        var actionLabel = new Label
        {
            Text = action,
            AutoSize = true,
            Font = new Font("Segoe UI", 10F),
            Cursor = Cursors.Hand,
            Padding = new Padding(0, 4, 28, 4),
            Anchor = AnchorStyles.Left
        };
        actionLabel.Click += (_, _) => clickHandler();

        var keyBadge = new Label
        {
            Text = $"  {keys}  ",
            Tag = "key",
            AutoSize = true,
            Font = new Font("Segoe UI Semibold", 8.5F),
            BorderStyle = BorderStyle.FixedSingle,
            Padding = new Padding(6, 2, 6, 2),
            Margin = new Padding(0, 3, 0, 3),
            Anchor = AnchorStyles.Right
        };

        shortcutsTable.Controls.Add(actionLabel, 0, row);
        shortcutsTable.Controls.Add(keyBadge, 1, row);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) watermark.Image?.Dispose();
        base.Dispose(disposing);
    }
}
