using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PS5NorModifier.App.Services;
using PS5NorModifier.Core.Config;
using PS5NorModifier.Core.Nor;

namespace PS5NorModifier.App.ViewModels;

/// <summary>Build a new NOR from a clean skeleton plus the console's own values.</summary>
/// <summary>A board tile: the profile and whether its skeleton file is present.</summary>
public sealed record ProfileTile(SkeletonProfile Profile, bool HasSkeleton)
{
    public string Name => Profile.Name;
    public string Models => Profile.Models;
    public string Status => HasSkeleton ? "Skeleton ready" : "No skeleton yet";
}

public sealed partial class SkeletonViewModel : ViewModelBase
{
    private readonly MainWindowViewModel _main;
    private readonly IDialogService _dialogs;

    public ObservableCollection<ProfileTile> Tiles { get; } = [];

    [ObservableProperty] private ProfileTile? _selectedTile;
    partial void OnSelectedTileChanged(ProfileTile? value) { if (value is not null) SelectedProfile = value.Profile; }
    public IdentityEditorViewModel Identity { get; } = new();
    public string SkeletonsFolder => AppPaths.SkeletonsFolder;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ProfileModels), nameof(LayoutName), nameof(LayoutWarning), nameof(HasLayoutWarning))]
    private SkeletonProfile? _selectedProfile;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SkeletonFound), nameof(SkeletonStatus), nameof(SkeletonFileName), nameof(SkeletonInfo), nameof(SkeletonDescription), nameof(IsBundled))]
    private string _skeletonPath = "";

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasDonor))] private string? _donorPath;
    [ObservableProperty] private string _donorSummary = "";
    [ObservableProperty] private bool _copyTransplantRegions = true;
    [ObservableProperty] private string _log = "";

    public bool HasDonor => DonorPath is not null;
    public bool SkeletonFound => File.Exists(SkeletonPath);
    /// <summary>The skeleton's own values (model format, console family).</summary>
    public NorInfo? SkeletonInfo { get; private set; }

    partial void OnSkeletonPathChanging(string value) =>
        SkeletonInfo = File.Exists(value) && NorValidator.ValidateFile(value).IsValid ? NorFile.Load(value).ReadInfo() : null;
    public bool IsBundled => SelectedProfile is not null && SkeletonLibrary.IsBundled(SelectedProfile.SkeletonFile)
                             && string.Equals(Path.GetDirectoryName(SkeletonPath), AppPaths.SkeletonsFolder, StringComparison.Ordinal);
    public string SkeletonDescription => SkeletonInfo is { } i ? $"{i.Family.DisplayName()} · {i.Model}" + (IsBundled ? " · built in" : "") : "";
    public string SkeletonFileName => Path.GetFileName(SkeletonPath);
    public string SkeletonStatus => !SkeletonFound ? "Not added yet" :
        NorValidator.ValidateFile(SkeletonPath) is { IsValid: true } ? "Ready" : "Not a valid PS5 NOR";

    public string ProfileModels => SelectedProfile?.Models ?? "";
    private NorLayout CurrentLayout => _main.Profiles.Layout(SelectedProfile?.LayoutId ?? NorLayout.Standard.Id);
    public string LayoutName => CurrentLayout.Name;
    public bool HasLayoutWarning => !CurrentLayout.Verified;
    public string LayoutWarning => CurrentLayout.Verified ? "" : CurrentLayout.Notes ?? "The offsets for this board are not verified yet.";

    public SkeletonViewModel(MainWindowViewModel main, IDialogService dialogs)
    {
        _main = main;
        _dialogs = dialogs;
        Identity.Load(null, tracksChanges: false);
        Identity.TemplateModel = () => SkeletonInfo?.Model;
        RefreshProfiles();
    }

    public void RefreshProfiles()
    {
        var keep = SelectedProfile?.Id;
        Tiles.Clear();
        foreach (var p in _main.Profiles.Skeletons)
            Tiles.Add(new ProfileTile(p, File.Exists(ProfileRepository.ResolveSkeletonPath(p))));
        SelectedTile = Tiles.FirstOrDefault(t => t.Profile.Id == keep) ?? Tiles.FirstOrDefault();
    }

    partial void OnSelectedProfileChanged(SkeletonProfile? value)
    {
        if (value is null) return;
        SkeletonPath = ProfileRepository.ResolveSkeletonPath(value);
        if (DonorPath is null) ResetValues();
    }

    [RelayCommand]
    private async Task ChooseSkeleton()
    {
        var path = await _dialogs.OpenFileAsync("Choose skeleton NOR", AppPaths.SkeletonsFolder);
        if (path is null || !await CheckValid(path, "skeleton") || !await CheckSkeletonFamily(path)) return;
        SkeletonPath = path;
        if (DonorPath is null) ResetValues();
    }

    /// <summary>Copies a skeleton into the skeletons folder under the name the selected profile expects.</summary>
    [RelayCommand]
    private async Task ImportSkeleton()
    {
        if (SelectedProfile is null) return;
        var path = await _dialogs.OpenFileAsync($"Add {SelectedProfile.Name} skeleton");
        if (path is null || !await CheckValid(path, "skeleton") || !await CheckSkeletonFamily(path)) return;
        var target = ProfileRepository.ResolveSkeletonPath(SelectedProfile);
        if (File.Exists(target) && !await _dialogs.ConfirmAsync("Replace skeleton?", $"Replace the existing {Path.GetFileName(target)}?"))
            return;
        try
        {
            File.Copy(path, target, overwrite: true);
            _main.Status = $"Added {SelectedProfile.Name} skeleton.";
            RefreshProfiles();
            SkeletonPath = "";
            SkeletonPath = target;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            await _dialogs.ShowAsync("Could not add skeleton", ex.Message);
        }
    }

    [RelayCommand]
    private void OpenSkeletonsFolder() => _dialogs.OpenFolder(AppPaths.SkeletonsFolder);

    [RelayCommand]
    private async Task ChooseDonor()
    {
        var path = await _dialogs.OpenFileAsync("Choose the console's old NOR dump");
        if (path is null || SelectedProfile is null || !await CheckValid(path, "old dump")) return;
        try
        {
            var info = NorFile.Load(path, CurrentLayout).ReadInfo();
            if (ConsoleEditions.IncompatibilityReason(SkeletonInfo?.Family ?? SelectedProfile.Family, info.Family) is { } reason)
            {
                var board = _main.Profiles.Skeletons.FirstOrDefault(p => p.Family == info.Family);
                await _dialogs.ShowAsync("Wrong board",
                    $"That dump is from a {info.Family.DisplayName()}, but {SelectedProfile.Name} is selected.{Environment.NewLine}{Environment.NewLine}{reason}" +
                    (board is null ? "" : $"{Environment.NewLine}{Environment.NewLine}Choose the {board.Name} board instead."));
                return;
            }
            DonorPath = path;
            DonorSummary = $"{Path.GetFileName(path)} · {info.Model} · {info.ConsoleSerial}";
            Identity.Load(info, tracksChanges: false, family: SkeletonInfo?.Family ?? info.Family);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            await _dialogs.ShowAsync("Could not open file", ex.Message);
        }
    }

    [RelayCommand]
    private void ClearDonor()
    {
        DonorPath = null;
        DonorSummary = "";
        ResetValues();
    }

    private void ResetValues()
    {
        Identity.Load(null, tracksChanges: false, family: SkeletonInfo?.Family ?? ConsoleFamily.Original);
        if (SelectedProfile is not null) Identity.Edition = SelectedProfile.DefaultEdition;
    }

    /// <summary>A skeleton must be the same family as the selected board (a Slim board needs a Slim NOR, and so on).</summary>
    private async Task<bool> CheckSkeletonFamily(string path)
    {
        if (SelectedProfile is not { Family: not ConsoleFamily.Unknown } profile) return true;
        ConsoleFamily family;
        try { family = NorFile.Load(path, CurrentLayout).ReadFlag().Family; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { await _dialogs.ShowAsync("Could not open file", ex.Message); return false; }
        if (family == ConsoleFamily.Unknown || family == profile.Family) return true;
        await _dialogs.ShowAsync("Wrong skeleton",
            $"That file is a {family.DisplayName()} NOR, but {profile.Name} needs a {profile.Family.DisplayName()} NOR.");
        return false;
    }

    private async Task<bool> CheckValid(string path, string what)
    {
        var check = NorValidator.ValidateFile(path, CurrentLayout);
        if (check.IsValid) return true;
        await _dialogs.ShowAsync("Not a PS5 NOR file",
            $"That {what} can't be used:{Environment.NewLine}{Environment.NewLine}{string.Join(Environment.NewLine, check.Errors.Select(e => "• " + e))}");
        return false;
    }

    [RelayCommand]
    private async Task Build()
    {
        if (SelectedProfile is null) return;
        if (!SkeletonFound)
        {
            await _dialogs.ShowAsync("Skeleton missing",
                $"There's no skeleton for {SelectedProfile.Name} yet. Click \"Add skeleton…\" and choose your clean {SelectedProfile.Name} .bin.");
            return;
        }
        if (Identity.HasErrors)
        {
            await _dialogs.ShowAsync("Check the values", "Some values are not valid. Fix the fields marked in red first.");
            return;
        }

        SkeletonBuildResult result;
        try
        {
            result = SkeletonBuilder.Build(new SkeletonBuildRequest
            {
                Profile = SelectedProfile,
                Layout = CurrentLayout,
                SkeletonPath = SkeletonPath,
                Donor = DonorPath is null ? null : NorFile.Load(DonorPath, CurrentLayout),
                CopyTransplantRegions = CopyTransplantRegions,
                Manual = Identity.ToEdits(),
            });
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or InvalidOperationException or UnauthorizedAccessException)
        {
            Log = "Build failed: " + ex.Message;
            await _dialogs.ShowAsync("Build failed", ex.Message);
            return;
        }

        var serial = Identity.ConsoleSerial.Value.Trim();
        var name = serial.Length == 0 ? $"{SelectedProfile.Id}_new.bin" : $"{serial}_{SelectedProfile.Id}.bin";
        var target = await _dialogs.SaveFileAsync("Save new NOR", name);
        if (target is null) { Log = "Cancelled."; return; }
        if (!target.EndsWith(".bin", StringComparison.OrdinalIgnoreCase)) target += ".bin";

        try { result.Nor.Save(target); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            await _dialogs.ShowAsync("Could not save", ex.Message);
            return;
        }

        var lines = new List<string>(result.Log) { $"Saved {target}" };
        if (result.Warnings.Count > 0) { lines.Add(""); lines.AddRange(result.Warnings.Select(w => "⚠ " + w)); }
        Log = string.Join(Environment.NewLine, lines);
        _main.Status = $"Created {target}";

        if (await _dialogs.ConfirmAsync("NOR created", $"Saved to {target}.{Environment.NewLine}{Environment.NewLine}Open it in the NOR Editor to check it?"))
        {
            _main.SelectedTab = 0;
            await _main.NorEditor.LoadAsync(target);
        }
    }
}
