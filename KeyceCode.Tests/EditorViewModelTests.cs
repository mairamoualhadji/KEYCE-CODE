using KeyceCode.Models;
using KeyceCode.ViewModels;
using Xunit;

namespace KeyceCode.Tests;

public sealed class EditorViewModelTests
{
    [Fact]
    public void AddTab_SelectsTheAddedTab()
    {
        var viewModel = new EditorViewModel();
        var tab = NewTab("Program.cs");

        viewModel.AddTab(tab);

        Assert.Single(viewModel.Tabs);
        Assert.Same(tab, viewModel.ActiveTab);
        Assert.True(tab.IsActive);
    }

    [Fact]
    public void ActivatingAnotherTab_DeactivatesThePreviousTab()
    {
        var viewModel = new EditorViewModel();
        var first = NewTab("Program.cs");
        var second = NewTab("Main.cs");
        viewModel.AddTab(first);
        viewModel.AddTab(second);

        viewModel.ActiveTab = first;

        Assert.Same(first, viewModel.ActiveTab);
        Assert.True(first.IsActive);
        Assert.False(second.IsActive);
    }

    [Fact]
    public void RemovingActiveTab_SelectsTheNextAvailableTab()
    {
        var viewModel = new EditorViewModel();
        var first = NewTab("Program.cs");
        var second = NewTab("Main.cs");
        viewModel.AddTab(first);
        viewModel.AddTab(second);

        viewModel.RemoveTab(second);

        Assert.Single(viewModel.Tabs);
        Assert.Same(first, viewModel.ActiveTab);
    }

    [Fact]
    public void TogglePin_PinsAndMovesTabToFront()
    {
        var viewModel = new EditorViewModel();
        var tab1 = NewTab("File1.cs");
        var tab2 = NewTab("File2.cs");
        var tab3 = NewTab("File3.cs");
        viewModel.AddTab(tab1);
        viewModel.AddTab(tab2);
        viewModel.AddTab(tab3);

        viewModel.TogglePin(tab3);

        Assert.True(tab3.IsPinned);
        Assert.Same(tab3, viewModel.Tabs[0]);

        viewModel.TogglePin(tab3);
        Assert.False(tab3.IsPinned);
    }

    [Fact]
    public void CloseOtherTabs_PreservesPinnedTabs()
    {
        var viewModel = new EditorViewModel();
        var tab1 = NewTab("File1.cs");
        var tab2 = NewTab("File2.cs");
        var tab3 = NewTab("File3.cs");
        viewModel.AddTab(tab1);
        viewModel.AddTab(tab2);
        viewModel.AddTab(tab3);

        viewModel.TogglePin(tab1);

        // Keep tab2, tab1 is pinned so it shouldn't close, tab3 should close
        viewModel.CloseOtherTabs(tab2);

        Assert.Equal(2, viewModel.Tabs.Count);
        Assert.Contains(tab1, viewModel.Tabs);
        Assert.Contains(tab2, viewModel.Tabs);
        Assert.DoesNotContain(tab3, viewModel.Tabs);
    }

    [Fact]
    public void CloseAllTabs_PreservesPinnedTabsByDefault()
    {
        var viewModel = new EditorViewModel();
        var tab1 = NewTab("File1.cs");
        var tab2 = NewTab("File2.cs");
        viewModel.AddTab(tab1);
        viewModel.AddTab(tab2);

        viewModel.TogglePin(tab1);

        viewModel.CloseAllTabs(preservePinned: true);

        Assert.Single(viewModel.Tabs);
        Assert.Same(tab1, viewModel.Tabs[0]);
    }

    [Fact]
    public void OpenPreview_ReusesExistingPreviewTab()
    {
        var viewModel = new EditorViewModel();
        var file1 = new CodeFile { Name = "Preview1.cs", FullPath = "C:\\Projet\\Preview1.cs" };
        var file2 = new CodeFile { Name = "Preview2.cs", FullPath = "C:\\Projet\\Preview2.cs" };

        var preview1 = viewModel.OpenPreview(file1);
        Assert.True(preview1.IsPreview);
        Assert.Single(viewModel.Tabs);

        var preview2 = viewModel.OpenPreview(file2);
        Assert.True(preview2.IsPreview);
        Assert.Single(viewModel.Tabs);
        Assert.Equal("Preview2.cs", viewModel.Tabs[0].File.Name);
    }

    private static EditorTab NewTab(string name) => new()
    {
        File = new CodeFile { Name = name, FullPath = Path.Combine("C:\\Projet", name) }
    };
}
