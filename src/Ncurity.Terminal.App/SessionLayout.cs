namespace Ncurity.Terminal.App;

internal abstract class LayoutNode
{
    public string Id { get; } = Guid.NewGuid().ToString("N");
}

internal sealed class LeafNode : LayoutNode
{
    public required SessionPaneView View { get; init; }
}

internal sealed class SplitNode : LayoutNode
{
    public required bool Vertical { get; init; }
    public required LayoutNode First { get; set; }
    public required LayoutNode Second { get; set; }
}
