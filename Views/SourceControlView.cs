using KeyceCode.Models;

namespace KeyceCode.Views;

/// <summary>
/// Vue latérale dédiée au contrôle de code source, inspirée du panneau Source Control
/// des éditeurs modernes. Elle ne connaît pas Git directement : les actions sont
/// remontées à Form1, qui les exécute via GitService.
/// </summary>
public sealed class SourceControlView : UserControl
{
    private readonly Label repositoryLabel = new() { Dock = DockStyle.Top, Height = 26, Padding = new Padding(8, 5, 4, 0), ForeColor = Color.Silver, Font = new Font("Segoe UI", 8.5F, FontStyle.Bold), Text = "Aucun dépôt ouvert" };
    private readonly Label branchLabel = new() { Dock = DockStyle.Top, Height = 24, Padding = new Padding(8, 2, 4, 0), ForeColor = Color.LightSkyBlue };
    private readonly Panel commitPanel = new() { Dock = DockStyle.Top, Height = 74, Padding = new Padding(8, 4, 8, 6), BackColor = Color.FromArgb(30, 33, 40) };
    private readonly TextBox commitMessageBox = new() { Dock = DockStyle.Top, PlaceholderText = "Message (Ctrl+Entrée pour valider)", BorderStyle = BorderStyle.FixedSingle, BackColor = Color.FromArgb(45, 49, 58), ForeColor = Color.Gainsboro, Font = new Font("Segoe UI", 9F) };
    private readonly Button commitActionButton = new() { Dock = DockStyle.Bottom, Height = 28, Text = "✓ Valider (Commit)", FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(0, 122, 204), ForeColor = Color.White, Font = new Font("Segoe UI", 9F, FontStyle.Bold), Cursor = Cursors.Hand };
    private readonly ToolStrip actions;
    private readonly StatusStrip statusStrip;
    private readonly ListView files = new() { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, HideSelection = false, MultiSelect = false, BorderStyle = BorderStyle.None, BackColor = Color.FromArgb(30, 33, 40), ForeColor = Color.Gainsboro, HeaderStyle = ColumnHeaderStyle.Nonclickable };
    private readonly ToolStripStatusLabel countLabel = new("0 changement") { Spring = true, TextAlign = ContentAlignment.MiddleLeft };
    private readonly ToolStripButton stageButton = new("Indexer") { Enabled = false };
    private readonly ToolStripButton unstageButton = new("Désindexer") { Enabled = false };
    private readonly ToolStripButton diffButton = new("Diff") { Enabled = false };
    private readonly ToolStripButton openConflictButton = new("Ouvrir le conflit") { Enabled = false };
    private readonly ToolStripButton oursButton = new("Garder le nôtre") { Enabled = false };
    private readonly ToolStripButton theirsButton = new("Garder l’autre") { Enabled = false };
    private readonly ToolStripButton resolvedButton = new("Marquer résolu") { Enabled = false };

    public event Action? RefreshRequested;
    public event Action? CommitRequested;
    public event Action<string>? CommitWithMessageRequested;
    public event Action<string>? StageRequested;
    public event Action<string>? UnstageRequested;
    public event Action<string, bool>? DiffRequested;
    public event Action<string>? ConflictFileRequested;
    public event Action<string, GitConflictResolution>? ConflictResolutionRequested;

    public SourceControlView()
    {
        Dock = DockStyle.Fill;
        BackColor = Color.FromArgb(30, 33, 40);

        files.Columns.Add("État", 58);
        files.Columns.Add("Fichier", 250);
        files.SelectedIndexChanged += (_, _) => UpdateButtons();
        files.DoubleClick += (_, _) =>
        {
            if (SelectedFile is { } selected)
            {
                if (selected.IsConflict) ConflictFileRequested?.Invoke(selected.Path);
                else DiffRequested?.Invoke(selected.Path, selected.IndexStatus != " ");
            }
        };

        actions = new ToolStrip { Dock = DockStyle.Top, GripStyle = ToolStripGripStyle.Hidden, BackColor = Color.FromArgb(30, 33, 40), ForeColor = Color.Gainsboro, Renderer = new ToolStripProfessionalRenderer(new DarkColors()) };
        var refresh = new ToolStripButton("Actualiser") { ToolTipText = "Actualiser l’état Git" };
        refresh.Click += (_, _) => RefreshRequested?.Invoke();
        stageButton.Click += (_, _) => { if (SelectedFile is { } file) StageRequested?.Invoke(file.Path); };
        unstageButton.Click += (_, _) => { if (SelectedFile is { } file) UnstageRequested?.Invoke(file.Path); };
        diffButton.Click += (_, _) => { if (SelectedFile is { } file) DiffRequested?.Invoke(file.Path, file.IndexStatus != " "); };
        openConflictButton.Click += (_, _) => { if (SelectedFile is { IsConflict: true } file) ConflictFileRequested?.Invoke(file.Path); };
        oursButton.Click += (_, _) => { if (SelectedFile is { IsConflict: true } file) ConflictResolutionRequested?.Invoke(file.Path, GitConflictResolution.Ours); };
        theirsButton.Click += (_, _) => { if (SelectedFile is { IsConflict: true } file) ConflictResolutionRequested?.Invoke(file.Path, GitConflictResolution.Theirs); };
        resolvedButton.Click += (_, _) => { if (SelectedFile is { IsConflict: true } file) ConflictResolutionRequested?.Invoke(file.Path, GitConflictResolution.MarkResolved); };
        var commit = new ToolStripButton("Commit") { ToolTipText = "Créer un commit avec les changements indexés" };
        commit.Click += (_, _) => TriggerCommit();
        actions.Items.AddRange([refresh, new ToolStripSeparator(), stageButton, unstageButton, diffButton, openConflictButton, oursButton, theirsButton, resolvedButton, new ToolStripSeparator(), commit]);

        commitActionButton.FlatAppearance.BorderSize = 0;
        commitActionButton.Click += (_, _) => TriggerCommit();
        commitMessageBox.KeyDown += (_, e) =>
        {
            if (e.Control && e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                TriggerCommit();
            }
        };
        commitPanel.Controls.Add(commitActionButton);
        commitPanel.Controls.Add(commitMessageBox);

        statusStrip = new StatusStrip { Dock = DockStyle.Bottom, BackColor = Color.FromArgb(30, 33, 40), ForeColor = Color.Silver };
        statusStrip.Items.Add(countLabel);

        Controls.Add(files);
        Controls.Add(statusStrip);
        Controls.Add(commitPanel);
        Controls.Add(branchLabel);
        Controls.Add(repositoryLabel);
        Controls.Add(actions);
    }

