using System.Text;

namespace PS5NorModifier.Core.Nor;

/// <summary>
/// An in-memory PS5 NOR dump. Edits change the buffer only; call <see cref="Save"/> to write a file.
/// The original file is never modified unless it is chosen as the save target.
/// </summary>
public sealed class NorFile
{
    private readonly byte[] _data;

    public NorLayout Layout { get; }
    public string? SourcePath { get; private set; }
    public ReadOnlySpan<byte> Data => _data;
    public long Size => _data.Length;

    public NorFile(byte[] data, NorLayout? layout = null, string? sourcePath = null)
    {
        _data = data;
        Layout = layout ?? NorLayout.Standard;
        SourcePath = sourcePath;
    }

    public static NorFile Load(string path, NorLayout? layout = null) => new(File.ReadAllBytes(path), layout, path);

    public NorFile Clone() => new((byte[])_data.Clone(), Layout, SourcePath);

    public NorFile WithLayout(NorLayout layout) => new((byte[])_data.Clone(), layout, SourcePath);

    public void Save(string path)
    {
        // Write to a temporary file first so a failure can't leave a half-written dump behind.
        var tmp = path + ".tmp";
        File.WriteAllBytes(tmp, _data);
        File.Move(tmp, path, overwrite: true);
        SourcePath = path;
    }

    // ---------------------------------------------------------------- reading

    public NorInfo ReadInfo()
    {
        var validation = NorValidator.Validate(this);
        var warnings = new List<string>(validation.Errors.Concat(validation.Warnings));
        if (!Layout.Verified)
            warnings.Add($"The '{Layout.Name}' layout has not been verified against real dumps. Check every value before flashing.");

        var (family, flagEdition) = ReadFlag();
        var model = ReadText(NorLayout.Model);
        ModelNumber.TryParse(model, out var parsed);
        var edition = family == ConsoleFamily.Original ? flagEdition : parsed?.Edition ?? ConsoleEdition.Unknown;

        var info = new NorInfo
        {
            FileSize = Size,
            Family = family,
            Edition = edition,
            ConsoleSerial = ReadText(NorLayout.ConsoleSerial),
            MotherboardSerial = ReadText(NorLayout.MotherboardSerial),
            Model = model,
            WifiMac = ReadText(NorLayout.WifiMac),
            LanMac = ReadText(NorLayout.LanMac),
        };

        if (family == ConsoleFamily.Unknown)
            warnings.Add("The console type flag at 0x1C7010 isn't recognised. This dump may be damaged.");
        if (string.IsNullOrEmpty(info.ConsoleSerial))
            warnings.Add($"There's no console serial at 0x{Layout.Field(NorLayout.ConsoleSerial)?.Offset:X}. {SerialRequiredReason}");
        if (string.IsNullOrEmpty(info.MotherboardSerial))
            warnings.Add($"There's no motherboard serial at 0x{Layout.Field(NorLayout.MotherboardSerial)?.Offset:X}. {SerialRequiredReason}");
        if (string.IsNullOrEmpty(info.Model))
            warnings.Add("There's no model number at the expected offset.");
        if (parsed is not null && family != ConsoleFamily.Unknown && parsed.Family != ConsoleFamily.Unknown && parsed.Family != family)
            warnings.Add($"The model {model} is a {parsed.Family.DisplayName()}, but the flag says {family.DisplayName()}.");
        if (family == ConsoleFamily.Original && parsed is not null && parsed.Edition != ConsoleEdition.Unknown && parsed.Edition != edition)
            warnings.Add($"The model letter {parsed.Letter} means {parsed.Edition.DisplayName()}, but the flag says {edition.DisplayName()}. " +
                         "That's normal if the console was converted on purpose (e.g. to update without a working disc drive).");

        return info with { Warnings = warnings };
    }

    /// <summary>The family (and, on original consoles, the edition) from the flag at the layout's flag offset.</summary>
    public (ConsoleFamily Family, ConsoleEdition Edition) ReadFlag()
    {
        foreach (var off in Layout.EditionFlagOffsets)
        {
            var span = Slice(off, 4);
            foreach (var (flag, family, edition) in ConsoleEditions.Flags)
                if (span.SequenceEqual(flag)) return (family, edition);
        }
        return (ConsoleFamily.Unknown, ConsoleEdition.Unknown);
    }

