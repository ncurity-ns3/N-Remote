using System.Collections.ObjectModel;
using Ncurity.Terminal;

namespace Ncurity.Terminal.App;

public sealed class SessionTreeNode
{
    public required string Title { get; init; }
    public bool IsFolder { get; init; }
    public SessionProfile? Session { get; init; }
    public bool IsLive { get; set; }
    public ObservableCollection<SessionTreeNode> Children { get; } = [];

    public string Detail => Session is null
        ? Children.Count + "개"
        : (IsLive ? "연결됨  " : "") + SessionDetail.Format(Session);
}
