using System.Drawing;
using System.Windows.Forms;
using KeyceCode.Models;

namespace KeyceCode.Views;

/// <summary>
/// Page d'accueil moderne conforme aux maquettes (Screenshot 194828.png).
/// Présente les actions de démarrage, la liste des récents, les guides de prise en main et la connexion GitHub.
/// </summary>
public sealed class WelcomeView : UserControl
{
    private readonly PictureBox logo;
    private readonly Label title;
    private readonly Label subtitle;
    private readonly FlowLayoutPanel leftColumn;
    private readonly FlowLayoutPanel rightColumn;
    private readonly FlowLayoutPanel recentList;
    private readonly Button connectGithub;
    private readonly CheckBox showOnStartup;
    private readonly List<Control> cards = [];

    public event Action? NewFileRequested;
    public event Action? OpenFileRequested;
    public event Action? OpenFolderRequested;
    public event Action? CloneGitRequested;
    public event Action<string>? RecentItemRequested;
    public event Action<string>? WalkthroughRequested;
    public event Action? GitHubConnectRequested;
    public event Action<bool>? ShowOnStartupChanged;

    public WelcomeView(Image? officialLogo, IEnumerable<string>? recentProjects = null, bool showStartup = true)
    {
        Dock = DockStyle.Fill;
        AutoScroll = true;
        Padding = new Padding(32, 24, 32, 24);

        // Header
        var headerPanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Padding = new Padding(0, 0, 0, 24)
        };

        logo = new PictureBox
        {
            Image = officialLogo,
            SizeMode = PictureBoxSizeMode.Zoom,
            Size = new Size(54, 54),
            Margin = new Padding(0, 4, 16, 0)
        };

        var titleBlock = new FlowLayoutPanel
        {
            AutoSize = true,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            Margin = Padding.Empty
        };

        title = new Label
        {
            Text = "KEYCE CODE",
            AutoSize = true,
            Font = new Font("Segoe UI", 22, FontStyle.Bold),
            Margin = new Padding(0, 0, 0, 2)
        };

        subtitle = new Label
        {
            Text = "Un environnement de développement Windows moderne, prêt à coder.",
            AutoSize = true,
            Font = new Font("Segoe UI", 10.5F),
            Margin = Padding.Empty
        };

        titleBlock.Controls.Add(title);
        titleBlock.Controls.Add(subtitle);
        headerPanel.Controls.Add(logo);
        headerPanel.Controls.Add(titleBlock);

