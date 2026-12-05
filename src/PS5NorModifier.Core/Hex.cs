using System.Globalization;
using System.Text;

namespace PS5NorModifier.Core;

/// <summary>Small helpers for converting between bytes, hex strings and printable text.</summary>
public static class Hex
{
    public static string ToHex(ReadOnlySpan<byte> bytes) => Convert.ToHexString(bytes);

    public static byte[] FromHex(string hex)
    {
        hex = hex.Replace("0x", "", StringComparison.OrdinalIgnoreCase)
                 .Replace(" ", "").Replace("-", "").Replace(":", "").Replace(",", "");
        if (hex.Length % 2 != 0)
            throw new ArgumentException($"Hex string has an odd number of digits: {hex}");
        return Convert.FromHexString(hex);
    }

    /// <summary>Reads ASCII text, stopping at padding (0x00 or 0xFF).</summary>
    public static string ToAscii(ReadOnlySpan<byte> bytes)
    {
        var sb = new StringBuilder(bytes.Length);
        foreach (var b in bytes)
        {
            if (b == 0x00 || b == 0xFF) break;
            sb.Append(b is >= 0x20 and < 0x7F ? (char)b : '?');
        }
        return sb.ToString();
    }

    /// <summary>Formats bytes as a MAC address: AA:BB:CC:DD:EE:FF.</summary>
    public static string ToMac(ReadOnlySpan<byte> bytes) =>
        string.Join(":", bytes.ToArray().Select(b => b.ToString("X2", CultureInfo.InvariantCulture)));

    /// <summary>Parses a MAC address written with ':' or '-' separators, or none.</summary>
    public static byte[] ParseMac(string mac)
    {
        var bytes = FromHex(mac.Trim());
        if (bytes.Length != 6)
            throw new ArgumentException($"A MAC address must be 6 bytes, got {bytes.Length}: {mac}");
        return bytes;
    }

    /// <summary>Returns every offset at which <paramref name="pattern"/> occurs.</summary>
    public static IEnumerable<int> FindAll(byte[] source, ReadOnlyMemory<byte> pattern)
    {
        if (pattern.Length == 0) yield break;
        int start = 0;
        while (start <= source.Length - pattern.Length)
        {
            int idx = source.AsSpan(start).IndexOf(pattern.Span);
            if (idx < 0) yield break;
            yield return start + idx;
            start += idx + 1;
        }
    }
}
