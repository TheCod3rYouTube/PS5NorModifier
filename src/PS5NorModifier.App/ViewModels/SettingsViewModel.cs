using CommunityToolkit.Mvvm.Input;
using PS5NorModifier.App.Services;
using PS5NorModifier.Core.Config;

namespace PS5NorModifier.App.ViewModels;

public sealed partial class SettingsViewModel(MainWindowViewModel main, IDialogService dialogs) : ViewModelBase
{
    public string DataFolder => AppPaths.Root;

    public bool IsSystemTheme { get => main.IsSystemTheme; set => main.IsSystemTheme = value; }
    public bool IsLightTheme { get => main.IsLightTheme; set => main.IsLightTheme = value; }
    public bool IsDarkTheme { get => main.IsDarkTheme; set => main.IsDarkTheme = value; }

    public void NotifyThemeChanged()
    {
        OnPropertyChanged(nameof(IsSystemTheme));
        OnPropertyChanged(nameof(IsLightTheme));
        OnPropertyChanged(nameof(IsDarkTheme));
    }

    public int ErrorLogSlots
    {
        get => main.Settings.ErrorLogSlots;
        set { main.Settings.ErrorLogSlots = Math.Clamp(value, 0, 255); OnPropertyChanged(); main.SaveSettings(); }
    }

    public int UartTimeoutMs
    {
        get => main.Settings.UartTimeoutMs;
        set { main.Settings.UartTimeoutMs = Math.Clamp(value, 200, 30000); OnPropertyChanged(); main.SaveSettings(); }
    }

    [RelayCommand]
    private void OpenDataFolder() => dialogs.OpenFolder(AppPaths.Root);

    [RelayCommand]
    private void ReloadProfiles() => main.ReloadProfiles();
}
