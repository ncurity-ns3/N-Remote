using System.IO;
using System.IO.Ports;
using System.Text;

namespace Ncurity.Terminal.App;

internal sealed class SerialConsoleConnection : IAsyncDisposable
{
    private readonly SerialPort _port;
    private readonly object _gate = new();
    private bool _closed;

    public SerialConsoleConnection(string portName, int baudRate)
    {
        PortName = portName;
        BaudRate = baudRate;
        _port = new SerialPort(portName, baudRate, Parity.None, 8, StopBits.One)
        {
            Handshake = Handshake.None,
            ReadTimeout = SerialPort.InfiniteTimeout,
            WriteTimeout = 2000,
            Encoding = Encoding.UTF8,
            DtrEnable = true,
            RtsEnable = true
        };
    }

    public string PortName { get; }
    public int BaudRate { get; }
    public bool IsOpen
    {
        get
        {
            lock (_gate) return !_closed && _port.IsOpen;
        }
    }

    public void Open()
    {
        _port.Open();
    }

    public async Task<(bool Eof, int BytesRead)> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        try
        {
            if (!IsOpen) return (true, 0);
            var read = await _port.BaseStream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
            return (read == 0 && !IsOpen, read);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (TimeoutException)
        {
            return (false, 0);
        }
        catch (Exception)
        {
            CloseQuietly();
            return (true, 0);
        }
    }

    public Task WriteAsync(string text, CancellationToken cancellationToken = default) =>
        WriteAsync(Encoding.UTF8.GetBytes(text), cancellationToken);

    public Task WriteAsync(ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default)
    {
        try
        {
            if (!IsOpen) return Task.CompletedTask;
            _port.BaseStream.Write(data.Span);
            return Task.CompletedTask;
        }
        catch (Exception)
        {
            CloseQuietly();
            return Task.CompletedTask;
        }
    }

    public ValueTask DisposeAsync()
    {
        CloseQuietly();
        _port.Dispose();
        return ValueTask.CompletedTask;
    }

    private void CloseQuietly()
    {
        lock (_gate)
        {
            if (_closed) return;
            _closed = true;
            try
            {
                if (_port.IsOpen) _port.Close();
            }
            catch
            {
            }
        }
    }
}
