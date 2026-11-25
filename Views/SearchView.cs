using KeyceCode.Models;

namespace KeyceCode.Views;

/// <summary>
/// Panneau de recherche de workspace. La vue ne parcourt jamais le disque elle-même :
/// elle remonte la demande au workbench et affiche seulement les résultats reçus.
/// </summary>
public sealed class SearchView : UserControl
{
    private readonly TextBox query = new() { Dock = DockStyle.Top, PlaceholderText = "Rechercher dans les fichiers" };
    private readonly CheckBox caseSensitive = new() { Text = "Respecter la casse", AutoSize = true };
    private readonly CheckBox regularExpression = new() { Text = "Expression régulière", AutoSize = true };
    private readonly Button searchButton = new() { Text = "Rechercher", AutoSize = true, FlatStyle = FlatStyle.Flat };
    private readonly Label summary = new() { Dock = DockStyle.Top, Height = 28, Padding = new Padding(8, 6, 4, 0), Text = "Ouvrez un dossier puis lancez une recherche." };
    private readonly ListBox results = new() { Dock = DockStyle.Fill, BorderStyle = BorderStyle.None, IntegralHeight = false };

    public event Action<string, bool, bool>? SearchRequested;
    public event Action<SearchResult>? ResultActivated;

    public SearchView()
    {
        Dock = DockStyle.Fill;
        results.DisplayMember = nameof(SearchResult.Display);
        var title = new Label
        {
            Text = "  RECHERCHE", Dock = DockStyle.Top, Height = 32,
            TextAlign = ContentAlignment.MiddleLeft, Font = new Font("Segoe UI", 9, FontStyle.Bold)
        };
        var options = new FlowLayoutPanel
        {
            Dock = DockStyle.Top, Height = 38, Padding = new Padding(7, 4, 4, 2),
            WrapContents = false
        };
        searchButton.FlatAppearance.BorderSize = 1;
        options.Controls.Add(searchButton);
        options.Controls.Add(caseSensitive);
        options.Controls.Add(regularExpression);

        Controls.Add(results);
        Controls.Add(summary);
        Controls.Add(options);
        Controls.Add(query);
        Controls.Add(title);

        searchButton.Click += (_, _) => RequestSearch();
        query.KeyDown += (_, eventArgs) =>
        {
            if (eventArgs.KeyCode != Keys.Enter) return;
            eventArgs.SuppressKeyPress = true;
            RequestSearch();
        };
        results.DoubleClick += (_, _) => ActivateSelected();
        results.KeyDown += (_, eventArgs) =>
        {
            if (eventArgs.KeyCode == Keys.Enter) ActivateSelected();
        };
        ApplyTheme(dark: true);
    }

    public void FocusQuery() => query.Focus();

    public void ShowResults(string searchText, IReadOnlyList<SearchResult> matches)
    {
        results.BeginUpdate();
        try
        {
            results.Items.Clear();
            foreach (var match in matches)
                results.Items.Add(match);
        }
        finally { results.EndUpdate(); }

        summary.Text = matches.Count == 0
            ? $"Aucun résultat pour « {searchText} »."
            : $"{matches.Count} résultat(s) pour « {searchText} ». Double-cliquez pour ouvrir.";
    }

    public void ShowMessage(string message)
    {
        results.Items.Clear();
        summary.Text = message;
    }

    public void ApplyTheme(bool dark)
    {
        var background = dark ? Color.FromArgb(30, 33, 40) : Color.FromArgb(248, 249, 251);
        var input = dark ? Color.FromArgb(37, 40, 48) : Color.White;
        var foreground = dark ? Color.Gainsboro : Color.FromArgb(32, 35, 40);
        var subtle = dark ? Color.Silver : Color.FromArgb(80, 86, 96);
        var accent = dark ? Color.FromArgb(0, 122, 204) : Color.FromArgb(0, 104, 156);

        BackColor = background;
        ForeColor = foreground;
        query.BackColor = input;
        query.ForeColor = foreground;
        results.BackColor = background;
        results.ForeColor = foreground;
        summary.BackColor = background;
        summary.ForeColor = subtle;
        searchButton.BackColor = accent;
        searchButton.ForeColor = Color.White;
        foreach (Control child in Controls.OfType<FlowLayoutPanel>().SelectMany(panel => panel.Controls.Cast<Control>()))
        {
            if (child is CheckBox) { child.BackColor = background; child.ForeColor = foreground; }
        }
    }

    private void RequestSearch()
    {
        var text = query.Text.Trim();
        if (text.Length == 0)
        {
            ShowMessage("Saisissez le texte à rechercher.");
            return;
        }
        SearchRequested?.Invoke(text, caseSensitive.Checked, regularExpression.Checked);
    }

    private void ActivateSelected()
    {
        if (results.SelectedItem is SearchResult result) ResultActivated?.Invoke(result);
    }
}