        // Two columns layout
        var columnsContainer = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 2,
            RowCount = 1,
            Padding = Padding.Empty
        };
        columnsContainer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 48));
        columnsContainer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 52));

        // LEFT COLUMN (Start + Recent)
        leftColumn = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            Padding = new Padding(0, 0, 20, 0)
        };

        var startHeader = CreateSectionLabel("Démarrer");
        var btnNew = CreateActionLink("＋  Nouveau fichier…", "Créer un nouveau fichier vide (Ctrl+N)");
        btnNew.Click += (_, _) => NewFileRequested?.Invoke();

        var btnOpen = CreateActionLink("📂  Ouvrir un fichier…", "Ouvrir un fichier existant (Ctrl+O)");
        btnOpen.Click += (_, _) => OpenFileRequested?.Invoke();

        var btnFolder = CreateActionLink("📁  Ouvrir un dossier…", "Ouvrir un dossier de code ou workspace (Ctrl+K, Ctrl+O)");
        btnFolder.Click += (_, _) => OpenFolderRequested?.Invoke();

        var btnClone = CreateActionLink("⑂  Cloner un dépôt Git…", "Cloner un projet distant avec Git");
        btnClone.Click += (_, _) => CloneGitRequested?.Invoke();

        leftColumn.Controls.AddRange([startHeader, btnNew, btnOpen, btnFolder, btnClone]);

        var recentHeader = CreateSectionLabel("Récents");
        recentHeader.Margin = new Padding(0, 20, 0, 8);
        leftColumn.Controls.Add(recentHeader);

        recentList = new FlowLayoutPanel
        {
            AutoSize = true,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            Width = 420,
            Margin = Padding.Empty
        };
        UpdateRecentItems(recentProjects);
        leftColumn.Controls.Add(recentList);

        // RIGHT COLUMN (Walkthroughs)
        rightColumn = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            Padding = new Padding(20, 0, 0, 0)
        };

        var walkthroughHeader = CreateSectionLabel("Prise en main");
        rightColumn.Controls.Add(walkthroughHeader);

        var card1 = CreateWalkthroughCard("★", "Découvrir KEYCE CODE", "Explorez l'interface, les panneaux, les raccourcis et personnalisez vos thèmes.", "discover");
        var card2 = CreateWalkthroughCard("💡", "Apprendre les fondamentaux", "Activez le mode apprentissage avec astuces contextuelles et progression pas-à-pas.", "learning");
        var card3 = CreateWalkthroughCard("🚀", "Exécuter Python, C, C++, Rust, Go, Java…", "Compilez et exécutez vos programmes instantanément avec la touche F5.", "languages");
        var card4 = CreateWalkthroughCard("✦", "Assistant IA & Mode examen", "Utilisez l'assistance Gemini / Groq avec contrôle total et respect du cadre d'examen.", "ai");

        rightColumn.Controls.AddRange([card1, card2, card3, card4]);

        columnsContainer.Controls.Add(leftColumn, 0, 0);
        columnsContainer.Controls.Add(rightColumn, 1, 0);

        // Bottom Bar (GitHub + Startup checkbox)
        var bottomPanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = true,
            Padding = new Padding(0, 28, 0, 16)
        };

        connectGithub = new Button
        {
            Text = "🐙  Se connecter à GitHub",
            Height = 36,
            AutoSize = true,
            FlatStyle = FlatStyle.Flat,
            Cursor = Cursors.Hand,
            Padding = new Padding(14, 0, 14, 0),
            Margin = new Padding(0, 0, 24, 0)
        };
        connectGithub.Click += (_, _) => GitHubConnectRequested?.Invoke();

        showOnStartup = new CheckBox
        {
            Text = "Afficher la page d'accueil au démarrage",
            Checked = showStartup,
            AutoSize = true,
            Padding = new Padding(0, 6, 0, 0),
            Cursor = Cursors.Hand
        };
        showOnStartup.CheckedChanged += (_, _) => ShowOnStartupChanged?.Invoke(showOnStartup.Checked);

        bottomPanel.Controls.Add(connectGithub);
        bottomPanel.Controls.Add(showOnStartup);

        Controls.Add(bottomPanel);
        Controls.Add(columnsContainer);
        Controls.Add(headerPanel);

        ApplyTheme(dark: true);
    }

    public void UpdateRecentItems(IEnumerable<string>? items)
    {
        recentList.Controls.Clear();
        if (items is null || !items.Any())
        {
            var empty = new Label
            {
                Text = "Aucun projet récent pour l'instant.",
                AutoSize = true,
                Font = new Font("Segoe UI", 9F, FontStyle.Italic),
                Margin = new Padding(0, 4, 0, 0)
            };
            recentList.Controls.Add(empty);
            return;
        }

        foreach (var path in items.Take(6))
        {
            var btn = CreateRecentLink(path);
            recentList.Controls.Add(btn);
        }
    }

    public void ApplyTheme(bool dark)
    {
        var bg = dark ? Color.FromArgb(30, 33, 40) : Color.FromArgb(248, 249, 251);
        var fg = dark ? Color.FromArgb(225, 228, 232) : Color.FromArgb(30, 34, 40);
        var sec = dark ? Color.FromArgb(160, 168, 180) : Color.FromArgb(90, 96, 108);
        var cardBg = dark ? Color.FromArgb(37, 41, 50) : Color.FromArgb(240, 242, 246);
        var cardBorder = dark ? Color.FromArgb(50, 54, 65) : Color.FromArgb(215, 220, 228);
        var accent = dark ? Color.FromArgb(14, 99, 156) : Color.FromArgb(0, 104, 156);

        BackColor = bg;
        ForeColor = fg;
        title.ForeColor = fg;
        subtitle.ForeColor = sec;
        showOnStartup.ForeColor = fg;

        connectGithub.BackColor = accent;
        connectGithub.ForeColor = Color.White;
        connectGithub.FlatAppearance.BorderColor = accent;

        foreach (var card in cards)
        {
            card.BackColor = cardBg;
            if (card is Panel p)
            {
                foreach (Control c in p.Controls)
                {
                    if (c is Label l && l.Font.Bold) l.ForeColor = fg;
                    else if (c is Label l2) l2.ForeColor = sec;
                }
            }
        }
    }

    private static Label CreateSectionLabel(string text) => new()
    {
        Text = text,
        AutoSize = true,
        Font = new Font("Segoe UI", 12F, FontStyle.Bold),
        Margin = new Padding(0, 0, 0, 10)
    };

    private static Button CreateActionLink(string text, string toolTip)
    {
        var btn = new Button
        {
            Text = text,
            Width = 360,
            Height = 32,
            TextAlign = ContentAlignment.MiddleLeft,
            FlatStyle = FlatStyle.Flat,
            FlatAppearance = { BorderSize = 0 },
            Font = new Font("Segoe UI", 10F),
            Cursor = Cursors.Hand,
            Margin = new Padding(0, 0, 0, 4)
        };
        new ToolTip().SetToolTip(btn, toolTip);
        return btn;
    }

    private Button CreateRecentLink(string path)
    {
        var name = Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        if (string.IsNullOrWhiteSpace(name)) name = path;

        var btn = new Button
        {
            Text = $"•  {name}\n    {path}",
            Width = 360,
            Height = 44,
            TextAlign = ContentAlignment.TopLeft,
            FlatStyle = FlatStyle.Flat,
            FlatAppearance = { BorderSize = 0 },
            Font = new Font("Segoe UI", 9F),
            Cursor = Cursors.Hand,
            Margin = new Padding(0, 0, 0, 4)
        };
        btn.Click += (_, _) => RecentItemRequested?.Invoke(path);
        new ToolTip().SetToolTip(btn, path);
        return btn;
    }

    private Control CreateWalkthroughCard(string icon, string titleText, string descText, string id)
    {
        var panel = new Panel
        {
            Width = 460,
            Height = 72,
            Margin = new Padding(0, 0, 0, 12),
            Cursor = Cursors.Hand,
            Padding = new Padding(12, 10, 12, 10)
        };

        var iconLabel = new Label
        {
            Text = icon,
            Dock = DockStyle.Left,
            Width = 36,
            Font = new Font("Segoe UI", 16F),
            TextAlign = ContentAlignment.MiddleCenter
        };

        var textPanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            Margin = Padding.Empty
        };

        var t = new Label
        {
            Text = titleText,
            AutoSize = true,
            Font = new Font("Segoe UI", 10F, FontStyle.Bold),
            Margin = new Padding(0, 0, 0, 2)
        };

        var d = new Label
        {
            Text = descText,
            AutoSize = true,
            Font = new Font("Segoe UI", 8.5F),
            Margin = Padding.Empty
        };

        textPanel.Controls.Add(t);
        textPanel.Controls.Add(d);
        panel.Controls.Add(textPanel);
        panel.Controls.Add(iconLabel);

        panel.Click += (_, _) => WalkthroughRequested?.Invoke(id);
        iconLabel.Click += (_, _) => WalkthroughRequested?.Invoke(id);
        t.Click += (_, _) => WalkthroughRequested?.Invoke(id);
        d.Click += (_, _) => WalkthroughRequested?.Invoke(id);

        cards.Add(panel);
        return panel;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) logo.Image?.Dispose();
        base.Dispose(disposing);
    }
}
