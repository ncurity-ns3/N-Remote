using System.Net.Sockets;
using System.Text;
using Tmds.Ssh;

namespace Ncurity.Terminal.Ssh;

internal sealed class HttpConnectProxy : Proxy
{
    private readonly string _host;
    private readonly int _port;

    public HttpConnectProxy(string host, int port)
    {
        _host = host;
        _port = port;
    }

    internal override async ValueTask<Stream> ConnectToProxyAndForward(ConnectCallback connect, ConnectContext context, CancellationToken ct)
    {
        var client = new TcpClient();
        try
        {
            await client.ConnectAsync(_host, _port, ct).ConfigureAwait(false);
            var stream = client.GetStream();
            var destination = context.EndPoint.Host + ":" + context.EndPoint.Port;
            var request = "CONNECT " + destination + " HTTP/1.1\r\nHost: " + destination + "\r\n\r\n";
            var bytes = Encoding.ASCII.GetBytes(request);
            await stream.WriteAsync(bytes, ct).ConfigureAwait(false);
            var header = await ReadHeaderAsync(stream, ct).ConfigureAwait(false);
            if (!header.StartsWith("HTTP/1.1 200", StringComparison.OrdinalIgnoreCase) &&
                !header.StartsWith("HTTP/1.0 200", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("프록시가 연결을 허용하지 않았습니다.");
            }

            client = null!;
            return stream;
        }
        finally
        {
            client?.Dispose();
        }
    }

    private static async Task<string> ReadHeaderAsync(NetworkStream stream, CancellationToken ct)
    {
        var buffer = new byte[1];
        var sb = new StringBuilder();
        while (sb.Length < 8192)
        {
            var read = await stream.ReadAsync(buffer, ct).ConfigureAwait(false);
            if (read == 0) break;
            sb.Append((char)buffer[0]);
            if (sb.Length >= 4 && sb.ToString(sb.Length - 4, 4) == "\r\n\r\n")
                break;
        }
        return sb.ToString();
    }
}