    private void TriggerCommit()
    {
        var msg = commitMessageBox.Text.Trim();
        if (!string.IsNullOrEmpty(msg))
        {
            CommitWithMessageRequested?.Invoke(msg);
            commitMessageBox.Clear();
        }
        else
        {
            CommitRequested?.Invoke();
        }
    }

    public void ApplyTheme(bool dark)
    {
        var bg = dark ? Color.FromArgb(30, 33, 40) : Color.FromArgb(245, 246, 248);
        var fg = dark ? Color.Gainsboro : Color.FromArgb(32, 35, 40);
        var inputBg = dark ? Color.FromArgb(45, 49, 58) : Color.White;

        BackColor = bg;
        ForeColor = fg;
        repositoryLabel.ForeColor = dark ? Color.Silver : Color.FromArgb(70, 75, 85);
        branchLabel.ForeColor = dark ? Color.LightSkyBlue : Color.FromArgb(0, 102, 204);
        commitPanel.BackColor = bg;
        commitMessageBox.BackColor = inputBg;
        commitMessageBox.ForeColor = fg;
        files.BackColor = bg;
        files.ForeColor = fg;
        actions.BackColor = bg;
        actions.ForeColor = fg;
        statusStrip.BackColor = bg;
        statusStrip.ForeColor = dark ? Color.Silver : Color.FromArgb(70, 75, 85);
    }

    public GitFileStatus? SelectedFile => files.SelectedItems.Count == 0 ? null : files.SelectedItems[0].Tag as GitFileStatus;

    public void ClearRepository()
    {
        repositoryLabel.Text = "Aucun dépôt ouvert";
        branchLabel.Text = string.Empty;
        files.Items.Clear();
        countLabel.Text = "0 changement";
        UpdateButtons();
    }

    public void ApplySnapshot(GitStatusSnapshot snapshot)
    {
        repositoryLabel.Text = "CONTRÔLE DE CODE SOURCE";
        var conflicts = snapshot.Files.Count(file => file.IsConflict);
        branchLabel.Text = conflicts == 0
            ? $"Branche : {snapshot.Branch}"
            : $"Branche : {snapshot.Branch} • {conflicts} conflit(s) à résoudre";
        files.BeginUpdate();
        try
        {
            files.Items.Clear();
            var staged = files.Groups.Add("staged", "Changements indexés");
            var working = files.Groups.Add("working", "Changements");
            foreach (var file in snapshot.Files.OrderBy(item => item.Path, StringComparer.OrdinalIgnoreCase))
            {
                bool isStaged = file.IndexStatus != " " && file.IndexStatus != "?";
                var item = new ListViewItem(DisplayStatus(file)) { Tag = file, ForeColor = file.IsConflict ? Color.OrangeRed : (isStaged ? Color.LightGreen : Color.Khaki), Group = isStaged ? staged : working };
                item.SubItems.Add(file.Path);
                files.Items.Add(item);
            }
            countLabel.Text = snapshot.Files.Count == 1 ? "1 changement" : $"{snapshot.Files.Count} changements";
        }
        finally { files.EndUpdate(); }
        UpdateButtons();
    }

    private void UpdateButtons()
    {
        var selected = SelectedFile;
        stageButton.Enabled = selected is not null && (selected.WorkTreeStatus != " " || selected.IndexStatus == "?");
        unstageButton.Enabled = selected is not null && selected.IndexStatus != " " && selected.IndexStatus != "?";
        diffButton.Enabled = selected is not null;
        openConflictButton.Enabled = selected?.IsConflict == true;
        oursButton.Enabled = selected?.IsConflict == true;
        theirsButton.Enabled = selected?.IsConflict == true;
        resolvedButton.Enabled = selected?.IsConflict == true;
    }

    private static string DisplayStatus(GitFileStatus file) => file.IndexStatus == "?" ? "?" : $"{file.IndexStatus}{file.WorkTreeStatus}";

    private sealed class DarkColors : ProfessionalColorTable
    {
        public override Color MenuBorder => Color.FromArgb(70, 74, 84);
        public override Color MenuItemSelected => Color.FromArgb(55, 61, 72);
        public override Color ToolStripDropDownBackground => Color.FromArgb(30, 33, 40);
        public override Color ImageMarginGradientBegin => Color.FromArgb(30, 33, 40);
        public override Color ImageMarginGradientMiddle => Color.FromArgb(30, 33, 40);
        public override Color ImageMarginGradientEnd => Color.FromArgb(30, 33, 40);
    }
}
