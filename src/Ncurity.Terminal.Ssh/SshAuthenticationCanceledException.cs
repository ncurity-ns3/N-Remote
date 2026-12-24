namespace Ncurity.Terminal.Ssh;

public sealed class SshAuthenticationCanceledException : Exception
{
    public SshAuthenticationCanceledException()
        : base("SSH authentication was canceled.")
    {
    }
}
