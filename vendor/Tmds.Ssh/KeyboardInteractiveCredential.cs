// Keyboard-interactive support added for NCURITY Terminal.
// Tmds.Ssh 0.90.1 is MIT licensed. This file uses the library transport and packet helpers.

namespace Tmds.Ssh;

/// <summary>
/// One prompt from an SSH keyboard-interactive challenge.
/// </summary>
public readonly struct KeyboardInteractivePrompt
{
    public KeyboardInteractivePrompt(string request, bool echo)
    {
        Request = request;
        Echo = echo;
    }

    public string Request { get; }
    public bool Echo { get; }
}

/// <summary>
/// Delegate that answers a keyboard-interactive challenge.
/// Return null to cancel this authentication method.
/// </summary>
public delegate ValueTask<IReadOnlyList<string>?> KeyboardInteractivePromptHandler(
    KeyboardInteractiveContext context,
    CancellationToken cancellationToken);

/// <summary>
/// Credential for keyboard-interactive authentication.
/// </summary>
public sealed class KeyboardInteractiveCredential : Credential
{
    private readonly KeyboardInteractivePromptHandler _prompt;

    public KeyboardInteractiveCredential(KeyboardInteractivePromptHandler prompt)
    {
        _prompt = prompt ?? throw new ArgumentNullException(nameof(prompt));
    }

    internal ValueTask<IReadOnlyList<string>?> PromptAsync(KeyboardInteractiveContext context, CancellationToken ct)
        => _prompt(context, ct);
}

/// <summary>
/// Context for a keyboard-interactive prompt.
/// </summary>
public sealed class KeyboardInteractiveContext
{
    private readonly ConnectCancellation? _connectCancellation;

    internal KeyboardInteractiveContext(
        SshConnectionInfo connectionInfo,
        string name,
        string instruction,
        IReadOnlyList<KeyboardInteractivePrompt> prompts,
        ConnectCancellation connectCancellation)
    {
        ConnectionInfo = connectionInfo;
        Name = name;
        Instruction = instruction;
        Prompts = prompts;
        _connectCancellation = connectCancellation;
    }

    public SshConnectionInfo ConnectionInfo { get; }
    public string Name { get; }
    public string Instruction { get; }
    public IReadOnlyList<KeyboardInteractivePrompt> Prompts { get; }

    public void SuspendConnectTimeout() => _connectCancellation?.SuspendTimeout();
    public void ResumeConnectTimeout() => _connectCancellation?.ResumeTimeout();
}
