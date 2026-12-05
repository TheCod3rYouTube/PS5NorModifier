using System.Collections.ObjectModel;
using System.Text.RegularExpressions;
using CommunityToolkit.Mvvm.ComponentModel;
using PS5NorModifier.Core.Nor;

namespace PS5NorModifier.App.ViewModels;

/// <summary>
/// The values that identify a console: edition, region, model, serials and MAC addresses. Edition and region are
/// kept in step with the model number (A = disc, B = digital; the two digits after the series are the region).
/// </summary>
public sealed partial class IdentityEditorViewModel : ViewModelBase
{
    private bool _syncing;
    private ConsoleEdition? _originalEdition;

    /// <summary>The known regions, plus the current model's code if it isn't in the list (e.g. 19 or 21 on a Pro).</summary>
    public ObservableCollection<Region> Regions { get; } = new(Core.Nor.Regions.All);

    public TextFieldViewModel Model { get; }
    public TextFieldViewModel ConsoleSerial { get; } = new("Console serial", "e.g. F10801XW412036744", 17, ValidateSerial(17))
        { RequiredMessage = "A serial is required: without one the console won't power on." };
    public TextFieldViewModel MotherboardSerial { get; } = new("Motherboard serial", "e.g. AB001B01234546A0", 16, ValidateSerial(16))
        { RequiredMessage = "A serial is required: without one the console won't power on." };
    public TextFieldViewModel WifiMac { get; } = new("WiFi MAC", "AA:BB:CC:DD:EE:FF", 17, ValidateMac,
        "Stored with the next two addresses (+1, +2); all three are written.");
    public TextFieldViewModel LanMac { get; } = new("LAN MAC", "AA:BB:CC:DD:EE:FF", 17, ValidateMac);

