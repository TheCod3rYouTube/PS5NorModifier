using System.Text;

namespace PS5NorModifier.Core.Nor;

public sealed record NorValidation(bool IsValid, IReadOnlyList<string> Errors, IReadOnlyList<string> Warnings)
{
    public string Summary => IsValid ? "Valid PS5 NOR" : string.Join(Environment.NewLine, Errors);
}

/// <summary>Checks that a file really is a PS5 NOR dump before the app reads or writes it.</summary>
public static class NorValidator
{
    /// <summary>Every PS5 NOR starts with this text at offset 0.</summary>
    public const string SonyHeader = "SONY COMPUTER ENTERTAINMENT INC";

    public static NorValidation ValidateFile(string path, NorLayout? layout = null)
    {
        layout ??= NorLayout.Standard;
        var errors = new List<string>();
        if (!string.Equals(Path.GetExtension(path), ".bin", StringComparison.OrdinalIgnoreCase))
            errors.Add($"{Path.GetFileName(path)} is not a .bin file.");
        if (!File.Exists(path))
            return new(false, [.. errors, $"{path} does not exist."], []);

        var size = new FileInfo(path).Length;
        // Read only what's needed so a huge wrong file isn't loaded into memory.
        var head = new byte[Math.Max(64, layout.Header.Length)];
        int read;
        using (var fs = File.OpenRead(path)) read = fs.ReadAtLeast(head, head.Length, throwOnEndOfStream: false);

        var result = Validate(head.AsSpan(0, read), size, layout);
        return result with { IsValid = result.IsValid && errors.Count == 0, Errors = [.. errors, .. result.Errors] };
    }

    public static NorValidation Validate(ReadOnlySpan<byte> data, long size, NorLayout layout)
    {
        var errors = new List<string>();
        var warnings = new List<string>();

        if (!string.IsNullOrEmpty(layout.Header))
        {
            var expected = Encoding.ASCII.GetBytes(layout.Header);
            if (data.Length < expected.Length || !data[..expected.Length].SequenceEqual(expected))
            {
                var found = Hex.ToAscii(data[..Math.Min(data.Length, expected.Length)]);
                errors.Add($"Not a PS5 NOR: it should start with \"{layout.Header}\"" +
                           (found.Length > 0 ? $" but starts with \"{found}\"." : ". The start of the file is blank or unreadable."));
            }
        }

        if (layout.ExpectedSize > 0 && size != layout.ExpectedSize)
        {
            var msg = $"File is {size:N0} bytes; a PS5 NOR is {layout.ExpectedSize:N0} bytes (2 MB).";
            // Anything far from 2 MB can't be a NOR dump; a slightly different size may just be a bad read.
            if (size < layout.ExpectedSize / 2 || size > layout.ExpectedSize * 4) errors.Add(msg); else warnings.Add(msg);
        }

        return new(errors.Count == 0, errors, warnings);
    }

    public static NorValidation Validate(NorFile nor) => Validate(nor.Data, nor.Size, nor.Layout);
}
