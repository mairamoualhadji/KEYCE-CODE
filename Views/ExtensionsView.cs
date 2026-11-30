using System.Drawing;
using System.Windows.Forms;
using KeyceCode.Services;

namespace KeyceCode.Views;

/// <summary>
/// Vue latérale des extensions conforme aux maquettes (Screenshot 195311.png).
/// Permet de visualiser, filtrer et gérer les extensions installées.
/// </summary>
public sealed class ExtensionsView : UserControl
{
    private readonly TextBox searchBox;
    private readonly Label sectionLabel;
    private readonly FlowLayoutPanel listPanel;
    private readonly ExtensionService extensionService;
    private List<ExtensionDescriptor> currentDescriptors = [];

    // Raised when an extension is enabled or disabled (reserved for future use)
    // public event Action? ExtensionChanged;

    public ExtensionsView(ExtensionService extensionService)
    {
        this.extensionService = extensionService;
        Dock = DockStyle.Fill;
        BackColor = Color.FromArgb(30, 33, 40);

        var topPanel = new Panel
        {
            Dock = DockStyle.Top,
            Height = 44,
            Padding = new Padding(8, 8, 8, 4)
        };

        searchBox = new TextBox
        {
            Dock = DockStyle.Fill,
            PlaceholderText = "Rechercher des extensions…",
            BorderStyle = BorderStyle.FixedSingle,
            Font = new Font("Segoe UI", 9.5F)
        };
        searchBox.TextChanged += (_, _) => FilterList();
        topPanel.Controls.Add(searchBox);

        sectionLabel = new Label
        {
            Dock = DockStyle.Top,
            Height = 28,
            Text = "  INSTALLÉES",
            TextAlign = ContentAlignment.MiddleLeft,
            Font = new Font("Segoe UI", 8.5F, FontStyle.Bold),
            ForeColor = Color.DarkGray
        };

        listPanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoScroll = true,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            Padding = new Padding(4)
        };

        Controls.Add(listPanel);
        Controls.Add(sectionLabel);
        Controls.Add(topPanel);

        ApplyTheme(dark: true);
        RefreshExtensions();
    }

    public void RefreshExtensions(string? workspacePath = null)
    {
        try
        {
            currentDescriptors = extensionService.Load(workspacePath).ToList();
            FilterList();
        }
        catch
        {
            // Ignore load errors in view
        }
    }

    private void FilterList()
    {
        listPanel.Controls.Clear();
        var query = searchBox.Text.Trim();

        var filtered = currentDescriptors
            .Where(d => string.IsNullOrEmpty(query) || (d.Id ?? "").Contains(query, StringComparison.OrdinalIgnoreCase))
            .ToList();
#pragma warning disable CS8602

        sectionLabel.Text = $"  INSTALLÉES ({filtered.Count})";

        if (filtered.Count == 0)
        {
            listPanel.Controls.Add(new Label
            {
                Text = "Aucune extension trouvée.\nPlacez vos extensions dans %APPDATA%\\KeyceCode\\extensions",
                AutoSize = true,
                ForeColor = Color.Gray,
                Font = new Font("Segoe UI", 8.5F, FontStyle.Italic),
                Padding = new Padding(12)
            });
            return;
        }

        foreach (var ext in filtered)
        {
            var item = CreateExtensionItem(ext);
            listPanel.Controls.Add(item);
        }
    }

    private Control CreateExtensionItem(ExtensionDescriptor descriptor)
    {
        var panel = new Panel
        {
            Width = 240,
            Height = 64,
            Margin = new Padding(0, 0, 0, 4),
            BackColor = Color.FromArgb(37, 40, 48),
            Padding = new Padding(6)
        };

        var icon = new Label
        {
            Text = descriptor.Loaded ? "⊞" : "⚠",
            Dock = DockStyle.Left,
            Width = 32,
            Font = new Font("Segoe UI Symbol", 13F),
            TextAlign = ContentAlignment.MiddleCenter,
            ForeColor = descriptor.Loaded ? Color.FromArgb(0, 122, 204) : Color.Goldenrod
        };

        var textPanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            Margin = Padding.Empty
        };

        var title = new Label
        {
            Text = descriptor.Id,
            AutoSize = true,
            Font = new Font("Segoe UI", 9F, FontStyle.Bold),
            ForeColor = Color.Gainsboro
        };

        var status = new Label
        {
            Text = descriptor.Loaded ? "Actif" : descriptor.Error ?? "Inactif",
            AutoSize = true,
            Font = new Font("Segoe UI", 8F),
            ForeColor = descriptor.Loaded ? Color.LightGreen : Color.Tomato
        };

        textPanel.Controls.Add(title);
        textPanel.Controls.Add(status);
        panel.Controls.Add(textPanel);
        panel.Controls.Add(icon);

        return panel;
    }

    public void ApplyTheme(bool dark)
    {
        var bg = dark ? Color.FromArgb(30, 33, 40) : Color.FromArgb(248, 249, 251);
        var fg = dark ? Color.Gainsboro : Color.FromArgb(32, 35, 40);
        var inputBg = dark ? Color.FromArgb(45, 49, 58) : Color.White;

        BackColor = bg;
        ForeColor = fg;
        searchBox.BackColor = inputBg;
        searchBox.ForeColor = fg;
    }
}
