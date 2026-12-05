namespace PS5NorModifier.Core.Uart;

/// <summary>A line-based connection to the console. Implemented by <see cref="SerialUartTransport"/> and by test fakes.</summary>
public interface IUartTransport : IDisposable
{
    bool IsOpen { get; }
    void Open();
    void Close();
    void WriteLine(string line);
    /// <summary>Raised from a background thread for every line received.</summary>
    event Action<string>? LineReceived;
}
