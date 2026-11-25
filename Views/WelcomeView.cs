namespace KeyceCode.Views;

/// <summary>
/// Point de départ du workbench lorsqu'aucun fichier n'est ouvert.
/// Les actions restent dans Form1 : cette vue ne connaît ni le système de fichiers ni Git.
/// </summary>
public sealed class WelcomeView : UserControl
{
    private readonly PictureBox logo;
    private readonly Label title;
    private readonly Label subtitle;
    private readonly Label startTitle;
    private readonly FlowLayoutPanel actions;
    private readonly Button newFile;
    private readonly Button openFile;
    private readonly Button openFolder;

    public event Action? NewFileRequested;
    public event Action? OpenFileRequested;
    public event Action? OpenFolderRequested;

    public WelcomeView(Image? officialLogo)
    {
        Dock = DockStyle.Fill;
        Padding = new Padding(48);

        logo = new PictureBox
        {
            Image = officialLogo,
            SizeMode = PictureBoxSizeMode.Zoom,
            Size = new Size(132, 132),
            Margin = new Padding(0, 0, 0, 12)
        };
        title = new Label
        {
            Text = "KEYCE CODE",
            AutoSize = true,
            Font = new Font("Segoe UI", 25, FontStyle.Bold),
            Margin = new Padding(0, 0, 0, 2)
        };
        subtitle = new Label
        {
            Text = "Un environnement de développement Windows, prêt à coder.",
            AutoSize = true,
            Font = new Font("Segoe UI", 11),
            Margin = new Padding(0, 0, 0, 30)
        };
        startTitle = new Label
        {
            Text = "COMMENCER",
            AutoSize = true,
            Font = new Font("Segoe UI", 9, FontStyle.Bold),
            Margin = new Padding(0, 0, 0, 10)
        };

        newFile = CreateActionButton("Nouveau fichier", "Créer un fichier vide (Ctrl+N)");
        openFile = CreateActionButton("Ouvrir un fichier", "Ouvrir un fichier existant (Ctrl+O)");
        openFolder = CreateActionButton("Ouvrir un dossier", "Choisir le dossier d’un projet ou workspace");
        actions = new FlowLayoutPanel
        {
            AutoSize = true,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            Margin = Padding.Empty
        };
        actions.Controls.AddRange([newFile, openFile, openFolder]);

        var content = new FlowLayoutPanel
        {
            AutoSize = true,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            Anchor = AnchorStyles.None,
            Width = 520,
            Padding = new Padding(16)
        };
        content.Controls.AddRange([logo, title, subtitle, startTitle, actions]);

        var host = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 1 };
        host.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        host.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        host.Controls.Add(content, 0, 0);
        host.CellBorderStyle = TableLayoutPanelCellBorderStyle.None;
        host.Layout += (_, _) => content.Location = new Point(
            Math.Max(0, (host.ClientSize.Width - content.Width) / 2),
            Math.Max(0, (host.ClientSize.Height - content.Height) / 2));
        Controls.Add(host);

        newFile.Click += (_, _) => NewFileRequested?.Invoke();
        openFile.Click += (_, _) => OpenFileRequested?.Invoke();
        openFolder.Click += (_, _) => OpenFolderRequested?.Invoke();
        ApplyTheme(dark: true);
    }

    public void ApplyTheme(bool dark)
    {
        var background = dark ? Color.FromArgb(30, 33, 40) : Color.FromArgb(248, 249, 251);
        var foreground = dark ? Color.FromArgb(225, 228, 232) : Color.FromArgb(30, 34, 40);
        var secondary = dark ? Color.FromArgb(166, 174, 186) : Color.FromArgb(80, 87, 98);
        var accent = dark ? Color.FromArgb(0, 122, 204) : Color.FromArgb(0, 104, 156);

        BackColor = background;
        ForeColor = foreground;
        title.ForeColor = foreground;
        subtitle.ForeColor = secondary;
        startTitle.ForeColor = secondary;
        foreach (var button in actions.Controls.OfType<Button>())
        {
            button.BackColor = accent;
            button.ForeColor = Color.White;
            button.FlatAppearance.BorderColor = accent;
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) logo.Image?.Dispose();
        base.Dispose(disposing);
    }

    private static Button CreateActionButton(string text, string toolTip)
    {
        var button = new Button
        {
            Text = text,
            Width = 310,
            Height = 38,
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(12, 0, 12, 0),
            FlatStyle = FlatStyle.Flat,
            Margin = new Padding(0, 0, 0, 8),
            Cursor = Cursors.Hand
        };
        new ToolTip().SetToolTip(button, toolTip);
        return button;
    }
}
