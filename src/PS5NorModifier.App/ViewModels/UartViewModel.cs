using System.Collections.ObjectModel;
using System.Text;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PS5NorModifier.App.Services;
using PS5NorModifier.Core.Errors;
using PS5NorModifier.Core.Uart;

namespace PS5NorModifier.App.ViewModels;

public sealed record ErrorRow(int Slot, string Code, string Description, string Source, string Raw);

/// <summary>Talk to the console's syscon over a USB-TTL adapter.</summary>
public sealed partial class UartViewModel : ViewModelBase
{
    private const int MaxTerminalChars = 200_000;

    private readonly MainWindowViewModel _main;
    private readonly IDialogService _dialogs;
    private readonly StringBuilder _terminal = new();
    private UartClient? _client;
    private CancellationTokenSource? _cts;

    public ObservableCollection<string> Ports { get; } = [];
    public ObservableCollection<ErrorRow> Errors { get; } = [];
    public ObservableCollection<string> History { get; } = [];
    public IReadOnlyList<int> BaudRates { get; } = [9600, 19200, 38400, 57600, 115200, 230400, 460800];

    [ObservableProperty] private string? _selectedPort;
    [ObservableProperty] private int _baudRate;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDisconnected), nameof(ConnectionText))]
    [NotifyCanExecuteChangedFor(nameof(ConnectCommand), nameof(DisconnectCommand), nameof(ReadErrorsCommand), nameof(ClearErrorsCommand), nameof(SendCommand))]
    private bool _isConnected;
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ReadErrorsCommand), nameof(ClearErrorsCommand), nameof(SendCommand), nameof(CancelCommand))]
    private bool _isBusy;
    [ObservableProperty] private string _customCommand = "";
    [ObservableProperty] private string _terminalText = "";
    [ObservableProperty] private string _commandResult = "";

    public bool IsDisconnected => !IsConnected;
    public string ConnectionText => IsConnected ? $"Connected to {SelectedPort} at {BaudRate} baud" : "Not connected";

    public UartViewModel(MainWindowViewModel main, IDialogService dialogs)
    {
        _main = main;
        _dialogs = dialogs;
        _baudRate = main.Settings.BaudRate;
        RefreshPorts();
    }

    [RelayCommand]
    private void RefreshPorts()
    {
        var keep = SelectedPort ?? _main.Settings.LastPort;
        Ports.Clear();
        foreach (var p in SerialUartTransport.AvailablePorts()) Ports.Add(p);
        SelectedPort = Ports.Contains(keep ?? "") ? keep : Ports.FirstOrDefault() ?? keep;
        _main.Status = Ports.Count == 0 ? "No serial ports found. Plug in your UART adapter and press Refresh." : $"Found {Ports.Count} serial port(s).";
    }

    private bool CanConnect() => !IsConnected;

    [RelayCommand(CanExecute = nameof(CanConnect))]
    private async Task Connect()
    {
        if (string.IsNullOrWhiteSpace(SelectedPort))
        {
            await _dialogs.ShowAsync("No port", "Choose a serial port, or type its name (e.g. COM3, /dev/ttyUSB0, /dev/cu.usbserial-1410).");
            return;
        }
        try
        {
            var transport = new SerialUartTransport(SelectedPort.Trim(), BaudRate);
            _client = new UartClient(transport) { Timeout = TimeSpan.FromMilliseconds(Math.Max(200, _main.Settings.UartTimeoutMs)) };
            _client.Traffic += OnTraffic;
            _client.Connect();
            IsConnected = true;
            _main.Settings.LastPort = SelectedPort.Trim();
            _main.Settings.BaudRate = BaudRate;
            _main.SaveSettings();
            AppendTerminal($"--- connected to {SelectedPort} at {BaudRate} baud ---");
            _main.Status = ConnectionText;
        }
        catch (Exception ex)
        {
            _client?.Dispose();
            _client = null;
            var hint = OperatingSystem.IsLinux() && ex is UnauthorizedAccessException
                ? $"{Environment.NewLine}{Environment.NewLine}On Linux, add yourself to the 'dialout' group (sudo usermod -aG dialout $USER), then log out and back in."
                : "";
            await _dialogs.ShowAsync("Could not connect", ex.Message + hint);
            _main.Status = "Could not connect to UART.";
        }
    }

    private bool CanDisconnect() => IsConnected;

    [RelayCommand(CanExecute = nameof(CanDisconnect))]
    private void Disconnect()
    {
        _cts?.Cancel();
        if (_client is not null)
        {
            _client.Traffic -= OnTraffic;
            _client.Dispose();
            _client = null;
        }
        IsConnected = false;
        AppendTerminal("--- disconnected ---");
        _main.Status = "Disconnected from UART.";
    }

    private bool CanRun() => IsConnected && !IsBusy;

    [RelayCommand(CanExecute = nameof(CanRun))]
    private async Task ReadErrors()
    {
        await RunAsync(async ct =>
        {
            Errors.Clear();
            var max = Math.Clamp(_main.Settings.ErrorLogSlots, 0, 255);
            var progress = new Progress<int>(i => _main.Status = $"Reading error log slot {i} of {max}…");
            var entries = await _client!.ReadErrorLogAsync(max, progress, ct);
            if (entries.Count == 0)
            {
                _main.Status = "No error codes stored on the console.";
                return;
            }
            _main.Status = $"Found {entries.Count} error code(s). Looking up descriptions…";
            foreach (var e in entries)
            {
                var d = await _main.Database.LookupAsync(e.Code, _main.Settings.UseOfflineDatabase, _main.Settings.FallBackToOffline, ct);
                Errors.Add(new ErrorRow(e.Slot, e.Code, Describe(d), SourceText(d), e.RawLine));
            }
            _main.Status = $"Read {entries.Count} error code(s).";
        });
    }

    private static string Describe(ErrorDescription d) =>
        d.IsPartialMatch ? $"{d.Description} (closest match: {d.MatchedCode})" : d.Description;

    private static string SourceText(ErrorDescription d) => d.Source switch
    {
        ErrorLookupSource.Online => "Online",
        ErrorLookupSource.Offline => "Offline",
        ErrorLookupSource.NotFound => "Not found",
        _ => "Error",
    };

    [RelayCommand(CanExecute = nameof(CanRun))]
    private async Task ClearErrors()
    {
        if (!await _dialogs.ConfirmAsync("Clear error codes?",
                "This sends \"errlog clear\" and permanently erases the error log stored on the console. Read and note the codes first. Continue?"))
            return;
        await RunAsync(async ct =>
        {
            var resp = await _client!.ClearErrorLogAsync(ct);
            CommandResult = resp.IsOk ? "SUCCESS: all error codes cleared." :
                            resp.TimedOut ? "No reply from the console (timed out)." :
                            $"FAIL: {resp.StatusLine?.Raw ?? "unexpected reply"}";
            if (resp.IsOk) Errors.Clear();
            _main.Status = CommandResult;
        });
    }

    [RelayCommand(CanExecute = nameof(CanRun))]
    private async Task Send()
    {
        var cmd = CustomCommand.Trim();
        if (cmd.Length == 0) return;
        if (cmd.StartsWith("errlog clear", StringComparison.OrdinalIgnoreCase) &&
            !await _dialogs.ConfirmAsync("Clear error codes?", "This command erases the console's error log. Continue?"))
            return;

        History.Remove(cmd);
        History.Insert(0, cmd);
        while (History.Count > 30) History.RemoveAt(History.Count - 1);

        await RunAsync(async ct =>
        {
            var resp = await _client!.SendAsync(cmd, ct);
            var body = string.Join(Environment.NewLine, resp.Lines.Select(l => l.Raw));
            CommandResult = resp.Status switch
            {
                UartStatus.Ok => "SUCCESS" + Environment.NewLine + body,
                UartStatus.Ng => "ERROR (NG)" + Environment.NewLine + body,
                _ when resp.TimedOut && resp.Lines.Count == 0 => "No reply from the console (timed out).",
                _ => body,
            };
            _main.Status = $"Sent: {resp.Sent}";
        });
        CustomCommand = "";
    }

    [RelayCommand]
    private void UseHistory(string? cmd)
    {
        if (cmd is not null) CustomCommand = cmd;
    }

    private bool CanCancel() => IsBusy;

    [RelayCommand(CanExecute = nameof(CanCancel))]
    private void Cancel() => _cts?.Cancel();

    [RelayCommand]
    private void ClearTerminal()
    {
        _terminal.Clear();
        TerminalText = "";
        CommandResult = "";
    }

    [RelayCommand]
    private async Task CopyErrors()
    {
        if (Errors.Count == 0) return;
        await _dialogs.CopyToClipboardAsync(string.Join(Environment.NewLine, Errors.Select(e => $"{e.Code}\t{e.Description}")));
        _main.Status = "Copied error codes to the clipboard.";
    }

    private async Task RunAsync(Func<CancellationToken, Task> action)
    {
        if (_client is null) return;
        IsBusy = true;
        _cts = new CancellationTokenSource();
        try { await action(_cts.Token); }
        catch (OperationCanceledException) { _main.Status = "Cancelled."; }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or TimeoutException or UnauthorizedAccessException)
        {
            _main.Status = "UART error: " + ex.Message;
            await _dialogs.ShowAsync("UART error", ex.Message + Environment.NewLine + Environment.NewLine + "If the adapter was unplugged, disconnect and connect again.");
        }
        finally
        {
            IsBusy = false;
            _cts.Dispose();
            _cts = null;
        }
    }

    private void OnTraffic(string line) => Dispatcher.UIThread.Post(() => AppendTerminal(line));

    private void AppendTerminal(string line)
    {
        _terminal.Append(DateTime.Now.ToString("HH:mm:ss.fff")).Append("  ").AppendLine(line);
        if (_terminal.Length > MaxTerminalChars) _terminal.Remove(0, _terminal.Length - MaxTerminalChars);
        TerminalText = _terminal.ToString();
    }

    public void Shutdown()
    {
        if (IsConnected) Disconnect();
    }
}
