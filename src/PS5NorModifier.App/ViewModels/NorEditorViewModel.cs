using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PS5NorModifier.App.Services;
using PS5NorModifier.Core;
using PS5NorModifier.Core.Nor;

namespace PS5NorModifier.App.ViewModels;

/// <summary>Open a dump, change its values and save a modified copy.</summary>
public sealed partial class NorEditorViewModel : ViewModelBase
{
    private readonly MainWindowViewModel _main;
    private readonly IDialogService _dialogs;
    private NorFile? _nor;

    public IdentityEditorViewModel Identity { get; } = new();
    public ObservableCollection<NorLayout> Layouts { get; } = [];
    public ObservableCollection<string> Warnings { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasFile), nameof(FileName), nameof(FolderName))]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand), nameof(CloseCommand), nameof(CopyInfoCommand))]
    private string? _filePath;

    [ObservableProperty] private NorInfo? _info;
    [ObservableProperty] private NorLayout? _selectedLayout;
    [ObservableProperty] private string _validityText = "";
    [ObservableProperty] private bool _isValid;
    [ObservableProperty] private string _familyText = "";
    [ObservableProperty] private string _flagText = "";

    public bool HasFile => FilePath is not null;
    public string FileName => Path.GetFileName(FilePath ?? "");
    public string FolderName => Path.GetDirectoryName(FilePath ?? "") ?? "";
    public bool HasWarnings => Warnings.Count > 0;

    public NorEditorViewModel(MainWindowViewModel main, IDialogService dialogs)
    {
        _main = main;
        _dialogs = dialogs;
        Identity.Changed += () => SaveCommand.NotifyCanExecuteChanged();
        RefreshLayouts();
    }

    public void RefreshLayouts()
    {
        var keep = SelectedLayout?.Id;
        Layouts.Clear();
        foreach (var l in _main.Profiles.Layouts) Layouts.Add(l);
        SelectedLayout = Layouts.FirstOrDefault(l => l.Id == keep) ?? Layouts.FirstOrDefault();
    }

    partial void OnSelectedLayoutChanged(NorLayout? value)
    {
        if (_nor is not null && value is not null)
        {
            _nor = _nor.WithLayout(value);
            Refresh();
        }
    }

    [RelayCommand]
    private async Task Open()
    {
        var path = await _dialogs.OpenFileAsync("Open PS5 NOR dump");
        if (path is not null) await LoadAsync(path);
    }

    /// <summary>Checks the file is a real PS5 NOR, then loads it. Returns false if it was rejected.</summary>
    public async Task<bool> LoadAsync(string path)
    {
        try
        {
            var check = NorValidator.ValidateFile(path, SelectedLayout);
            if (!check.IsValid)
            {
                await _dialogs.ShowAsync("Not a PS5 NOR file",
                    $"{Path.GetFileName(path)} can't be opened:{Environment.NewLine}{Environment.NewLine}" +
                    string.Join(Environment.NewLine, check.Errors.Select(e => "• " + e)));
                _main.Status = $"Rejected {Path.GetFileName(path)}: not a valid PS5 NOR.";
                return false;
            }
            _nor = NorFile.Load(path, SelectedLayout);
            FilePath = path;
            Refresh();
            _main.Status = $"Opened {path}";
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            await _dialogs.ShowAsync("Could not open file", ex.Message);
            return false;
        }
    }

    private void Refresh()
    {
        if (_nor is null) return;
        var info = _nor.ReadInfo();
        Info = info;
        Warnings.Clear();
        foreach (var w in info.Warnings) Warnings.Add(w);
        OnPropertyChanged(nameof(HasWarnings));
        var check = NorValidator.Validate(_nor);
        IsValid = check.IsValid;
        ValidityText = check.IsValid ? "Valid PS5 NOR" : "Invalid";
        FamilyText = $"{info.Family.DisplayName()} · {info.Edition.DisplayName()}";
        var flag = _nor.Layout.EditionFlagOffsets.FirstOrDefault();
        FlagText = $"{Hex.ToHex(_nor.ReadBytes(flag, 4))} at 0x{flag:X}";
        Identity.Load(info);
        SaveCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand(CanExecute = nameof(HasFile))]
    private async Task Close()
    {
        if (Identity.HasChanges && !await _dialogs.ConfirmAsync("Discard changes?", "You have unsaved changes. Close the file anyway?"))
            return;
        _nor = null;
        FilePath = null;
        Info = null;
        Warnings.Clear();
        OnPropertyChanged(nameof(HasWarnings));
        Identity.Load(null);
    }

    [RelayCommand]
    private void Revert() => Identity.Revert();

    private bool CanSave() => HasFile && Identity.HasChanges && !Identity.HasErrors;

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task Save()
    {
        if (_nor is null) return;

        var copy = _nor.Clone();
        IReadOnlyList<string> changes;
        try
        {
            changes = copy.Apply(Identity.ToEdits());
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            await _dialogs.ShowAsync("Can't apply changes", ex.Message);
            return;
        }

        if (changes.Count == 0)
        {
            await _dialogs.ShowAsync("Nothing to save", "No values were changed.");
            return;
        }

        var target = await _dialogs.SaveFileAsync("Save modified NOR", Path.GetFileNameWithoutExtension(FilePath) + "_modified.bin");
        if (target is null) return;
        if (!target.EndsWith(".bin", StringComparison.OrdinalIgnoreCase)) target += ".bin";

        if (string.Equals(Path.GetFullPath(target), Path.GetFullPath(FilePath!), StringComparison.OrdinalIgnoreCase) &&
            !await _dialogs.ConfirmAsync("Overwrite original?", "This replaces your original dump. Keep a backup of it before flashing anything. Continue?"))
            return;

        try { copy.Save(target); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            await _dialogs.ShowAsync("Could not save", ex.Message);
            return;
        }

        _main.Status = $"Saved {target}";
        await LoadAsync(target);
        await _dialogs.ShowAsync("NOR saved",
            $"Saved to {target}{Environment.NewLine}{Environment.NewLine}{string.Join(Environment.NewLine, changes.Select(c => "• " + c.Trim()))}" +
            $"{Environment.NewLine}{Environment.NewLine}The saved file is now open so you can check it before flashing.");
    }

    [RelayCommand(CanExecute = nameof(HasFile))]
    private async Task CopyInfo()
    {
        if (Info is null) return;
        var text = string.Join(Environment.NewLine,
            $"File: {FilePath}", $"Size: {Info.FileSize:N0} bytes", $"Console: {Info.Family.DisplayName()}", $"Edition: {Info.Edition.DisplayName()}",
            $"Model: {Info.Model} ({Info.Region})", $"Console serial: {Info.ConsoleSerial}",
            $"Motherboard serial: {Info.MotherboardSerial}", $"WiFi MAC: {Info.WifiMac}", $"LAN MAC: {Info.LanMac}");
        await _dialogs.CopyToClipboardAsync(text);
        _main.Status = "Copied NOR details to the clipboard.";
    }
}
