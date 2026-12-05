using Avalonia;
using Avalonia.Styling;
using CommunityToolkit.Mvvm.ComponentModel;
using PS5NorModifier.App.Services;
using PS5NorModifier.Core.Config;
using PS5NorModifier.Core.Errors;

namespace PS5NorModifier.App.ViewModels;

public sealed partial class MainWindowViewModel : ViewModelBase
{
    private static readonly (string Title, string Subtitle)[] PageInfo =
    [
        ("NOR Editor", "Open a PS5 NOR dump, check it and change its values."),
        ("New from Skeleton", "Build a fresh NOR for a console from a clean skeleton and its own values."),
        ("UART", "Read and clear the console's error log, or send your own commands."),
        ("Error Codes", "Look up what an error code means, online or offline."),
        ("Controller Tools", "Calibrate and test DualShock 4 and DualSense controllers."),
        ("Settings", "Appearance, connection and data folder."),
        ("About", ""),
    ];

    public AppSettings Settings { get; }
    public ProfileRepository Profiles { get; private set; }
    public ErrorDatabase Database { get; }

    public NorEditorViewModel NorEditor { get; }
    public SkeletonViewModel Skeleton { get; }
    public UartViewModel Uart { get; }
    public ErrorDatabaseViewModel ErrorDb { get; }
    public ControllerToolsViewModel ControllerTools { get; }
    public SettingsViewModel SettingsPage { get; }
    public AboutViewModel About { get; }

    [ObservableProperty] private string _status = "Ready";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CurrentPage), nameof(PageTitle), nameof(PageSubtitle))]
    private int _selectedTab;

    public ViewModelBase CurrentPage => SelectedTab switch
    {
        1 => Skeleton,
        2 => Uart,
        3 => ErrorDb,
        4 => ControllerTools,
        5 => SettingsPage,
        6 => About,
        _ => NorEditor,
    };

    public string PageTitle => PageInfo[Math.Clamp(SelectedTab, 0, PageInfo.Length - 1)].Title;
    public string PageSubtitle => PageInfo[Math.Clamp(SelectedTab, 0, PageInfo.Length - 1)].Subtitle;
    public string Version => "v" + (typeof(MainWindowViewModel).Assembly.GetName().Version?.ToString(3) ?? "2.0.0");

    // Theme switcher in the sidebar.
    public bool IsSystemTheme { get => Settings.Theme == "System"; set { if (value) SetTheme("System"); } }
    public bool IsLightTheme { get => Settings.Theme == "Light"; set { if (value) SetTheme("Light"); } }
    public bool IsDarkTheme { get => Settings.Theme == "Dark"; set { if (value) SetTheme("Dark"); } }

    public MainWindowViewModel(IDialogService dialogs)
    {
        Settings = AppSettings.Load();
        ProfileRepository.WriteExamples();
        Profiles = new ProfileRepository();
        Database = new ErrorDatabase(Settings.DatabaseUrl, AppPaths.ErrorDatabase);

        NorEditor = new NorEditorViewModel(this, dialogs);
        Skeleton = new SkeletonViewModel(this, dialogs);
        ErrorDb = new ErrorDatabaseViewModel(this, dialogs);
        Uart = new UartViewModel(this, dialogs);
        ControllerTools = new ControllerToolsViewModel(this, dialogs);
        SettingsPage = new SettingsViewModel(this, dialogs);
        About = new AboutViewModel(dialogs);

        ApplyTheme();
        if (Profiles.LoadErrors.Count > 0)
            Status = "Could not read custom profiles: " + string.Join("; ", Profiles.LoadErrors);
    }

    public void SetTheme(string theme)
    {
        Settings.Theme = theme;
        ApplyTheme();
        SaveSettings();
        OnPropertyChanged(nameof(IsSystemTheme));
        OnPropertyChanged(nameof(IsLightTheme));
        OnPropertyChanged(nameof(IsDarkTheme));
        SettingsPage?.NotifyThemeChanged();
    }

    private void ApplyTheme()
    {
        if (Application.Current is null) return;
        Application.Current.RequestedThemeVariant = Settings.Theme switch
        {
            "Light" => ThemeVariant.Light,
            "Dark" => ThemeVariant.Dark,
            _ => ThemeVariant.Default,
        };
    }

    public void ReloadProfiles()
    {
        Profiles = new ProfileRepository();
        NorEditor.RefreshLayouts();
        Skeleton.RefreshProfiles();
        Status = Profiles.LoadErrors.Count > 0
            ? "Profiles reloaded with errors: " + string.Join("; ", Profiles.LoadErrors)
            : $"Reloaded {Profiles.Layouts.Count} layouts and {Profiles.Skeletons.Count} skeleton profiles.";
    }

    public void SaveSettings()
    {
        try { Settings.Save(); }
        catch (IOException ex) { Status = "Could not save settings: " + ex.Message; }
    }

    public void Shutdown()
    {
        Uart.Shutdown();
        SaveSettings();
    }
}
