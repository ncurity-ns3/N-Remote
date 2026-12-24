using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using Ncurity.Terminal;

namespace Ncurity.Terminal.App;

public sealed class SessionTreeNode : INotifyPropertyChanged
{
    private bool _isDropTarget;
    private bool _showInsertBefore;
    private bool _showInsertAfter;
    private bool _showInsertInto;

    public required string Title { get; init; }
    public bool IsFolder { get; init; }
    public SessionProfile? Session { get; init; }
    public bool IsLive { get; set; }
    public ObservableCollection<SessionTreeNode> Children { get; } = [];

    public bool IsDropTarget
    {
        get => _isDropTarget;
        set => SetField(ref _isDropTarget, value);
    }

    public bool ShowInsertBefore
    {
        get => _showInsertBefore;
        set => SetField(ref _showInsertBefore, value);
    }

    public bool ShowInsertAfter
    {
        get => _showInsertAfter;
        set => SetField(ref _showInsertAfter, value);
    }

    public bool ShowInsertInto
    {
        get => _showInsertInto;
        set => SetField(ref _showInsertInto, value);
    }

    public string Detail => Session is null
        ? Children.Count + "개"
        : (IsLive ? "연결됨  " : "") + SessionDetail.Format(Session);

    public event PropertyChangedEventHandler? PropertyChanged;

    private void SetField(ref bool field, bool value, [CallerMemberName] string? name = null)
    {
        if (field == value) return;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
