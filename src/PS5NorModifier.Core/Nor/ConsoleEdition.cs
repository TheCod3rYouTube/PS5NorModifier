namespace PS5NorModifier.Core.Nor;

/// <summary>Disc or digital.</summary>
public enum ConsoleEdition
{
    Unknown,
    Disc,
    Digital,
}

/// <summary>The console family, identified by the 4-byte flag at 0x1C7010.</summary>
public enum ConsoleFamily
{
    Unknown,
    /// <summary>Launch-style console, CFI-10xx / 11xx / 12xx. The flag also says disc or digital.</summary>
    Original,
    /// <summary>CFI-20xx / 21xx. Same flag for disc and digital; the edition is only the model letter.</summary>
    Slim,
    /// <summary>CFI-70xx. The edition is only the model letter.</summary>
    Pro,
}

public static class ConsoleEditions
{
    public static readonly byte[] OriginalDisc = [0x22, 0x02, 0x01, 0x01];
    public static readonly byte[] OriginalDigital = [0x22, 0x03, 0x01, 0x01];
    public static readonly byte[] Slim = [0x22, 0x01, 0x01, 0x01];
    public static readonly byte[] Pro = [0xA2, 0x01, 0x01, 0x01];

    /// <summary>Every known flag value, checked against 14 dumps covering all five board types.</summary>
    public static readonly IReadOnlyList<(byte[] Flag, ConsoleFamily Family, ConsoleEdition Edition)> Flags =
    [
        (OriginalDisc, ConsoleFamily.Original, ConsoleEdition.Disc),
        (OriginalDigital, ConsoleFamily.Original, ConsoleEdition.Digital),
        (Slim, ConsoleFamily.Slim, ConsoleEdition.Unknown),
        (Pro, ConsoleFamily.Pro, ConsoleEdition.Unknown),
    ];

    public static string DisplayName(this ConsoleEdition e) => e switch
    {
        ConsoleEdition.Disc => "Disc Edition",
        ConsoleEdition.Digital => "Digital Edition",
        _ => "Unknown",
    };

    public static string DisplayName(this ConsoleFamily f) => f switch
    {
        ConsoleFamily.Original => "PS5 (original)",
        ConsoleFamily.Slim => "PS5 Slim",
        ConsoleFamily.Pro => "PS5 Pro",
        _ => "Unknown",
    };

    /// <summary>
    /// Which NORs a console can run: any original NOR (10xx, 11xx, 12xx) works on any original board, but a Slim
    /// needs a Slim NOR and a Pro needs a Pro NOR. Returns why they don't fit, or null if they do (or either is unknown).
    /// </summary>
    public static string? IncompatibilityReason(ConsoleFamily nor, ConsoleFamily console)
    {
        if (nor == ConsoleFamily.Unknown || console == ConsoleFamily.Unknown || nor == console) return null;
        return $"A {console.DisplayName()} needs a {console.DisplayName()} NOR, so a {nor.DisplayName()} NOR won't work on it. " +
               "Original NORs (10xx, 11xx and 12xx) work on each other's boards, but a Slim needs a Slim NOR and a Pro needs a Pro NOR.";
    }

    /// <summary>Family from a model series: 10–12 = original, 20–21 = Slim, 70 = Pro.</summary>
    public static ConsoleFamily FamilyFromSeries(string series) => series switch
    {
        "10" or "11" or "12" => ConsoleFamily.Original,
        "20" or "21" => ConsoleFamily.Slim,
        "70" => ConsoleFamily.Pro,
        _ => ConsoleFamily.Unknown,
    };
}

/// <summary>A sales region and the two-digit code used for it in model numbers (CFI-10<b>15</b>A).</summary>
public sealed record Region(string Code, string Name)
{
    public string Display => $"{Code} – {Name}";
    public override string ToString() => Display;
}

public static class Regions
{
    public static readonly IReadOnlyList<Region> All =
    [
        new("00", "Japan"),
        new("01", "US, Canada (North America)"),
        new("02", "Australia / New Zealand (Oceania)"),
        new("03", "United Kingdom / Ireland"),
        new("04", "Europe / Middle East / Africa"),
        new("05", "South Korea"),
        new("06", "Southeast Asia / Hong Kong"),
        new("07", "Taiwan"),
        new("08", "Russia, Ukraine, India, Central Asia"),
        new("09", "Mainland China"),
        new("11", "Mexico, Central America, South America"),
        new("14", "Mexico, Central America, South America"),
        new("15", "US, Canada (North America)"),
        new("16", "Europe / Middle East / Africa"),
        new("18", "Singapore, Korea, Asia"),
    ];

    public static Region? ByCode(string? code) => All.FirstOrDefault(r => r.Code == code);

    /// <summary>The known region, or a placeholder for codes not in the list yet (e.g. 19 and 21 on Pro models).</summary>
    public static Region ByCodeOrUnknown(string code) => ByCode(code) ?? new Region(code, "Unknown region");

    public static string FromModel(string? model) =>
        ModelNumber.TryParse(model, out var m) ? ByCodeOrUnknown(m.RegionCode).Name : "Unknown region";

    /// <summary>Model numbers offered in the editor (from the original application).</summary>
    public static readonly IReadOnlyList<string> KnownModels =
    [
        "CFI-1000A", "CFI-1000A01", "CFI-1000B", "CFI-1002A", "CFI-1008A", "CFI-1014A", "CFI-1015A", "CFI-1015B",
        "CFI-1016A", "CFI-1018A", "CFI-1100A01", "CFI-1102A", "CFI-1108A", "CFI-1109A", "CFI-1114A", "CFI-1115A",
        "CFI-1116A", "CFI-1118A", "CFI-1208A", "CFI-1215A", "CFI-1216A", "DFI-T1000AA", "DFI-D1000AA",
    ];
}

/// <summary>
/// A model number. Original consoles write it as "CFI-1015A 01Y" and Slim / Pro as "CFI-2016 B01Y": series (10, 11,
/// 12, 20, 21, 70), region code (15), edition letter (A = disc, B = digital) and the rest, which is kept as-is.
/// </summary>
public sealed partial record ModelNumber(string Prefix, string Series, string RegionCode, string Space, string Letter, string Suffix)
{
    [System.Text.RegularExpressions.GeneratedRegex(@"^(?<p>[A-Z]FI-)(?<s>\d{2})(?<r>\d{2})(?<sp> ?)(?<l>[A-Z])(?<x>.*)$", System.Text.RegularExpressions.RegexOptions.IgnoreCase)]
    private static partial System.Text.RegularExpressions.Regex Pattern();

    public static bool TryParse(string? text, out ModelNumber model)
    {
        model = null!;
        var m = Pattern().Match(text?.Trim() ?? "");
        if (!m.Success) return false;
        model = new(m.Groups["p"].Value.ToUpperInvariant(), m.Groups["s"].Value, m.Groups["r"].Value,
                    m.Groups["sp"].Value, m.Groups["l"].Value.ToUpperInvariant(), m.Groups["x"].Value);
        return true;
    }

    public ConsoleEdition Edition => Letter switch { "A" => ConsoleEdition.Disc, "B" => ConsoleEdition.Digital, _ => ConsoleEdition.Unknown };
    public ConsoleFamily Family => ConsoleEditions.FamilyFromSeries(Series);

    public ModelNumber WithEdition(ConsoleEdition e) => e switch
    {
        ConsoleEdition.Disc => this with { Letter = "A" },
        ConsoleEdition.Digital => this with { Letter = "B" },
        _ => this,
    };

    public override string ToString() => $"{Prefix}{Series}{RegionCode}{Space}{Letter}{Suffix}";
}
