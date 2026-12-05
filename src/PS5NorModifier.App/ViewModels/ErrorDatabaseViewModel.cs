using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PS5NorModifier.App.Services;
using PS5NorModifier.Core.Config;
using PS5NorModifier.Core.Errors;

namespace PS5NorModifier.App.ViewModels;

public sealed record DbEntry(string Code, string Description);

/// <summary>Manage the error-code database and look codes up by hand.</summary>
public sealed partial class ErrorDatabaseViewModel : ViewModelBase
{
    private readonly MainWindowViewModel _main;
    private readonly IDialogService _dialogs;

    public ObservableCollection<DbEntry> Results { get; } = [];

    [ObservableProperty] private string _lookupCode = "";
    [ObservableProperty] private string _lookupResult = "";
    [ObservableProperty] private string _searchText = "";
    [ObservableProperty] [NotifyCanExecuteChangedFor(nameof(DownloadCommand), nameof(LookupCommand), nameof(TestConnectionCommand))] private bool _isBusy;
    [ObservableProperty] private string _databaseStatus = "";

    public string DatabasePath => AppPaths.ErrorDatabase;

    public string DatabaseUrl
    {
        get => _main.Settings.DatabaseUrl;
        set
        {
            _main.Settings.DatabaseUrl = string.IsNullOrWhiteSpace(value) ? AppSettings.DefaultDatabaseUrl : value.Trim();
            _main.Database.DatabaseUrl = _main.Settings.DatabaseUrl;
            OnPropertyChanged();
            _main.SaveSettings();
        }
    }

    public bool UseOffline
    {
        get => _main.Settings.UseOfflineDatabase;
        set { _main.Settings.UseOfflineDatabase = value; OnPropertyChanged(); _main.SaveSettings(); }
    }

    public bool FallBackToOffline
    {
        get => _main.Settings.FallBackToOffline;
        set { _main.Settings.FallBackToOffline = value; OnPropertyChanged(); _main.SaveSettings(); }
    }

    public ErrorDatabaseViewModel(MainWindowViewModel main, IDialogService dialogs)
    {
        _main = main;
        _dialogs = dialogs;
        UpdateStatus();
    }

    private void UpdateStatus()
    {
        var db = _main.Database;
        DatabaseStatus = db.OfflineCount > 0
            ? $"Offline database: {db.OfflineCount:N0} codes, updated {db.OfflineUpdated:g}"
            : "No offline database yet. Download it to look codes up without internet.";
        Search();
    }

    private bool NotBusy() => !IsBusy;

    [RelayCommand(CanExecute = nameof(NotBusy))]
    private async Task TestConnection()
    {
        IsBusy = true;
        _main.Status = "Testing connection…";
        try
        {
            var report = await _main.Database.TestConnectionAsync();
            _main.Status = "Connection OK.";
            await _dialogs.ShowAsync("Connection OK", report);
        }
        catch (Exception ex)
        {
            _main.Status = "Connection failed.";
            var reason = ex is TaskCanceledException ? "The server didn't answer in time." : ex.Message;
            await _dialogs.ShowAsync("Connection failed", $"Could not read the database from {DatabaseUrl}.{Environment.NewLine}{Environment.NewLine}{reason}");
        }
        finally { IsBusy = false; }
    }

    [RelayCommand(CanExecute = nameof(NotBusy))]
    private async Task Download()
    {
        if (_main.Database.OfflineCount > 0 &&
            !await _dialogs.ConfirmAsync("Replace offline database?", "This replaces your current offline database with the latest version. Continue?"))
            return;
        IsBusy = true;
        _main.Status = "Downloading error database…";
        try
        {
            var count = await _main.Database.DownloadAsync();
            _main.Status = $"Offline database updated: {count:N0} codes.";
            UpdateStatus();
        }
        catch (Exception ex)
        {
            _main.Status = "Download failed.";
            await _dialogs.ShowAsync("Download failed", $"Could not download the database from {DatabaseUrl}.{Environment.NewLine}{Environment.NewLine}{ex.Message}");
        }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private async Task ImportFile()
    {
        var path = await _dialogs.OpenFileAsync("Import error database (XML)");
        if (path is null) return;
        try
        {
            var count = ErrorDatabase.Parse(await File.ReadAllTextAsync(path)).Count;
            File.Copy(path, AppPaths.ErrorDatabase, overwrite: true);
            _main.Database.LoadOffline();
            UpdateStatus();
            _main.Status = $"Imported {count:N0} codes.";
        }
        catch (Exception ex)
        {
            await _dialogs.ShowAsync("Import failed", ex.Message);
        }
    }

    [RelayCommand(CanExecute = nameof(NotBusy))]
    private async Task Lookup()
    {
        var code = LookupCode.Trim();
        if (code.Length == 0) return;
        IsBusy = true;
        try
        {
            var d = await _main.Database.LookupAsync(code, UseOffline, FallBackToOffline);
            LookupResult = d.ToString() + Environment.NewLine + $"Source: {d.Source}";
        }
        finally { IsBusy = false; }
    }

    partial void OnSearchTextChanged(string value) => Search();

    private void Search()
    {
        Results.Clear();
        var q = SearchText.Trim();
        foreach (var kv in (q.Length == 0 ? _main.Database.Search("") : _main.Database.Search(q)).Take(500))
            Results.Add(new DbEntry(kv.Key, kv.Value));
    }
}