    public ConsoleEdition ReadEdition() => ReadInfo().Edition;

    public string ReadText(string fieldName)
    {
        var f = Layout.Field(fieldName);
        if (f is null) return "";
        var span = Slice(f.Offset, f.Length);
        return f.Kind switch
        {
            NorFieldKind.Mac => span.Length == 6 ? Hex.ToMac(span) : "",
            NorFieldKind.Raw => Hex.ToHex(span),
            _ => Hex.ToAscii(span),
        };
    }

    public byte[] ReadBytes(long offset, int length) => Slice(offset, length).ToArray();

    private ReadOnlySpan<byte> Slice(long offset, int length)
    {
        if (offset < 0 || offset >= _data.Length) return ReadOnlySpan<byte>.Empty;
        var len = (int)Math.Min(length, _data.Length - offset);
        return _data.AsSpan((int)offset, len);
    }

    // ---------------------------------------------------------------- writing

    /// <summary>Applies <paramref name="edits"/> at the layout's offsets.</summary>
    /// <returns>A human-readable list of the changes made.</returns>
    public IReadOnlyList<string> Apply(NorEdits edits)
    {
        var log = new List<string>();
        if (edits.ConsoleSerial is { } cs && string.IsNullOrWhiteSpace(cs))
            throw new ArgumentException($"The console serial can't be blank. {SerialRequiredReason}");
        if (edits.MotherboardSerial is { } ms && string.IsNullOrWhiteSpace(ms))
            throw new ArgumentException($"The motherboard serial can't be blank. {SerialRequiredReason}");

        var family = ReadFlag().Family;
        var model = edits.Model;
        if (ModelNumber.TryParse(model, out var newModel) && ConsoleEditions.IncompatibilityReason(family, newModel.Family) is { } reason)
            throw new InvalidOperationException($"{newModel.Prefix}{newModel.Series}xx is a {newModel.Family.DisplayName()} model, but this is a {family.DisplayName()} NOR. {reason}");

        if (edits.Edition is { } edition and not ConsoleEdition.Unknown)
        {
            if (family == ConsoleFamily.Original)
            {
                var current = ReadFlag().Edition;
                if (current != edition)
                {
                    SetOriginalEdition(edition);
                    log.Add($"Edition flag: {current.DisplayName()} → {edition.DisplayName()}");
                }
            }
            else if (family is ConsoleFamily.Slim or ConsoleFamily.Pro)
            {
                // The edition only lives in the model letter on these consoles.
                if (model is null && ModelNumber.TryParse(ReadText(NorLayout.Model), out var m) && m.Edition != edition)
                    model = m.WithEdition(edition).ToString();
            }
            else
            {
                throw new InvalidOperationException("The console type flag isn't recognised, so the edition can't be changed safely.");
            }
        }

        ApplyField(NorLayout.Model, "Model", model, log);
        ApplyField(NorLayout.ConsoleSerial, "Console serial", edits.ConsoleSerial, log);
        ApplyField(NorLayout.MotherboardSerial, "Motherboard serial", edits.MotherboardSerial, log);
        ApplyField(NorLayout.WifiMac, "WiFi MAC", edits.WifiMac, log);
        ApplyField(NorLayout.LanMac, "LAN MAC", edits.LanMac, log);
        return log;
    }

    /// <summary>Switches an original console between disc (22 02 01 01) and digital (22 03 01 01).</summary>
    private void SetOriginalEdition(ConsoleEdition edition)
    {
        var flag = edition == ConsoleEdition.Digital ? ConsoleEditions.OriginalDigital : ConsoleEditions.OriginalDisc;
        foreach (var off in Layout.EditionFlagOffsets)
        {
            var span = Slice(off, 4);
            if (span.SequenceEqual(ConsoleEditions.OriginalDisc) || span.SequenceEqual(ConsoleEditions.OriginalDigital))
                WriteAt(off, flag);
        }
    }

