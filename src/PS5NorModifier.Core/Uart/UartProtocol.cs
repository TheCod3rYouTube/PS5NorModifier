using System.Globalization;
using System.Text.RegularExpressions;

namespace PS5NorModifier.Core.Uart;

public enum UartStatus { None, Ok, Ng }

/// <summary>One line received from the console.</summary>
public sealed record UartLine(string Raw)
{
    /// <summary>The line without a trailing ":XX" checksum.</summary>
    public string Text => UartProtocol.StripChecksum(Raw);

    public UartStatus Status =>
        Text.StartsWith("OK", StringComparison.OrdinalIgnoreCase) ? UartStatus.Ok :
        Text.StartsWith("NG", StringComparison.OrdinalIgnoreCase) ? UartStatus.Ng : UartStatus.None;

    public string[] Parts => Text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
}

/// <summary>The lines a command produced.</summary>
public sealed record UartResponse(string Command, string Sent, IReadOnlyList<UartLine> Lines, bool TimedOut)
{
    public UartLine? StatusLine => Lines.LastOrDefault(l => l.Status != UartStatus.None);
    public UartStatus Status => StatusLine?.Status ?? UartStatus.None;
    public bool IsOk => Status == UartStatus.Ok;
}

/// <summary>An entry read with "errlog N".</summary>
public sealed record ErrorLogEntry(int Slot, string Code, string RawLine);

/// <summary>The PS5 syscon UART text protocol: every command ends in ":XX", the sum of its characters mod 256.</summary>
public static partial class UartProtocol
{
    public static string Checksum(string command)
    {
        int sum = 0;
        foreach (char c in command) sum += c;
        return (sum & 0xFF).ToString("X2", CultureInfo.InvariantCulture);
    }

    public static string WithChecksum(string command) => $"{command}:{Checksum(command)}";

    [GeneratedRegex(@":[0-9A-Fa-f]{2}\s*$")]
    private static partial Regex TrailingChecksum();

    public static string StripChecksum(string line) => TrailingChecksum().Replace(line.Trim(), "");

    /// <summary>True for the console's echo of what we sent.</summary>
    public static bool IsEcho(string line, string command, string sent) =>
        string.Equals(line.Trim(), sent, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(line.Trim(), command, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Pulls the error code out of an "errlog N" reply, e.g. "OK 00000000 80C00140 ..." → "80C00140".
    /// Returns null for NG replies, empty slots and lines that don't look like an entry.
    /// </summary>
    public static string? ParseErrorCode(UartLine line)
    {
        if (line.Status != UartStatus.Ok) return null;
        var parts = line.Parts;
        if (parts.Length < 3) return null;
        var code = parts[2];
        if (!IsHex(code)) return null;
        if (code.All(c => c == 'F' || c == 'f') || code.All(c => c == '0')) return null; // empty slot
        return code.ToUpperInvariant();
    }

    private static bool IsHex(string s) => s.Length > 0 && s.All(Uri.IsHexDigit);
}
