using System.Threading.Channels;

namespace PS5NorModifier.Core.Uart;

/// <summary>Sends commands to the console and collects the replies.</summary>
public sealed class UartClient : IDisposable
{
    private readonly IUartTransport _transport;
    private readonly SemaphoreSlim _lock = new(1, 1);
    private Channel<string> _lines = Channel.CreateUnbounded<string>();

    /// <summary>Every line sent ("&gt; ...") or received, for a live log.</summary>
    public event Action<string>? Traffic;

    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(2);
    /// <summary>How long to keep listening after the OK/NG line for any extra output.</summary>
    public TimeSpan Grace { get; set; } = TimeSpan.FromMilliseconds(150);

    public UartClient(IUartTransport transport)
    {
        _transport = transport;
        _transport.LineReceived += OnLine;
    }

    public bool IsConnected => _transport.IsOpen;

    public void Connect() => _transport.Open();
    public void Disconnect() => _transport.Close();

    private void OnLine(string line)
    {
        _lines.Writer.TryWrite(line);
        Traffic?.Invoke(line);
    }

    /// <summary>Sends <paramref name="command"/> with its checksum and waits for an OK/NG reply or the timeout.</summary>
    public async Task<UartResponse> SendAsync(string command, CancellationToken ct = default)
    {
        command = command.Trim();
        if (command.Length == 0) throw new ArgumentException("Command is empty.", nameof(command));
        if (!_transport.IsOpen) throw new InvalidOperationException("Not connected to UART.");

        await _lock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            // Drop anything left over from earlier commands.
            _lines = Channel.CreateUnbounded<string>();
            var sent = UartProtocol.WithChecksum(command);
            Traffic?.Invoke("> " + sent);
            _transport.WriteLine(sent);

            var lines = new List<UartLine>();
            bool timedOut = false;
            var deadline = DateTime.UtcNow + Timeout;
            DateTime? graceEnd = null;

            while (true)
            {
                var end = graceEnd ?? deadline;
                var remaining = end - DateTime.UtcNow;
                if (remaining <= TimeSpan.Zero) { timedOut = graceEnd is null; break; }

                using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                cts.CancelAfter(remaining);
                string raw;
                try { raw = await _lines.Reader.ReadAsync(cts.Token).ConfigureAwait(false); }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested) { timedOut = graceEnd is null; break; }

                if (UartProtocol.IsEcho(raw, command, sent)) continue;
                var line = new UartLine(raw);
                lines.Add(line);
                if (line.Status != UartStatus.None && graceEnd is null)
                    graceEnd = DateTime.UtcNow + Grace;
            }

            return new UartResponse(command, sent, lines, timedOut);
        }
        finally { _lock.Release(); }
    }

    /// <summary>Reads errlog slots 0..<paramref name="maxSlot"/> and returns the unique codes found.</summary>
    public async Task<IReadOnlyList<ErrorLogEntry>> ReadErrorLogAsync(int maxSlot = 10, IProgress<int>? progress = null, CancellationToken ct = default)
    {
        var entries = new List<ErrorLogEntry>();
        for (int i = 0; i <= maxSlot; i++)
        {
            ct.ThrowIfCancellationRequested();
            progress?.Report(i);
            var resp = await SendAsync($"errlog {i}", ct).ConfigureAwait(false);
            foreach (var line in resp.Lines)
            {
                var code = UartProtocol.ParseErrorCode(line);
                if (code is not null && entries.All(e => e.Code != code))
                    entries.Add(new ErrorLogEntry(i, code, line.Raw));
            }
        }
        return entries;
    }

    /// <summary>Sends "errlog clear". This cannot be undone.</summary>
    public Task<UartResponse> ClearErrorLogAsync(CancellationToken ct = default) => SendAsync("errlog clear", ct);

    public void Dispose()
    {
        _transport.LineReceived -= OnLine;
        _transport.Dispose();
        _lock.Dispose();
    }
}
