using System.Net;
using PS5NorModifier.Core.Errors;

namespace PS5NorModifier.Core.Tests;

internal sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
{
    public List<Uri> Requests { get; } = [];
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        Requests.Add(request.RequestUri!);
        return Task.FromResult(respond(request));
    }
}

public class ErrorDatabaseTests : IDisposable
{
    private const string Xml = """
        <?xml version="1.0"?>
        <errorCodes>
          <errorCode><ErrorCode>80C00140</ErrorCode><Description>SSD error</Description></errorCode>
          <errorCode><ErrorCode>80810001</ErrorCode><Description>APU error</Description></errorCode>
        </errorCodes>
        """;

    private readonly string _path = Path.Combine(Path.GetTempPath(), $"errdb-{Guid.NewGuid():N}.xml");

    public void Dispose() => File.Delete(_path);

    private static HttpClient Http(StubHandler h) => new(h);

    [Fact]
    public async Task DownloadsAndLooksUpOffline()
    {
        var h = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Xml) });
        var db = new ErrorDatabase("http://example.test/xml.php", _path, Http(h));
        Assert.Equal(2, await db.DownloadAsync());
        Assert.True(File.Exists(_path));

        var fresh = new ErrorDatabase("http://example.test/xml.php", _path, Http(h));
        var r = fresh.LookupOffline("80c00140");
        Assert.True(r.Found);
        Assert.Equal("SSD error", r.Description);
        Assert.False(r.IsPartialMatch);
    }

    [Fact]
    public void FallsBackToClosestPrefix()
    {
        File.WriteAllText(_path, Xml);
        var db = new ErrorDatabase("http://x", _path);
        var r = db.LookupOffline("80C00141");
        Assert.True(r.Found);
        Assert.True(r.IsPartialMatch);
        Assert.Equal("80C00140", r.MatchedCode);

        Assert.False(db.LookupOffline("12345678").Found);
    }

    [Fact]
    public async Task OnlineLookupSendsCodeAndFallsBackWhenOffline()
    {
        File.WriteAllText(_path, Xml);
        var h = new StubHandler(_ => throw new HttpRequestException("no network"));
        var db = new ErrorDatabase("http://example.test/xml.php", _path, Http(h));
        var r = await db.LookupAsync("80810001", useOffline: false, fallBackToOffline: true);
        Assert.Equal(ErrorLookupSource.Offline, r.Source);
        Assert.Equal("APU error", r.Description);
        Assert.Equal("http://example.test/xml.php?errorCode=80810001", h.Requests.Single().ToString());

        var noFallback = await db.LookupAsync("80810001", useOffline: false, fallBackToOffline: false);
        Assert.Equal(ErrorLookupSource.Failed, noFallback.Source);
    }

    [Fact]
    public async Task RejectsInvalidDownloadWithoutOverwriting()
    {
        File.WriteAllText(_path, Xml);
        var h = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<html>oops</html>") });
        var db = new ErrorDatabase("http://x", _path, Http(h));
        await Assert.ThrowsAnyAsync<Exception>(() => db.DownloadAsync());
        Assert.Equal(Xml, File.ReadAllText(_path));
    }

    [Fact]
    public async Task ToleratesBlankLinesAndBomBeforeTheXmlDeclaration()
    {
        // Laravel views and PHP files often emit a newline before <?xml; browsers ignore it, XML parsers don't.
        var h = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("\uFEFF\r\n\n  " + Xml.Trim()) });
        var db = new ErrorDatabase("https://example.test/xml.php", _path, Http(h));
        var r = await db.LookupOnlineAsync("80C00140");
        Assert.Equal(ErrorLookupSource.Online, r.Source);
        Assert.Equal("SSD error", r.Description);
        Assert.Equal(2, await db.DownloadAsync());
    }

    [Fact]
    public async Task PicksTheRightCodeWhenTheServerIgnoresTheQuery()
    {
        var h = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Xml) });
        var db = new ErrorDatabase("https://example.test/xml.php", _path, Http(h));
        var second = Xml.Split("<ErrorCode>")[2].Split('<')[0];
        var r = await db.LookupOnlineAsync(second);
        Assert.Equal(second, r.MatchedCode);
        Assert.False(r.IsPartialMatch);
    }

    [Fact]
    public async Task ReportsAForbiddenStatus()
    {
        var h = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.Forbidden) { Content = new StringContent("nope") });
        var db = new ErrorDatabase("https://example.test/xml.php", _path, Http(h));
        var r = await db.LookupOnlineAsync("80C00140");
        Assert.Equal(ErrorLookupSource.Failed, r.Source);
        Assert.Contains("403", r.Description);
        await Assert.ThrowsAsync<ErrorDatabaseException>(() => db.TestConnectionAsync());
    }

    [Fact]
    public async Task RecognisesACloudflareChallenge()
    {
        var page = "<!DOCTYPE html><html><head><title>Just a moment...</title></head><body><script src=\"/cdn-cgi/challenge-platform/x.js\"></script></body></html>";
        var h = new StubHandler(_ =>
        {
            var resp = new HttpResponseMessage(HttpStatusCode.Forbidden) { Content = new StringContent(page) };
            resp.Headers.Add("cf-mitigated", "challenge");
            return resp;
        });
        var db = new ErrorDatabase("https://example.test/xml.php", _path, Http(h));
        var ex = await Assert.ThrowsAsync<ErrorDatabaseException>(() => db.DownloadAsync());
        Assert.Contains("Cloudflare", ex.Message);
        Assert.False(File.Exists(_path));
    }

    [Fact]
    public async Task ReportsAWebPageInsteadOfXml()
    {
        var h = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<!DOCTYPE html><html><body>Login</body></html>") });
        var db = new ErrorDatabase("https://example.test/xml.php", _path, Http(h));
        var r = await db.LookupOnlineAsync("80C00140");
        Assert.Contains("web page instead of XML", r.Description);
    }

    [Fact]
    public void DefaultClientIdentifiesItself()
    {
        using var http = ErrorDatabase.CreateHttpClient();
        Assert.Contains(http.DefaultRequestHeaders.UserAgent, p => p.Product?.Name == "PS5NorModifier");
        Assert.Contains(http.DefaultRequestHeaders.Accept, a => a.MediaType == "application/xml");
    }

    [Fact]
    public void UpgradesTheOldHttpAddress()
    {
        var path = _path + ".settings.json";
        File.WriteAllText(path, """{ "DatabaseUrl": "http://uartcodes.com/xml.php" }""");
        try { Assert.Equal("https://uartcodes.com/xml.php", PS5NorModifier.Core.Config.AppSettings.Load(path).DatabaseUrl); }
        finally { File.Delete(path); }
    }
}
