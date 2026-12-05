using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using PS5NorModifier.App.Services;
using PS5NorModifier.App.ViewModels;
using PS5NorModifier.App.Views;

namespace PS5NorModifier.App;

public partial class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var window = new MainWindow();
            var vm = new MainWindowViewModel(new DialogService(window));
            window.DataContext = vm;
            window.Closing += (_, _) => vm.Shutdown();
            desktop.MainWindow = window;
        }
        base.OnFrameworkInitializationCompleted();
    }
}
