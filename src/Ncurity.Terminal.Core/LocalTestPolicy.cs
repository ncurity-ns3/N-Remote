namespace Ncurity.Terminal;

public static class LocalTestPolicy
{
    public const string Host = "127.0.0.1";
    public const int Port = 2222;

    public static void EnsureLocalTestServer(string host, int port)
    {
        if (!string.Equals(host, Host, StringComparison.Ordinal) || port != Port)
        {
            throw new InvalidOperationException(
                $"Phase 1 may connect only to the local test server {Host}:{Port}. Refused {host}:{port}.");
        }
    }
}
