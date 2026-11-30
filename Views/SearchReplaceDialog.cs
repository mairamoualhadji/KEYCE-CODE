using KeyceCode.Models;

namespace KeyceCode.Views;

internal sealed class SearchReplaceDialog : Form
{
    private readonly TextBox query = new() { Dock = DockStyle.Fill };
    private readonly TextBox replacement = new() { Dock = DockStyle.Fill };
    private readonly CheckBox matchCase = new() { Text = "Respecter la casse", AutoSize = true };
    private readonly CheckBox regularExpression = new() { Text = "Expression régulière", AutoSize = true };
    private readonly CheckBox wholeWord = new() { Text = "Mot entier", AutoSize = true };

    public SearchReplaceDialog(bool replaceMode)
    {
        Text = replaceMode ? "Remplacer" : "Rechercher";
        ClientSize = new Size(580, replaceMode ? 310 : 260);
        MinimumSize = new Size(480, replaceMode ? 270 : 220);
        StartPosition = FormStartPosition.CenterParent;
        AutoScaleMode = AutoScaleMode.Font;
        FormBorderStyle = FormBorderStyle.Sizable;
        MaximizeBox = true;
        MinimizeBox = false;

        var bottomPanel = new Panel { Dock = DockStyle.Bottom, Height = 56, Padding = new Padding(14, 8, 14, 12) };
        var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Fill, AutoSize = false, WrapContents = false };
        var cancel = new Button { Text = "Annuler", Width = 100, Height = 34, DialogResult = DialogResult.Cancel };
        var accept = new Button { Text = replaceMode ? "Remplacer tout" : "Rechercher", Width = 130, Height = 34, DialogResult = DialogResult.OK, Font = new Font("Segoe UI", 9F, FontStyle.Bold) };
        buttons.Controls.Add(accept);
        buttons.Controls.Add(cancel);
        bottomPanel.Controls.Add(buttons);

        var content = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(14) };
        var table = new TableLayoutPanel { Dock = DockStyle.Top, Padding = new Padding(0), ColumnCount = 2, RowCount = replaceMode ? 3 : 2, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 120));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        table.Controls.Add(new Label { Text = "Rechercher :", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 0);
        table.Controls.Add(query, 1, 0);
        if (replaceMode)
        {
            table.Controls.Add(new Label { Text = "Remplacer par :", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 1);
            table.Controls.Add(replacement, 1, 1);
        }

        var options = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true, Padding = new Padding(0, 12, 0, 0) };
        options.Controls.Add(matchCase);
        options.Controls.Add(regularExpression);
        options.Controls.Add(wholeWord);

        content.Controls.Add(options);
        content.Controls.Add(table);

        Controls.Add(content);
        Controls.Add(bottomPanel);
        AcceptButton = accept;
        CancelButton = cancel;
    }

    public string Query => query.Text;
    public string Replacement => replacement.Text;
    public TextSearchOptions Options => new(matchCase.Checked, regularExpression.Checked, wholeWord.Checked);
}
