namespace PS5NorModifier.Core.Nor;

/// <summary>Everything the app shows about a loaded dump.</summary>
public sealed record NorInfo
{
    public long FileSize { get; init; }
    public ConsoleFamily Family { get; init; }
    /// <summary>From the flag on original consoles; from the model letter on Slim and Pro.</summary>
    public ConsoleEdition Edition { get; init; }
    public string ConsoleSerial { get; init; } = "";
    public string MotherboardSerial { get; init; } = "";
    public string Model { get; init; } = "";
    /// <summary>The region from the model number. Pro region codes (e.g. 19, 21) aren't known yet, so they're ignored.</summary>
    public string Region => Family == ConsoleFamily.Pro ? "Not used on Pro" : Regions.FromModel(Model);
    public string WifiMac { get; init; } = "";
    public string LanMac { get; init; } = "";
    public IReadOnlyList<string> Warnings { get; init; } = [];
}

/// <summary>
/// The values to write into a dump. A null property leaves that value unchanged. On Slim and Pro, Edition changes the
/// model letter (the only place the edition is stored) unless Model is also given.
/// </summary>
public sealed record NorEdits
{
    public ConsoleEdition? Edition { get; init; }
    public string? ConsoleSerial { get; init; }
    public string? MotherboardSerial { get; init; }
    public string? Model { get; init; }
    public string? WifiMac { get; init; }
    public string? LanMac { get; init; }
}