    private void ApplyField(string fieldName, string label, string? newValue, List<string> log)
    {
        if (newValue is null) return;
        var f = Layout.Field(fieldName) ?? throw new InvalidOperationException($"Layout '{Layout.Id}' has no {fieldName} field.");
        newValue = newValue.Trim();
        var oldText = ReadText(fieldName);

        if (f.Kind == NorFieldKind.Mac)
        {
            var mac = Hex.ParseMac(newValue);
            if (Hex.ToMac(mac) == oldText && Enumerable.Range(0, f.Count).All(i => Slice(f.Offset + 6 * i, 6).SequenceEqual(Increment(mac, i)))) return;
            for (int i = 0; i < f.Count; i++) WriteAt(f.Offset + 6 * i, Increment(mac, i));
            log.Add($"{label}: {(oldText.Length > 0 ? oldText : "(empty)")} → {Hex.ToMac(mac)}" +
                    (f.Count > 1 ? $" (and the next {f.Count - 1}: {string.Join(", ", Enumerable.Range(1, f.Count - 1).Select(i => Hex.ToMac(Increment(mac, i))))})" : ""));
            return;
        }

        if (string.Equals(oldText, newValue, StringComparison.Ordinal)) return;
        WriteAt(f.Offset, Encode(f, newValue));
        log.Add($"{label}: {(oldText.Length > 0 ? oldText : "(empty)")} → {newValue}");
    }

    /// <summary>Why a NOR must always hold serials, whatever the console.</summary>
    public const string SerialRequiredReason =
        "Every NOR needs one, on disc, digital, Slim and Pro consoles alike: without it the console won't power on, not even a beep.";

    /// <summary>Adds <paramref name="n"/> to a 48-bit MAC address.</summary>
    public static byte[] Increment(byte[] mac, int n)
    {
        ulong v = 0;
        foreach (var b in mac) v = (v << 8) | b;
        v = (v + (ulong)n) & 0xFFFF_FFFF_FFFF;
        var r = new byte[6];
        for (int i = 5; i >= 0; i--) { r[i] = (byte)v; v >>= 8; }
        return r;
    }

    private static byte[] Encode(NorField f, string value)
    {
        switch (f.Kind)
        {
            case NorFieldKind.Raw:
                var raw = Hex.FromHex(value);
                if (raw.Length != f.Length) throw new ArgumentException($"{f.Name} must be exactly {f.Length} bytes.");
                return raw;
            default:
                if (value.Any(c => c < 0x20 || c > 0x7E))
                    throw new ArgumentException($"{f.Name} may only contain printable ASCII characters.");
                var bytes = Encoding.ASCII.GetBytes(value);
                if (bytes.Length > f.Length)
                    throw new ArgumentException($"{f.Name} can be at most {f.Length} characters (got {bytes.Length}).");
                return Pad(f, bytes);
        }
    }

    /// <summary>Lays out a text value: the value, <see cref="NorField.PadByte"/> up to PadTo, then <see cref="NorField.FillByte"/>.</summary>
    private static byte[] Pad(NorField f, byte[] value)
    {
        var buf = new byte[f.Length];
        var padTo = f.PadTo > 0 ? Math.Min(f.PadTo, f.Length) : f.Length;
        for (int i = 0; i < buf.Length; i++)
            buf[i] = i < value.Length ? value[i] : i < padTo ? f.PadByte : f.FillByte;
        return buf;
    }

    /// <summary>Copies a byte range from another dump into this one (used when building from a skeleton).</summary>
    public void CopyRegionFrom(NorFile source, long offset, int length)
    {
        if (offset < 0 || offset + length > Size || offset + length > source.Size)
            throw new ArgumentOutOfRangeException(nameof(offset), $"Region 0x{offset:X}+0x{length:X} is outside one of the files.");
        source.Data.Slice((int)offset, length).CopyTo(_data.AsSpan((int)offset, length));
    }

    private void WriteAt(long offset, ReadOnlySpan<byte> bytes)
    {
        if (offset < 0 || offset + bytes.Length > _data.Length)
            throw new InvalidOperationException($"Offset 0x{offset:X} is outside the file ({Size:N0} bytes). Wrong layout for this dump?");
        bytes.CopyTo(_data.AsSpan((int)offset));
    }
}
