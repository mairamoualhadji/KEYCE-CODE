using System.ComponentModel;
using System.Runtime.CompilerServices;
using KeyceCode.Models;

namespace KeyceCode.ViewModels;

public sealed class EditorViewModel : INotifyPropertyChanged
{
    private EditorTab? activeTab;

    public BindingList<EditorTab> Tabs { get; } = [];

    public EditorTab? ActiveTab
    {
        get => activeTab;
        set
        {
            if (ReferenceEquals(activeTab, value)) return;
            if (activeTab is not null) activeTab.IsActive = false;
            activeTab = value;
            if (activeTab is not null) activeTab.IsActive = true;
            OnPropertyChanged();
        }
    }

    public void AddTab(EditorTab tab)
    {
        Tabs.Add(tab);
        ActiveTab = tab;
    }

    public void RemoveTab(EditorTab tab)
    {
        var index = Tabs.IndexOf(tab);
        Tabs.Remove(tab);
        if (ReferenceEquals(ActiveTab, tab))
            ActiveTab = Tabs.Count == 0 ? null : Tabs[Math.Min(index, Tabs.Count - 1)];
    }

    public void TogglePin(EditorTab tab)
    {
        if (!Tabs.Contains(tab)) return;
        tab.IsPinned = !tab.IsPinned;
        if (tab.IsPinned)
        {
            tab.IsPreview = false;
            // Move to end of pinned group
            var pinnedCount = Tabs.Count(t => t.IsPinned && !ReferenceEquals(t, tab));
            Tabs.Remove(tab);
            Tabs.Insert(Math.Min(pinnedCount, Tabs.Count), tab);
        }
        OnPropertyChanged(nameof(Tabs));
    }

    public void CloseOtherTabs(EditorTab keepTab)
    {
        var toRemove = Tabs.Where(t => !ReferenceEquals(t, keepTab) && !t.IsPinned).ToList();
        foreach (var t in toRemove)
        {
            RemoveTab(t);
        }
    }

    public void CloseAllTabs(bool preservePinned = true)
    {
        var toRemove = preservePinned ? Tabs.Where(t => !t.IsPinned).ToList() : Tabs.ToList();
        foreach (var t in toRemove)
        {
            RemoveTab(t);
        }
    }

    public EditorTab OpenPreview(CodeFile file)
    {
        var existing = Tabs.FirstOrDefault(t => string.Equals(t.File.FullPath, file.FullPath, StringComparison.OrdinalIgnoreCase));
        if (existing is not null)
        {
            ActiveTab = existing;
            return existing;
        }

        var currentPreview = Tabs.FirstOrDefault(t => t.IsPreview && !t.IsPinned);
        if (currentPreview is not null)
        {
            var idx = Tabs.IndexOf(currentPreview);
            var newTab = new EditorTab { File = file, IsPreview = true };
            Tabs[idx] = newTab;
            ActiveTab = newTab;
            return newTab;
        }

        var tab = new EditorTab { File = file, IsPreview = true };
        AddTab(tab);
        return tab;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
