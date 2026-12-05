using System.Text.Json;

namespace PS5NorModifier.Core.Config;

public sealed class AppSettings
{
    public const string DefaultDatabaseUrl = "https://uartcodes.com/xml.php";

    public string DatabaseUrl { get; set; } = DefaultDatabaseUrl;
    public bool UseOfflineDatabase { get; set; }
    /// <summary>When an online lookup fails, try the offline database.</summary>
    public bool FallBackToOffline { get; set; } = true;
    public int BaudRate { get; set; } = 115200;
    public string? LastPort { get; set; }
    /// <summary>Highest errlog slot read by "Read error codes" (the original tool read 0–10).</summary>
    public int ErrorLogSlots { get; set; } = 10;
    public int UartTimeoutMs { get; set; } = 2000;
    /// <summary>"System", "Light" or "Dark".</summary>
    public string Theme { get; set; } = "System";

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public static AppSettings Load(string? path = null)
    {
        path ??= AppPaths.Settings;
        try
        {
            if (File.Exists(path) && JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path), Options) is { } s)
            {
                // Older builds saved the plain-http address; the site now redirects to https.
                if (string.Equals(s.DatabaseUrl, "http://uartcodes.com/xml.php", StringComparison.OrdinalIgnoreCase))
                    s.DatabaseUrl = DefaultDatabaseUrl;
                return s;
            }
        }
        catch (JsonException) { /* fall back to defaults */ }
        return new AppSettings();
    }

    public void Save(string? path = null) =>
        File.WriteAllText(path ?? AppPaths.Settings, JsonSerializer.Serialize(this, Options));
}