    public IReadOnlyList<TextFieldViewModel> TextFields { get; }
    public ObservableCollection<string> Changes { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDisc), nameof(IsDigital), nameof(EditionChanged), nameof(EditionOriginalText))]
    private ConsoleEdition _edition = ConsoleEdition.Disc;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(RegionChanged))] private Region? _region;
    [ObservableProperty] private string? _originalRegionCode;

    [ObservableProperty] private bool _hasErrors;
    [ObservableProperty] private bool _hasChanges;
    [ObservableProperty] private string _modelWarning = "";
    [ObservableProperty] private string _discDriveNote = "";

    /// <summary>When false (building from a skeleton) there is no original, so nothing is marked as changed.</summary>
    [ObservableProperty] private bool _tracksChanges = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsOriginal), nameof(EditionHelp), nameof(UsesRegion))]
    private ConsoleFamily _family = ConsoleFamily.Original;

    /// <summary>Original consoles only: also switch the model letter (A/B) when the edition changes.</summary>
    [ObservableProperty] private bool _changeModelLetter = true;

    public bool IsOriginal => Family == ConsoleFamily.Original;
    /// <summary>Pro region codes (19, 21, ...) aren't known, and the region doesn't matter to the console, so Pro hides it.</summary>
    public bool UsesRegion => Family != ConsoleFamily.Pro;
    public string EditionHelp => Family switch
    {
        ConsoleFamily.Slim or ConsoleFamily.Pro => $"On a {Family.DisplayName()} the edition is stored only in the model letter (A = disc, B = digital).",
        _ => "Stored in the flag at 0x1C7010.",
    };

    public event Action? Changed;

    /// <summary>A model to start from when none is entered yet (the skeleton's own model). Null to disable.</summary>
    public Func<string?>? TemplateModel { get; set; }

    public IdentityEditorViewModel()
    {
        Model = new("Model", "CFI-1015A 01Y", 32, ValidateModel);
        TextFields = [ConsoleSerial, MotherboardSerial, WifiMac, LanMac];
        foreach (var f in TextFields.Append(Model)) f.Changed += OnFieldChanged;
        Model.Changed += OnModelTextChanged;
    }

    public bool IsDisc { get => Edition == ConsoleEdition.Disc; set { if (value) Edition = ConsoleEdition.Disc; } }
    public bool IsDigital { get => Edition == ConsoleEdition.Digital; set { if (value) Edition = ConsoleEdition.Digital; } }
    public bool EditionChanged => TracksChanges && _originalEdition is not null && Edition != _originalEdition;
    public string EditionOriginalText => $"Was: {_originalEdition?.DisplayName() ?? "unknown"}";
    public bool RegionChanged => UsesRegion && TracksChanges && OriginalRegionCode is not null && Region?.Code != OriginalRegionCode;

    /// <summary>Loads the values of a dump (or clears everything when <paramref name="info"/> is null).</summary>
    public void Load(NorInfo? info, bool tracksChanges = true, ConsoleFamily? family = null)
    {
        _syncing = true;
        TracksChanges = tracksChanges;
        // Editing a dump: the serials must stay filled in. Building from a skeleton: empty keeps the skeleton's or old dump's serial.
        ConsoleSerial.Required = MotherboardSerial.Required = tracksChanges;
        Family = family ?? info?.Family ?? ConsoleFamily.Original;
        _originalEdition = info?.Edition;
        Edition = info?.Edition is ConsoleEdition.Digital ? ConsoleEdition.Digital : ConsoleEdition.Disc;
        ChangeModelLetter = !(info?.Family == ConsoleFamily.Original && ModelNumber.TryParse(info.Model, out var lm) && lm.Edition != info.Edition);
        string? Orig(string? v) => tracksChanges ? v ?? "" : null;
        Model.Reset(Orig(info?.Model));
        ConsoleSerial.Reset(Orig(info?.ConsoleSerial));
        MotherboardSerial.Reset(Orig(info?.MotherboardSerial));
        WifiMac.Reset(Orig(info?.WifiMac));
        LanMac.Reset(Orig(info?.LanMac));
        if (!tracksChanges && info is not null)
        {
            Model.Value = info.Model;
            ConsoleSerial.Value = info.ConsoleSerial;
            MotherboardSerial.Value = info.MotherboardSerial;
            WifiMac.Value = info.WifiMac;
            LanMac.Value = info.LanMac;
        }
        OriginalRegionCode = tracksChanges && ModelNumber.TryParse(info?.Model, out var m) ? m.RegionCode : null;
        SelectRegionFromModel();
        _syncing = false;
        OnPropertyChanged(nameof(EditionChanged));
        OnPropertyChanged(nameof(EditionOriginalText));
        OnPropertyChanged(nameof(RegionChanged));
        Recalculate();
    }

    public void Revert()
    {
        _syncing = true;
        Edition = _originalEdition is ConsoleEdition.Digital ? ConsoleEdition.Digital : ConsoleEdition.Disc;
        foreach (var f in TextFields.Append(Model)) f.Revert();
        SelectRegionFromModel();
        _syncing = false;
        Recalculate();
    }

    partial void OnEditionChanged(ConsoleEdition value)
    {
        if (_syncing) return;
        // Slim / Pro keep the edition only in the letter, so it always follows.
        if (ChangeModelLetter || !IsOriginal)
        {
            if (ModelNumber.TryParse(Model.Value, out var m)) SetModel(m.WithEdition(value).ToString());
            else BuildModelFromParts();
        }
        Recalculate();
    }

    partial void OnFamilyChanged(ConsoleFamily value)
    {
        Model.Revalidate();
        SelectRegionFromModel();
    }

    partial void OnRegionChanged(Region? value)
    {
        if (_syncing || value is null || !UsesRegion) return;
        if (ModelNumber.TryParse(Model.Value, out var m))
            SetModel((m with { RegionCode = value.Code }).ToString());
        else BuildModelFromParts();
        Recalculate();
    }

    private void OnModelTextChanged()
    {
        if (_syncing) return;
        _syncing = true;
        SelectRegionFromModel();
        // On Slim / Pro the letter is the edition.
        if (!IsOriginal && ModelNumber.TryParse(Model.Value, out var m) && m.Edition != ConsoleEdition.Unknown) Edition = m.Edition;
        _syncing = false;
    }

    private void SelectRegionFromModel()
    {
        if (!UsesRegion || !ModelNumber.TryParse(Model.Value, out var m)) { Region = null; return; }
        var r = Core.Nor.Regions.ByCodeOrUnknown(m.RegionCode);
        if (!Regions.Contains(r)) Regions.Add(r);
        Region = r;
    }

    /// <summary>
    /// With no model entered yet, starts from the skeleton's model and applies the chosen region and edition, so the
    /// format matches the board (e.g. "CFI-1103B 01Y" or "CFI-2003 B01Y").
    /// </summary>
    private void BuildModelFromParts()
    {
        if (Model.Value.Trim().Length > 0 || !ModelNumber.TryParse(TemplateModel?.Invoke(), out var template)) return;
        var m = template.WithEdition(Edition);
        if (Region is not null && UsesRegion) m = m with { RegionCode = Region.Code };
        SetModel(m.ToString());
        SelectRegionFromModel();
    }

    private void SetModel(string model)
    {
        _syncing = true;
        Model.Value = model;
        _syncing = false;
    }

    private void OnFieldChanged() => Recalculate();

    private void Recalculate()
    {
        Changes.Clear();
        if (TracksChanges)
        {
            if (EditionChanged) Changes.Add($"Edition: {_originalEdition?.DisplayName()} → {Edition.DisplayName()}");
            foreach (var f in TextFields.Prepend(Model).Where(f => f.IsChanged))
                Changes.Add($"{f.Label}: {(string.IsNullOrEmpty(f.Original) ? "(empty)" : f.Original)} → {(f.Value.Trim() is { Length: > 0 } v ? v : "(empty)")}");
        }
        HasChanges = Changes.Count > 0;
        HasErrors = TextFields.Append(Model).Any(f => f.HasError);
        var userTouched = !TracksChanges || EditionChanged || Model.IsChanged;
        ModelWarning = userTouched && IsOriginal && ModelNumber.TryParse(Model.Value, out var m) && m.Edition != ConsoleEdition.Unknown && m.Edition != Edition
            ? $"The model letter {m.Letter} means {m.Edition.DisplayName()}, but the edition flag will say {Edition.DisplayName()}. That's fine if you're converting on purpose."
            : "";

        var discOriginal = IsOriginal && Edition == ConsoleEdition.Disc;
        ConsoleSerial.Help = (discOriginal
            ? "Use this console's own serials: the disc drive only works with the serials it matches."
            : "Doesn't have to be this console's own on digital, Slim and Pro, but a serial must be present or the console won't power on.")
            + (TracksChanges ? "" : " Leave empty to keep the old dump's (or the skeleton's) serial.");
        var serialsTouched = ConsoleSerial.IsChanged || MotherboardSerial.IsChanged;
        DiscDriveNote = IsOriginal && (!TracksChanges || EditionChanged || (discOriginal && serialsTouched))
            ? SkeletonBuilder.DiscDriveNote(Edition)
            : "";
        OnPropertyChanged(nameof(EditionChanged));
        OnPropertyChanged(nameof(RegionChanged));
        Changed?.Invoke();
    }

    /// <summary>The values to write. Empty boxes are left out so the file keeps its value.</summary>
    public NorEdits ToEdits()
    {
        static string? V(TextFieldViewModel f) => string.IsNullOrWhiteSpace(f.Value) ? null : f.Value.Trim();
        return new NorEdits
        {
            Edition = TracksChanges && !EditionChanged ? null : Edition,
            Model = V(Model),
            ConsoleSerial = V(ConsoleSerial),
            MotherboardSerial = V(MotherboardSerial),
            WifiMac = V(WifiMac),
            LanMac = V(LanMac),
        };
    }

    // ------------------------------------------------------------ validation

    private string? ValidateModel(string v)
    {
        if (v.Length > 32) return "At most 32 characters.";
        if (v.Any(c => c < 0x20 || c > 0x7E)) return "Only plain letters, numbers and spaces.";
        if (!ModelNumber.TryParse(v, out var m)) return "Expected a model like CFI-1015A 01Y or CFI-2016 B01Y.";
        return m.Family != ConsoleFamily.Unknown && ConsoleEditions.IncompatibilityReason(Family, m.Family) is not null
            ? $"{m.Prefix}{m.Series}xx is a {m.Family.DisplayName()} model, but this is a {Family.DisplayName()} NOR. A Slim needs a Slim NOR and a Pro needs a Pro NOR."
            : null;
    }

    private static Func<string, string?> ValidateSerial(int max) => v =>
        v.Length > max ? $"At most {max} characters (this is {v.Length})." :
        !Regex.IsMatch(v, "^[A-Za-z0-9]+$") ? "Only letters and numbers." : null;

    private static string? ValidateMac(string v) =>
        Regex.IsMatch(v, "^([0-9A-Fa-f]{2}[:-]?){5}[0-9A-Fa-f]{2}$") ? null : "Expected 6 hex bytes, e.g. BC:33:29:F2:49:4E.";
}
