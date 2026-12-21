namespace Ncurity.Terminal.Ssh;

public sealed class HostKeyChangedException : Exception
{
    public HostKeyChangedException(string host, int port, string expected, string actual)
        : base($"Host key changed for {host}:{port}. expected={expected} actual={actual}")
    {
        Host = host;
        Port = port;
        ExpectedFingerprint = expected;
        ActualFingerprint = actual;
    }

    public string Host { get; }
    public int Port { get; }
    public string ExpectedFingerprint { get; }
    public string ActualFingerprint { get; }
}

public sealed class UnknownHostKeyException : Exception
{
    public UnknownHostKeyException(string host, int port, string fingerprint)
        : base($"Unknown host key for {host}:{port}. fingerprint={fingerprint}")
    {
        Host = host;
        Port = port;
        Fingerprint = fingerprint;
    }

    public string Host { get; }
    public int Port { get; }
    public string Fingerprint { get; }
}
