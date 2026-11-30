using System.Drawing;

namespace KeyceCode.Views;

/// <summary>
/// Palette de commandes moderne conforme aux maquettes (Screenshot 195121.png).
/// Supporte les préfixes de mode :
///   >  — Commandes
///   @  — Symboles dans le fichier
///   :  — Aller à la ligne
///   %  — Rechercher dans le fichier
/// </summary>
internal sealed class CommandPaletteForm : Form
{
    // ── Données ───────────────────────────────────────────────────────────────
    private readonly IReadOnlyList<(string Label, Action Action)> commands;
    private readonly IReadOnlyList<(string Label, Action Action)>? symbolActions;
    private readonly Action<string>? gotoLineAction;
    private readonly Action<string>? searchTextAction;

    // ── Contrôles ─────────────────────────────────────────────────────────────
    private readonly Panel topBar;
    private readonly TextBox search;
    private readonly Label hintBar;
    private readonly ListBox results;
    private readonly Panel hintPanel;

    // ── Préfixes ──────────────────────────────────────────────────────────────
    private enum PaletteMode { Commands, Symbols, GotoLine, SearchText }

    public CommandPaletteForm(
        IEnumerable<(string Label, Action Action)> commands,
        IEnumerable<(string Label, Action Action)>? symbolActions = null,
        Action<string>? gotoLineAction = null,
        Action<string>? searchTextAction = null)
    {
        this.commands      = commands.ToArray();
        this.symbolActions = symbolActions?.ToArray();
        this.gotoLineAction  = gotoLineAction;
        this.searchTextAction = searchTextAction;

        // ── Fenêtre ─────────────────────────────────────────────────────────
        Text = string.Empty;
        ClientSize = new Size(680, 480);
        MinimumSize = new Size(540, 360);
        StartPosition = FormStartPosition.CenterParent;
        AutoScaleMode = AutoScaleMode.Font;
        FormBorderStyle = FormBorderStyle.None;   // Sans bordure — style VS Code
        BackColor = Color.FromArgb(37, 40, 48);
        Padding = new Padding(1);  // Bordure fine simulée

        // ── Barre de recherche ───────────────────────────────────────────────
        topBar = new Panel
        {
            Dock = DockStyle.Top,
            Height = 44,
            BackColor = Color.FromArgb(50, 55, 65),
            Padding = new Padding(8, 6, 8, 6)
        };

        search = new TextBox
        {
            Dock = DockStyle.Fill,
            PlaceholderText = "> Rechercher une commande…",
            BorderStyle = BorderStyle.None,
            Font = new Font("Segoe UI", 13F),
            BackColor = Color.FromArgb(50, 55, 65),
            ForeColor = Color.Gainsboro
        };
        search.TextChanged += (_, _) => RefreshResults();
        search.KeyDown     += Search_KeyDown;
        topBar.Controls.Add(search);

        // ── Bandeau d'aide sur les modes ─────────────────────────────────────
        hintPanel = new Panel
        {
            Dock = DockStyle.Top,
            Height = 32,
            BackColor = Color.FromArgb(30, 33, 40),
            Padding = new Padding(8, 0, 8, 0)
        };
        var hintsFlow = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false
        };
        hintsFlow.Controls.AddRange(BuildHints());
        hintPanel.Controls.Add(hintsFlow);

        hintBar = new Label
        {
            Dock = DockStyle.Top,
            Height = 24,
            Text = "  Commandes disponibles",
            Font = new Font("Segoe UI", 8.5F),
            ForeColor = Color.Gray,
            BackColor = Color.FromArgb(37, 40, 48),
            TextAlign = ContentAlignment.MiddleLeft
        };

        // ── Liste de résultats ───────────────────────────────────────────────
        results = new ListBox
        {
            Dock = DockStyle.Fill,
            IntegralHeight = false,
            BorderStyle = BorderStyle.None,
            BackColor = Color.FromArgb(37, 40, 48),
            ForeColor = Color.Gainsboro,
            Font = new Font("Segoe UI", 10F),
            ItemHeight = 28,
            DrawMode = DrawMode.OwnerDrawFixed
        };
        results.DrawItem    += Results_DrawItem;
        results.DoubleClick += (_, _) => ExecuteSelected();
        results.KeyDown     += Results_KeyDown;

        Controls.Add(results);
        Controls.Add(hintBar);
        Controls.Add(hintPanel);
        Controls.Add(topBar);

        // Bordure 1px simulée via Paint
        Paint += (_, e) => e.Graphics.DrawRectangle(new Pen(Color.FromArgb(80, 90, 110)), 0, 0, Width - 1, Height - 1);

        RefreshResults();
        Shown += (_, _) => { search.Focus(); search.SelectAll(); };

