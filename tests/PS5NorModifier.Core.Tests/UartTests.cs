using PS5NorModifier.Core.Uart;

namespace PS5NorModifier.Core.Tests;

/// <summary>Pretends to be a console: echoes each command and replies from a script.</summary>
internal sealed class FakeConsole(Func<string, IEnumerable<string>> reply) : IUartTransport
{
    public List<string> Sent { get; } = [];
    public bool IsOpen { get; private set; }
    public event Action<string>? LineReceived;
    public void Open() => IsOpen = true;
    public void Close() => IsOpen = false;
    public void Dispose() => Close();

    public void WriteLine(string line)
    {
        Sent.Add(line);
        var command = line[..line.LastIndexOf(':')];
        Task.Run(() =>
        {
            LineReceived?.Invoke(line); // echo
            foreach (var l in reply(command)) LineReceived?.Invoke(l);
        });
    }
}

public class UartTests
{
    [Theory]
    [InlineData("errlog 0", "errlog 0:DB")]
    [InlineData("errlog clear", "errlog clear:B2")]
    public void AddsChecksum(string command, string expected) =>
        Assert.Equal(expected, UartProtocol.WithChecksum(command));

    [Theory]
    [InlineData("OK 00000000 80C00140 1234", "80C00140")]
    [InlineData("OK 00000000 80c00140:3A", "80C00140")]
    [InlineData("OK 00000000 FFFFFFFF", null)]
    [InlineData("NG E0000003", null)]
    [InlineData("OK 00000000", null)]
    public void ParsesErrorCodes(string line, string? expected) =>
        Assert.Equal(expected, UartProtocol.ParseErrorCode(new UartLine(line)));

    [Fact]
    public async Task ReadsUniqueErrorCodes()
    {
        var console = new FakeConsole(cmd => cmd switch
        {
            "errlog 0" => ["OK 00000000 80C00140 0000"],
            "errlog 1" => ["OK 00000000 80810001 0000"],
            "errlog 2" => ["OK 00000000 80C00140 0000"],
            _ => ["NG E0000003"],
        });
        using var client = new UartClient(console) { Timeout = TimeSpan.FromSeconds(1) };
        client.Connect();
        var entries = await client.ReadErrorLogAsync(4);
        Assert.Equal(["80C00140", "80810001"], entries.Select(e => e.Code));
        Assert.Equal(5, console.Sent.Count);
        Assert.Equal("errlog 0:DB", console.Sent[0]);
    }

    [Fact]
    public async Task CustomCommandFiltersEchoAndReportsStatus()
    {
        var console = new FakeConsole(_ => ["some output", "OK 00000000"]);
        using var client = new UartClient(console);
        client.Connect();
        var resp = await client.SendAsync("version");
        Assert.True(resp.IsOk);
        Assert.False(resp.TimedOut);
        Assert.Equal(["some output", "OK 00000000"], resp.Lines.Select(l => l.Raw));
    }

    [Fact]
    public async Task TimesOutWhenConsoleIsSilent()
    {
        var console = new FakeConsole(_ => []);
        using var client = new UartClient(console) { Timeout = TimeSpan.FromMilliseconds(200) };
        client.Connect();
        var resp = await client.SendAsync("errlog 0");
        Assert.True(resp.TimedOut);
        Assert.Empty(resp.Lines);
    }

    [Fact]
    public async Task RefusesWhenNotConnected()
    {
        using var client = new UartClient(new FakeConsole(_ => []));
        await Assert.ThrowsAsync<InvalidOperationException>(() => client.SendAsync("errlog 0"));
    }
}
