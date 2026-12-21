namespace Ncurity.Terminal;

public enum HighlightProfileKind
{
    Original = 0,
    Improved = 1
}

public sealed class HighlightRule
{
    public int Number { get; init; }
    public required string Keyword { get; init; }
    public required string Description { get; init; }
    public required string Enable { get; init; }
    public required string UseRegex { get; init; }
    public required string CaseSens { get; init; }
    public required string TermBackColor { get; init; }
    public required string TextColorIndex { get; init; }
    public required string BackColorIndex { get; init; }
    public required string Bold { get; init; }
    public required string Italic { get; init; }
    public required string Underline { get; init; }
    public required string Strikeout { get; init; }
}

public sealed class HighlightProfile
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public HighlightProfileKind Kind { get; init; }
    public required string SourceFileName { get; init; }
    public required string SourceSha256 { get; init; }
    public required string Version { get; init; }
    public required string Count { get; init; }
    public required string Colors { get; init; }
    public IReadOnlyList<HighlightRule> Rules { get; init; } = [];
}