        // Fermer si clic hors fenêtre
        Deactivate += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
    }

    // ── Mode courant ──────────────────────────────────────────────────────────
    private PaletteMode CurrentMode()
    {
        var t = search.Text;
        if (t.StartsWith('>'))  return PaletteMode.Commands;
        if (t.StartsWith('@'))  return PaletteMode.Symbols;
        if (t.StartsWith(':'))  return PaletteMode.GotoLine;
        if (t.StartsWith('%'))  return PaletteMode.SearchText;
        return PaletteMode.Commands;  // défaut
    }

    private static Control[] BuildHints()
    {
        var defs = new[] {
            (">", "Commandes"),
            ("@", "Symboles"),
            (":", "Aller à la ligne"),
            ("%", "Rechercher dans le fichier")
        };
        var list = new List<Control>();
        foreach (var (prefix, label) in defs)
        {
            var badge = new Label
            {
                Text = prefix,
                AutoSize = false,
                Width = 20,
                Height = 20,
                TextAlign = ContentAlignment.MiddleCenter,
                BackColor = Color.FromArgb(60, 65, 78),
                ForeColor = Color.Gainsboro,
                Font = new Font("Consolas", 9F, FontStyle.Bold),
                Margin = new Padding(6, 6, 2, 0)
            };
            var lbl = new Label
            {
                Text = label,
                AutoSize = true,
                ForeColor = Color.DarkGray,
                Font = new Font("Segoe UI", 8.5F),
                Margin = new Padding(0, 8, 12, 0)
            };
            list.Add(badge); list.Add(lbl);
        }
        return list.ToArray();
    }

    // ── Rafraîchissement ──────────────────────────────────────────────────────
    private void RefreshResults()
    {
        results.Items.Clear();
        var mode  = CurrentMode();
        var query = search.Text.TrimStart('>', '@', ':', '%').Trim();

        switch (mode)
        {
            case PaletteMode.Commands:
                hintBar.Text = "  Commandes disponibles";
                foreach (var cmd in commands
                    .Where(c => query.Length == 0 || c.Label.Contains(query, StringComparison.CurrentCultureIgnoreCase)))
                    results.Items.Add(cmd.Label);
                break;

            case PaletteMode.Symbols:
                hintBar.Text = "  Symboles dans le fichier courant";
                if (symbolActions is not null)
                    foreach (var s in symbolActions
                        .Where(s => query.Length == 0 || s.Label.Contains(query, StringComparison.CurrentCultureIgnoreCase)))
                        results.Items.Add(s.Label);
                else
                    results.Items.Add("(Aucun symbole disponible)");
                break;

            case PaletteMode.GotoLine:
                hintBar.Text = "  Entrez un numéro de ligne puis appuyez sur Entrée";
                if (!string.IsNullOrWhiteSpace(query)) results.Items.Add($"Aller à la ligne {query}");
                break;

            case PaletteMode.SearchText:
                hintBar.Text = "  Entrez le texte à rechercher puis appuyez sur Entrée";
                if (!string.IsNullOrWhiteSpace(query)) results.Items.Add($"Rechercher : {query}");
                break;
        }

        if (results.Items.Count > 0) results.SelectedIndex = 0;
    }

    // ── Dessin personnalisé ───────────────────────────────────────────────────
    private void Results_DrawItem(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0) return;
        var selected = (e.State & DrawItemState.Selected) != 0;
        var bg = selected ? Color.FromArgb(0, 122, 204) : Color.FromArgb(37, 40, 48);
        var fg = Color.Gainsboro;
        e.Graphics.FillRectangle(new SolidBrush(bg), e.Bounds);
        if (results.Items[e.Index] is string text)
        {
            var icon = text.StartsWith("Extension") ? "⊞" : text.StartsWith("Git") ? "⑂" : text.StartsWith("IA") ? "✦" : "⬥";
            var rect = new Rectangle(e.Bounds.X + 8, e.Bounds.Y, e.Bounds.Width - 8, e.Bounds.Height);
            e.Graphics.DrawString($" {icon}  {text}", results.Font, new SolidBrush(fg), rect, StringFormat.GenericDefault);
        }
        e.DrawFocusRectangle();
    }

    // ── Clavier ───────────────────────────────────────────────────────────────
    private void Search_KeyDown(object? sender, KeyEventArgs e)
    {
        switch (e.KeyCode)
        {
            case Keys.Enter:
                ExecuteSelected();
                e.Handled = true;
                break;
            case Keys.Escape:
                DialogResult = DialogResult.Cancel;
                Close();
                break;
            case Keys.Down when results.Items.Count > 0:
                results.Focus();
                results.SelectedIndex = Math.Min(results.SelectedIndex + 1, results.Items.Count - 1);
                break;
        }
    }

    private void Results_KeyDown(object? sender, KeyEventArgs e)
    {
        switch (e.KeyCode)
        {
            case Keys.Enter:  ExecuteSelected(); break;
            case Keys.Escape: DialogResult = DialogResult.Cancel; Close(); break;
            case Keys.Up when results.SelectedIndex <= 0:
                search.Focus();
                break;
        }
    }

    // ── Exécution ─────────────────────────────────────────────────────────────
    private void ExecuteSelected()
    {
        var mode  = CurrentMode();
        var query = search.Text.TrimStart('>', '@', ':', '%').Trim();

        if (mode == PaletteMode.GotoLine && gotoLineAction is not null && !string.IsNullOrWhiteSpace(query))
        {
            DialogResult = DialogResult.OK; Close(); gotoLineAction(query); return;
        }
        if (mode == PaletteMode.SearchText && searchTextAction is not null && !string.IsNullOrWhiteSpace(query))
        {
            DialogResult = DialogResult.OK; Close(); searchTextAction(query); return;
        }

        if (results.SelectedItem is not string label) return;
        // Cherche la commande ou le symbole correspondant
        var pool = mode == PaletteMode.Symbols && symbolActions is not null
            ? symbolActions : commands;
        var cmd = pool.FirstOrDefault(c => c.Label == label);
        if (cmd.Action is null) return;
        DialogResult = DialogResult.OK;
        Close();
        cmd.Action();
    }
}
