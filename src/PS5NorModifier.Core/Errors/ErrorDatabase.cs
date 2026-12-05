using System.Net;
using System.Net.Http.Headers;
using System.Reflection;
using System.Xml;
using System.Xml.Linq;

namespace PS5NorModifier.Core.Errors;

public enum ErrorLookupSource { Offline, Online, NotFound, Failed }

public sealed record ErrorDescription(string Code, string Description, ErrorLookupSource Source, string? MatchedCode = null)
{
    public bool Found => Source is ErrorLookupSource.Offline or ErrorLookupSource.Online;
    /// <summary>True when the description belongs to a related code (same prefix) rather than this exact code.</summary>
    public bool IsPartialMatch => MatchedCode is not null && !string.Equals(MatchedCode, Code, StringComparison.OrdinalIgnoreCase);

    public override string ToString() => Found
        ? $"Error code: {Code}{(IsPartialMatch ? $" (closest match {MatchedCode})" : "")}{Environment.NewLine}Description: {Description}"
        : $"Error code: {Code}{Environment.NewLine}{Description}";
}

/// <summary>The server answered, but not with an error database. The message says what came back.</summary>
public sealed class ErrorDatabaseException(string message) : Exception(message);

/// <summary>
/// The uartcodes.com error database. The XML looks like
/// &lt;errorCodes&gt;&lt;errorCode&gt;&lt;ErrorCode&gt;80C00140&lt;/ErrorCode&gt;&lt;Description&gt;…&lt;/Description&gt;&lt;/errorCode&gt;…&lt;/errorCodes&gt;.
/// </summary>
public sealed class ErrorDatabase
{
    private readonly HttpClient _http;
    private Dictionary<string, string> _offline = new(StringComparer.OrdinalIgnoreCase);

    public string DatabaseUrl { get; set; }
    public string OfflinePath { get; }
    public int OfflineCount => _offline.Count;
    public DateTime? OfflineUpdated => File.Exists(OfflinePath) ? File.GetLastWriteTime(OfflinePath) : null;

    public ErrorDatabase(string databaseUrl, string offlinePath, HttpClient? http = null)
    {
        DatabaseUrl = databaseUrl;
        OfflinePath = offlinePath;
        _http = http ?? CreateHttpClient();
        LoadOffline();
    }

    /// <summary>Loads the offline file into memory. Returns false if there is none or it can't be read.</summary>
    public bool LoadOffline()
    {
        if (!File.Exists(OfflinePath)) { _offline = new(StringComparer.OrdinalIgnoreCase); return false; }
        try
        {
            _offline = Parse(File.ReadAllText(OfflinePath));
            return true;
        }
        catch (XmlException)
        {
            _offline = new(StringComparer.OrdinalIgnoreCase);
            return false;
        }
    }

