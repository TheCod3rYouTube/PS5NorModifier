using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using PS5NorModifier.App.ViewModels;

namespace PS5NorModifier.App.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        // Drop a .bin file anywhere on the window to open it in the NOR editor.
        DragDrop.SetAllowDrop(this, true);
        AddHandler(DragDrop.DropEvent, OnDrop);
    }

    private async void OnDrop(object? sender, DragEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm) return;
#pragma warning disable CS0618 // DataTransfer replacement is still new; GetFiles works on all platforms
        var path = e.Data.GetFiles()?.FirstOrDefault()?.TryGetLocalPath();
#pragma warning restore CS0618
        if (path is null) return;
        vm.SelectedTab = 0;
        await vm.NorEditor.LoadAsync(path);
    }
}
