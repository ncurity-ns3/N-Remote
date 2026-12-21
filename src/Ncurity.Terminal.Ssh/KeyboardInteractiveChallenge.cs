namespace Ncurity.Terminal.Ssh;

public sealed class KeyboardInteractiveField
{
    public required string Prompt { get; init; }
    public bool Echo { get; init; }
}

public sealed class KeyboardInteractiveChallenge
{
    public required string Name { get; init; }
    public required string Instruction { get; init; }
    public required IReadOnlyList<KeyboardInteractiveField> Fields { get; init; }
}
