using KeyceCode.ViewModels;
using KeyceCode.Models;

namespace KeyceCode.Views;

public partial class TerminalView
{
    public TerminalView()
    {
        InitializeComponent();

        // Défilement automatique vers la dernière ligne.
        DataContextChanged += (_, e) =>
        {
            if (e.NewValue is TerminalViewModel vm)
                vm.Log.Lines.CollectionChanged += (_, _) => ScrollToEnd();
        };
        LinesList.MouseDoubleClick += (_, _) =>
        {
            if (DataContext is TerminalViewModel vm && LinesList.SelectedItem is ConsoleLine { Diagnostic: { } diagnostic })
                vm.ActivateDiagnostic(diagnostic);
        };
        LinesList.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != System.Windows.Input.Key.C ||
                (System.Windows.Input.Keyboard.Modifiers & System.Windows.Input.ModifierKeys.Control) == 0)
                return;

            var lines = LinesList.SelectedItems.Cast<ConsoleLine>().Select(line => line.Text).ToArray();
            if (lines.Length == 0 && LinesList.SelectedItem is ConsoleLine selected)
                lines = [selected.Text];
            if (lines.Length == 0) return;

            try
            {
                System.Windows.Clipboard.SetText(string.Join(Environment.NewLine, lines));
                e.Handled = true;
            }
            catch (System.Runtime.InteropServices.ExternalException) { }
        };
    }

    private void ScrollToEnd()
    {
        if (LinesList.Items.Count > 0)
            LinesList.ScrollIntoView(LinesList.Items[LinesList.Items.Count - 1]);
    }
}
