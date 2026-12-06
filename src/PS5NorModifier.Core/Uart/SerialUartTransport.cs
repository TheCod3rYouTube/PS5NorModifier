using System.IO.Ports;
using System.Text;

namespace PS5NorModifier.Core.Uart;

/// <summary>A serial port (USB-TTL adapter) at 8N1. Works on Windows (COMx), Linux (/dev/ttyUSB0) and macOS (/dev/cu.*).</summary>
public sealed class SerialUartTransport : IUartTransport
{
    private readonly SerialPort _port;
    private CancellationTokenSource? _cts;
    private Task? _reader;

    public event Action<string>? LineReceived;

    public SerialUartTransport(string portName, int baudRate = 115200)
    {
        _port = new SerialPort(portName, baudRate, Parity.None, 8, StopBits.One)
        {
            RtsEnable = true,
            // Some adapters (Raspberry Pi Debug Probe, Pico debugprobe and other TinyUSB CDC
            // devices) only pass received data to the host while DTR is set.
            DtrEnable = true,
            NewLine = "\n",
            Encoding = Encoding.ASCII,
            ReadTimeout = SerialPort.InfiniteTimeout,
            WriteTimeout = 2000,
        };
    }

    public bool IsOpen => _port.IsOpen;
    public string PortName => _port.PortName;

    public void Open()
    {
        _port.Open();
        _port.DiscardInBuffer();
        _cts = new CancellationTokenSource();
        _reader = Task.Run(() => ReadLoop(_cts.Token));
    }

    public void Close()
    {
        _cts?.Cancel();
        try { if (_port.IsOpen) _port.Close(); } catch (IOException) { }
        try { _reader?.Wait(1000); } catch (AggregateException) { }
        _cts?.Dispose();
        _cts = null;
        _reader = null;
    }

    public void WriteLine(string line) => _port.Write(line + "\n");

    private async Task ReadLoop(CancellationToken ct)
    {
        var stream = _port.BaseStream;
        var buffer = new byte[1024];
        var line = new StringBuilder();
        while (!ct.IsCancellationRequested)
        {
            int n;
            try { n = await stream.ReadAsync(buffer, ct).ConfigureAwait(false); }
            catch (Exception) when (ct.IsCancellationRequested) { break; }
            catch (IOException) { break; }
            catch (InvalidOperationException) { break; }
            if (n == 0) { await Task.Delay(10, ct).ConfigureAwait(false); continue; }

            for (int i = 0; i < n; i++)
            {
                char c = (char)buffer[i];
                if (c == '\n' || c == '\r')
                {
                    if (line.Length > 0) { LineReceived?.Invoke(line.ToString()); line.Clear(); }
                }
                else line.Append(c);
            }
        }
    }

    public static string[] AvailablePorts()
    {
        var ports = new HashSet<string>(SerialPort.GetPortNames(), StringComparer.Ordinal);
        // .NET doesn't always list USB adapters on macOS / Linux, so look in /dev as well.
        if (!OperatingSystem.IsWindows() && Directory.Exists("/dev"))
        {
            foreach (var pattern in new[] { "ttyUSB*", "ttyACM*", "cu.usbserial*", "cu.usbmodem*", "cu.SLAB*", "cu.wchusbserial*" })
                foreach (var p in Directory.EnumerateFiles("/dev", pattern)) ports.Add(p);
        }
        return ports.OrderBy(p => p, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    public void Dispose() => Close();
}