    /// <summary>
    /// An HttpClient that identifies itself. Many hosts and firewalls (Cloudflare, ModSecurity, some Laravel
    /// middleware) reject requests with no User-Agent, which is what a bare HttpClient sends.
    /// </summary>
    public static HttpClient CreateHttpClient()
    {
        var handler = new HttpClientHandler { AutomaticDecompression = DecompressionMethods.All, AllowAutoRedirect = true };
        var http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(15) };
        var version = Assembly.GetEntryAssembly()?.GetName().Version?.ToString(3) ?? "2.0.0";
        http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("PS5NorModifier", version));
        http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/xml"));
        http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("text/xml"));
        http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("*/*", 0.1));
        return http;
    }

    /// <summary>Strips what browsers forgive but XML parsers don't: a byte-order mark or blank lines before &lt;?xml.</summary>
    public static string Clean(string xml) => xml.TrimStart('\uFEFF', '\u200B', ' ', '\t', '\r', '\n');

    public static Dictionary<string, string> Parse(string xml)
    {
        var doc = XDocument.Parse(Clean(xml));
        if (doc.Root?.Name.LocalName != "errorCodes")
            throw new XmlException("Not an error database: the root element must be <errorCodes>.");
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var node in doc.Root.Elements("errorCode"))
        {
            var code = node.Element("ErrorCode")?.Value.Trim();
            var desc = node.Element("Description")?.Value.Trim() ?? "";
            if (!string.IsNullOrEmpty(code)) map[code] = desc;
        }
        return map;
    }

    /// <summary>Downloads the whole database and replaces the offline copy. Returns the number of codes.</summary>
    public async Task<int> DownloadAsync(CancellationToken ct = default)
    {
        var xml = Clean(await FetchAsync(DatabaseUrl, ct).ConfigureAwait(false));
        var parsed = Parse(xml); // validate before overwriting anything
        var tmp = OfflinePath + ".tmp";
        await File.WriteAllTextAsync(tmp, xml, ct).ConfigureAwait(false);
        File.Move(tmp, OfflinePath, overwrite: true);
        _offline = parsed;
        return parsed.Count;
    }

    public ErrorDescription LookupOffline(string code)
    {
        code = code.Trim().ToUpperInvariant();
        if (_offline.Count == 0)
            return new(code, "No offline database. Download it from the Error Database tab.", ErrorLookupSource.Failed);
        if (_offline.TryGetValue(code, out var desc))
            return new(code, desc, ErrorLookupSource.Offline, code);

        if (ClosestCode(_offline, code) is { } best)
            return new(code, _offline[best], ErrorLookupSource.Offline, best);

        return new(code, "No description found in the offline database.", ErrorLookupSource.NotFound);
    }

    /// <summary>
    /// No exact entry: the entry sharing the longest prefix (at least 6 of 8 hex digits), since related faults share
    /// their leading digits.
    /// </summary>
    private static string? ClosestCode(Dictionary<string, string> map, string code) => map.Keys
        .Select(k => (Key: k, Len: CommonPrefix(k, code)))
        .Where(x => x.Len >= Math.Min(6, code.Length) && x.Key.Length == code.Length)
        .OrderByDescending(x => x.Len)
        .Select(x => x.Key)
        .FirstOrDefault();

    /// <summary>
    /// Downloads a URL as text. A failed status, or a web page where XML was expected, becomes an
    /// <see cref="ErrorDatabaseException"/> that says what the server sent, so a blocked request is easy to spot.
    /// </summary>
    private async Task<string> FetchAsync(string url, CancellationToken ct)
    {
        using var response = await _http.GetAsync(url, ct).ConfigureAwait(false);
        var body = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        var cloudflare = response.Headers.Contains("cf-mitigated") ||
                         body.Contains("challenge-platform", StringComparison.OrdinalIgnoreCase) ||
                         body.Contains("Just a moment...", StringComparison.Ordinal) ||
                         body.Contains("Attention Required! | Cloudflare", StringComparison.Ordinal);
        const string cloudflareHint = " It looks like Cloudflare bot protection: browsers pass its check, apps can't. " +
                                      "Add a WAF rule that skips bot checks for /xml.php.";

        if (!response.IsSuccessStatusCode)
            throw new ErrorDatabaseException(
                $"The server answered {(int)response.StatusCode} {response.ReasonPhrase} for {response.RequestMessage?.RequestUri ?? new Uri(url)}." +
                (cloudflare ? cloudflareHint : response.StatusCode == HttpStatusCode.Forbidden ? " The server or its firewall is refusing requests from apps." : ""));

        var start = Clean(body);
        if (start.StartsWith("<!DOCTYPE html", StringComparison.OrdinalIgnoreCase) || start.StartsWith("<html", StringComparison.OrdinalIgnoreCase))
            throw new ErrorDatabaseException(
                $"The server sent a web page instead of XML (from {response.RequestMessage?.RequestUri ?? new Uri(url)})." +
                (cloudflare ? cloudflareHint : " Check that the URL returns the raw XML."));
        return body;
    }

    /// <summary>Fetches the database once and describes what came back, for the "Test connection" button.</summary>
    public async Task<string> TestConnectionAsync(CancellationToken ct = default)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var xml = await FetchAsync(DatabaseUrl, ct).ConfigureAwait(false);
        var map = Parse(xml);
        return $"Connected in {watch.ElapsedMilliseconds} ms. The database at {DatabaseUrl} has {map.Count:N0} codes.";
    }

    public async Task<ErrorDescription> LookupOnlineAsync(string code, CancellationToken ct = default)
    {
        code = code.Trim().ToUpperInvariant();
        try
        {
            var sep = DatabaseUrl.Contains('?') ? '&' : '?';
            var xml = await FetchAsync($"{DatabaseUrl}{sep}errorCode={Uri.EscapeDataString(code)}", ct).ConfigureAwait(false);
            var map = Parse(xml);
            if (map.TryGetValue(code, out var desc)) return new(code, desc, ErrorLookupSource.Online, code);
            // The server may send several (or all) codes; use the closest one rather than whatever comes first.
            if (ClosestCode(map, code) is { } best) return new(code, map[best], ErrorLookupSource.Online, best);
            if (map.Count == 1)
            {
                var (k, v) = map.First();
                return new(code, v, ErrorLookupSource.Online, k);
            }
            return new(code, "No description found in the online database.", ErrorLookupSource.NotFound);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or XmlException or ErrorDatabaseException)
        {
            var reason = ex is TaskCanceledException ? "the server didn't answer in time." :
                         ex is XmlException x ? $"the reply isn't valid XML ({x.Message})." : ex.Message;
            return new(code, $"Online lookup failed: {reason}", ErrorLookupSource.Failed);
        }
    }

    /// <summary>Looks a code up the way the settings say: offline only, or online with an optional offline fallback.</summary>
    public async Task<ErrorDescription> LookupAsync(string code, bool useOffline, bool fallBackToOffline, CancellationToken ct = default)
    {
        if (useOffline) return LookupOffline(code);
        var online = await LookupOnlineAsync(code, ct).ConfigureAwait(false);
        if (online.Source == ErrorLookupSource.Failed && fallBackToOffline && _offline.Count > 0)
        {
            var offline = LookupOffline(code);
            if (offline.Found) return offline;
        }
        return online;
    }

    public IEnumerable<KeyValuePair<string, string>> Search(string text) =>
        _offline.Where(kv => kv.Key.Contains(text, StringComparison.OrdinalIgnoreCase) ||
                             kv.Value.Contains(text, StringComparison.OrdinalIgnoreCase))
                .OrderBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase);

    private static int CommonPrefix(string a, string b)
    {
        int n = Math.Min(a.Length, b.Length), i = 0;
        while (i < n && char.ToUpperInvariant(a[i]) == char.ToUpperInvariant(b[i])) i++;
        return i;
    }
}
