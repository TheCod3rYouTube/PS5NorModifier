using System.Text.Json;
using System.Text.Json.Serialization;

namespace PS5NorModifier.Core.Nor;

public enum NorFieldKind
{
    /// <summary>Printable ASCII, padded with <see cref="NorField.PadByte"/>.</summary>
    Ascii,
    /// <summary>6-byte MAC address.</summary>
    Mac,
    /// <summary>Raw bytes, shown as hex.</summary>
    Raw,
}

/// <summary>One value stored at a fixed offset in the NOR.</summary>
public sealed record NorField
{
    public required string Name { get; init; }
    [JsonConverter(typeof(HexLongConverter))]
    public required long Offset { get; init; }
    public required int Length { get; init; }
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public NorFieldKind Kind { get; init; } = NorFieldKind.Ascii;
    /// <summary>Byte written after a shorter value, up to <see cref="PadTo"/>.</summary>
    public byte PadByte { get; init; } = 0x00;
    /// <summary>
    /// How far <see cref="PadByte"/> padding goes; bytes after that get <see cref="FillByte"/>. 0 means the whole
    /// field. Example: a console serial is padded with 00 up to 16 bytes, and its 17th byte is FF when unused.
    /// </summary>
    public int PadTo { get; init; }
    public byte FillByte { get; init; } = 0xFF;
    /// <summary>
    /// For MAC fields: how many consecutive addresses are stored back to back, each one higher than the last.
    /// 0x1C73C0 holds three (X, X+1, X+2) on every dump checked; writing the field rewrites all of them.
    /// </summary>
    public int Count { get; init; } = 1;
}

/// <summary>
/// Where each value lives in a NOR dump. Layouts are data, so new boards (Slim, Pro) can be added through
/// <c>layouts.json</c> without changing code.
/// </summary>
public sealed record NorLayout
{
    public const string ConsoleSerial = "ConsoleSerial";
    public const string MotherboardSerial = "MotherboardSerial";
    public const string Model = "Model";
    public const string WifiMac = "WifiMac";
    public const string LanMac = "LanMac";

    public required string Id { get; init; }
    public required string Name { get; init; }
    /// <summary>ASCII text every dump starts with. Empty to skip the check.</summary>
    public string Header { get; init; } = NorValidator.SonyHeader;
    /// <summary>Expected dump size in bytes; 0 if unknown.</summary>
    [JsonConverter(typeof(HexLongConverter))]
    public long ExpectedSize { get; init; }
    /// <summary>True when the offsets have been checked against real dumps of this board.</summary>
    public bool Verified { get; init; }
    public string? Notes { get; init; }
    /// <summary>Offsets of the 4-byte family / edition flag.</summary>
    [JsonPropertyName("editionFlagOffsets")]
    public List<string> EditionFlagOffsetsHex { get; init; } = [];
    public List<NorField> Fields { get; init; } = [];

    [JsonIgnore]
    public IEnumerable<long> EditionFlagOffsets => EditionFlagOffsetsHex.Select(HexLongConverter.Parse);

    public NorField? Field(string name) => Fields.FirstOrDefault(f => f.Name == name);

    /// <summary>
    /// The layout shared by every PS5 board: offsets checked against 14 dumps (CFI-10xx, 11xx, 12xx, 20xx, 21xx and
    /// 70xx). Every value is stored once.
    /// </summary>
    public static NorLayout Standard { get; } = new()
    {
        Id = "ps5-standard",
        Name = "PS5 (all boards)",
        ExpectedSize = 0x200000,
        Verified = true,
        Notes = "Checked against dumps of CFI-10xx, 11xx, 12xx, 20xx, 21xx and 70xx boards.",
        EditionFlagOffsetsHex = ["0x1C7010"],
        Fields =
        [
            new() { Name = MotherboardSerial, Offset = 0x1C7200, Length = 16 },
            // Short serials are padded with 00 to 16 bytes; byte 17 is FF unless the serial is 17 characters long.
            new() { Name = ConsoleSerial, Offset = 0x1C7210, Length = 17, PadTo = 16 },
            // "CFI-1015A 01Y" or "CFI-2016 B01Y", padded with 00. The 10 bytes before it (0x1C7226) are FF.
            new() { Name = Model, Offset = 0x1C7230, Length = 32 },
            new() { Name = WifiMac, Offset = 0x1C73C0, Length = 6, Kind = NorFieldKind.Mac, Count = 3 },
            new() { Name = LanMac, Offset = 0x1C4020, Length = 6, Kind = NorFieldKind.Mac },
        ],
    };

    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Converters = { new JsonStringEnumConverter() },
    };
}

/// <summary>Reads and writes offsets as "0x1C7200" strings so the JSON stays readable, and accepts plain numbers too.</summary>
public sealed class HexLongConverter : JsonConverter<long>
{
    public static long Parse(string s)
    {
        s = s.Trim();
        return s.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
            ? Convert.ToInt64(s[2..], 16)
            : long.Parse(s, System.Globalization.CultureInfo.InvariantCulture);
    }

    public override long Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        reader.TokenType == JsonTokenType.Number ? reader.GetInt64() : Parse(reader.GetString() ?? "0");

    public override void Write(Utf8JsonWriter writer, long value, JsonSerializerOptions options) =>
        writer.WriteStringValue($"0x{value:X}");
}
