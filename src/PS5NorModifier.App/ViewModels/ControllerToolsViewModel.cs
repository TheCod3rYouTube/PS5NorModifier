using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PS5NorModifier.App.Services;

namespace PS5NorModifier.App.ViewModels;

/// <summary>Opens DualShock Tools (dualshock-tools.github.io), a WebHID controller calibration site, in a browser.</summary>
public sealed partial class ControllerToolsViewModel : ViewModelBase
{
    public const string SiteUrl = "https://dualshock-tools.github.io/";
    public const string SourceUrl = "https://github.com/dualshock-tools/dualshock-tools.github.io";

    /// <summary>
    /// Lets the logged-in user open Sony controllers (vendor 054c) over hidraw, which browsers need for WebHID on Linux.
    /// </summary>
    public const string UdevRule = "KERNEL==\"hidraw*\", ATTRS{idVendor}==\"054c\", MODE=\"0660\", TAG+=\"uaccess\"";
    public const string UdevCommand =
        "echo '" + UdevRule + "' | sudo tee /etc/udev/rules.d/70-sony-controllers.rules && sudo udevadm control --reload-rules && sudo udevadm trigger";

    private readonly MainWindowViewModel _main;
    private readonly IDialogService _dialogs;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasBrowsers), nameof(NoBrowsers))]
    private IReadOnlyList<InstalledBrowser> _browsers = [];

    public bool HasBrowsers => Browsers.Count > 0;
    public bool NoBrowsers => Browsers.Count == 0;
    public bool IsLinux => OperatingSystem.IsLinux();
    public string UdevCommandText => UdevCommand;

    public ControllerToolsViewModel(MainWindowViewModel main, IDialogService dialogs)
    {
        _main = main;
        _dialogs = dialogs;
        Refresh();
    }

    [RelayCommand]
    private void Refresh() => Browsers = BrowserLauncher.FindWebHidBrowsers();

    [RelayCommand]
    private void OpenDefault()
    {
        _dialogs.OpenUrl(SiteUrl);
        _main.Status = "Opened DualShock Tools in your default browser.";
    }

    [RelayCommand]
    private async Task OpenIn(InstalledBrowser browser)
    {
        try
        {
            BrowserLauncher.Open(browser, SiteUrl);
            _main.Status = $"Opened DualShock Tools in {browser.Name}.";
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException or InvalidOperationException)
        {
            await _dialogs.ShowAsync("Could not open browser", $"{browser.Name} could not be started.{Environment.NewLine}{Environment.NewLine}{ex.Message}");
        }
    }

    [RelayCommand]
    private void OpenSource() => _dialogs.OpenUrl(SourceUrl);

    [RelayCommand]
    private async Task CopyUdev()
    {
        await _dialogs.CopyToClipboardAsync(UdevCommand);
        _main.Status = "Copied the udev command. Paste it into a terminal.";
    }
}
