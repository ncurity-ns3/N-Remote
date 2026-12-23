using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace Ncurity.Terminal.App;

internal partial class SessionPaneView : UserControl
{
    public const string DragFormat = "NcurityTab";

    private readonly List<PaneTab> _tabs = [];
    private Point _dragStart;
    private string? _dragTabId;
    private bool _dragging;
    private Task? _terminalInit;
    private Brush _tabBarBackground = Brushes.Transparent;
    private Brush _tabInactiveBackground = Brushes.Transparent;
    private Brush _tabActiveBackground = Brushes.Transparent;
    private Brush _tabText = Brushes.Black;
    private Brush _tabButtonText = Brushes.Black;
    private Brush _tabBorder = Brushes.Gray;
    private TerminalPalette _sessionPalette = TerminalTheme.Light;
    private bool _broadcastOn;

    public SessionPaneView()
    {
        InitializeComponent();
        PaneId = Guid.NewGuid().ToString("N");
    }

    public string PaneId { get; }
    public WebView2 TerminalView => Terminal;
    public ContentControl SftpSurface => SftpHost;
    public ContentControl RdpSurface => RdpHost;
    public bool TerminalReady { get; set; }
    public IReadOnlyList<PaneTab> Tabs => _tabs;
    public PaneTab? ActiveTab => _tabs.FirstOrDefault(t => t.IsActive);
    public ILiveTerminalSession? ActiveSession => ActiveTab?.Session;
    public string CommandText => CommandBox.Text;
    public string? DisplayedSessionId { get; set; }
    public int DisplayToken { get; set; }

    public event EventHandler? PaneFocused;
    public event EventHandler? AddTabRequested;
    public event EventHandler<string>? TabActivated;
    public event EventHandler<string>? TabCloseRequested;
    public event EventHandler? CommandRequested;
    public event EventHandler<TabDropInfo>? TabDropped;
    public event EventHandler? CloseAllRequested;
    public event EventHandler<bool>? SplitRequested;
    public event EventHandler? TabDragStarted;
    public event EventHandler? TabDragEnded;
    public event EventHandler<string>? UndockRequested;
    public event EventHandler<Point>? TabDragMoved;
    public event EventHandler<TabDragEnd>? TabDragCompleted;

    public void SetDragShield(bool visible)
    {
        DragShield.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        Terminal.Visibility = visible ? Visibility.Hidden : Visibility.Visible;
        if (!visible) ClearDropHint();
    }

    public PaneTab AddStartTab()
    {
        var tab = new PaneTab { Id = "start-" + Guid.NewGuid().ToString("N"), Title = "시작" };
        _tabs.Add(tab);
        Select(tab.Id);
        return tab;
    }

    public void AddSessionTab(ILiveTerminalSession session)
    {
        var existing = _tabs.FirstOrDefault(t => t.Session?.Id == session.Id);
        if (existing is not null)
        {
            Select(existing.Id);
            return;
        }
        _tabs.Add(new PaneTab { Id = session.Id, Title = session.Title, Session = session });
        Select(session.Id);
    }

    public void BindActiveStartTab(ILiveTerminalSession session)
    {
        var active = ActiveTab;
        if (active is null || active.Session is not null)
        {
            AddSessionTab(session);
            return;
        }
        active.Id = session.Id;
        active.Title = session.Title;
        active.Session = session;
        Select(session.Id);
    }

    public bool Contains(string tabId) => _tabs.Any(t => t.Id == tabId);

    public bool Contains(ILiveTerminalSession session) => _tabs.Any(t => t.Session?.Id == session.Id);

    public PaneTab? FindTab(string tabId) => _tabs.FirstOrDefault(t => t.Id == tabId);

    public PaneTab? TakeTab(string tabId)
    {
        var tab = FindTab(tabId);
        if (tab is null) return null;
        _tabs.Remove(tab);
        if (tab.IsActive)
        {
            tab.IsActive = false;
            var next = _tabs.LastOrDefault();
            if (next is not null) Select(next.Id);
            else RefreshTabs();
        }
        else RefreshTabs();
        return tab;
    }

    public void InsertTab(PaneTab tab)
    {
        if (_tabs.Any(t => t.Id == tab.Id)) return;
        _tabs.Add(tab);
        Select(tab.Id);
    }

    public void Select(string tabId)
    {
        foreach (var tab in _tabs) tab.IsActive = tab.Id == tabId;
        RefreshTabs();
        if (ActiveTab?.Session is null) ShowStart();
    }

    public void ShowStart()
    {
        StartSurface.Visibility = Visibility.Visible;
        Terminal.Visibility = Visibility.Collapsed;
        SftpHost.Visibility = Visibility.Collapsed;
        RdpHost.Visibility = Visibility.Collapsed;
        SftpHost.Content = null;
        RdpHost.Content = null;
        EnsureRunCommandLabel();
    }

    public void ShowTerminal()
    {
        StartSurface.Visibility = Visibility.Collapsed;
        Terminal.Visibility = Visibility.Visible;
        SftpHost.Visibility = Visibility.Collapsed;
        RdpHost.Visibility = Visibility.Collapsed;
        SftpHost.Content = null;
        RdpHost.Content = null;
    }

    public void ShowSftp(object pane)
    {
        StartSurface.Visibility = Visibility.Collapsed;
        Terminal.Visibility = Visibility.Collapsed;
        RdpHost.Visibility = Visibility.Collapsed;
        RdpHost.Content = null;
        SftpHost.Content = pane;
        SftpHost.Visibility = Visibility.Visible;
    }

    public void ShowRdp(object pane)
    {
        StartSurface.Visibility = Visibility.Collapsed;
        Terminal.Visibility = Visibility.Collapsed;
        SftpHost.Visibility = Visibility.Collapsed;
        SftpHost.Content = null;
        RdpHost.Content = pane;
        RdpHost.Visibility = Visibility.Visible;
    }

    public void ApplyChrome(Brush background, System.Drawing.Color drawing)
    {
        ApplySessionPalette(TerminalTheme.CurrentPalette(), background, drawing);
    }

    public void ApplySessionPalette(TerminalPalette palette)
    {
        var background = new SolidColorBrush(palette.BackgroundColor);
        var drawing = System.Drawing.Color.FromArgb(
            palette.BackgroundColor.R,
            palette.BackgroundColor.G,
            palette.BackgroundColor.B);
        ApplySessionPalette(palette, background, drawing);
    }

    private void ApplySessionPalette(TerminalPalette palette, Brush background, System.Drawing.Color drawing)
    {
        Background = background;
        StartSurface.Background = background;
        Terminal.DefaultBackgroundColor = drawing;
        _sessionPalette = palette;
        ApplyTabChrome(palette);
        ApplyBroadcastLook();
        ApplyStartText(StartSurface, palette);
        var fieldText = ThemeManager.IsChromeLight()
            ? Color.FromRgb(0x1B, 0x28, 0x30)
            : Color.FromRgb(0xE8, 0xEE, 0xF4);
        var fieldMuted = ThemeManager.IsChromeLight()
            ? Color.FromRgb(0x33, 0x41, 0x55)
            : Color.FromRgb(0xC5, 0xD0, 0xDC);
        CommandLabel.Foreground = new SolidColorBrush(fieldMuted);
        CommandLabel.FontFamily = new FontFamily(palette.FontFamily);
        CommandBox.FontFamily = new FontFamily(palette.FontFamily);
        CommandBox.FontSize = palette.FontSize;
        CommandBox.Foreground = new SolidColorBrush(fieldText);
        CommandBox.CaretBrush = new SolidColorBrush(fieldText);
        EnsureRunCommandLabel();
    }

    private void ApplyTabChrome(TerminalPalette palette)
    {
        var bg = palette.BackgroundColor;
        var fg = palette.ForegroundColor;
        var dark = (bg.R * 299 + bg.G * 587 + bg.B * 114) < 140000;
        _tabBarBackground = Freeze(Mix(bg, dark ? Colors.White : Colors.Black, dark ? 0.10 : 0.06));
        _tabInactiveBackground = Freeze(Mix(bg, dark ? Colors.White : Colors.Black, dark ? 0.18 : 0.12));
        _tabActiveBackground = Freeze(bg);
        _tabText = Freeze(fg);
        _tabButtonText = Freeze(ContrastOn(_tabBarBackground is SolidColorBrush bar ? bar.Color : bg));
        _tabBorder = Freeze(Mix(fg, bg, 0.45));
        TabBar.Background = _tabBarBackground;
        TabBar.BorderBrush = _tabBorder;
        ApplyTabBarButtons(TabBar);
        RefreshTabs();
    }

    public void SetBroadcastOn(bool on)
    {
        _broadcastOn = on;
        BroadcastBanner.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        ApplyBroadcastLook();
    }

    private void ApplyBroadcastLook()
    {
        var look = BroadcastLook.ForSession(_sessionPalette);
        BroadcastBanner.Background = Freeze(look.Fill);
        BroadcastBanner.BorderBrush = Freeze(look.Border);
        BroadcastBannerText.Foreground = Freeze(look.Text);
    }

    private void ApplyTabBarButtons(DependencyObject root)
    {
        var count = VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is Button button)
            {
                button.Background = _tabInactiveBackground;
                button.Foreground = _tabButtonText;
                button.BorderBrush = _tabButtonText;
            }
            ApplyTabBarButtons(child);
        }
    }

    private static Color ContrastOn(Color background)
    {
        var luminance = (background.R * 299 + background.G * 587 + background.B * 114) / 1000.0;
        return luminance >= 150
            ? Color.FromRgb(0x12, 0x1A, 0x22)
            : Color.FromRgb(0xF8, 0xFB, 0xFF);
    }

    private static SolidColorBrush Freeze(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    private static Brush ContrastBrush(Brush background) =>
        Freeze(ContrastOn(background is SolidColorBrush solid ? solid.Color : Colors.White));

    private static Color Mix(Color from, Color to, double amount)
    {
        amount = Math.Clamp(amount, 0, 1);
        return Color.FromRgb(
            (byte)(from.R + (to.R - from.R) * amount),
            (byte)(from.G + (to.G - from.G) * amount),
            (byte)(from.B + (to.B - from.B) * amount));
    }

    private void EnsureRunCommandLabel()
    {
        RunCommandButton.Foreground = Brushes.White;
        if (RunCommandButton.Content is TextBlock runLabel)
        {
            runLabel.Text = "실행";
            runLabel.Foreground = Brushes.White;
            runLabel.Visibility = Visibility.Visible;
        }
    }

    private static void ApplyStartText(DependencyObject root, TerminalPalette palette)
    {
        var text = new SolidColorBrush(palette.ForegroundColor);
        var mutedColor = palette.ForegroundColor;
        mutedColor.A = 210;
        var muted = new SolidColorBrush(mutedColor);
        var font = new FontFamily(palette.FontFamily);
        ApplyStartText(root, text, muted, font);
    }

    private static void ApplyStartText(DependencyObject root, Brush text, Brush muted, FontFamily font)
    {
        var count = VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is Button) continue;
            if (child is TextBlock block)
            {
                if (block.Name != "CommandLabel")
                    block.Foreground = block.FontSize <= 13 ? muted : text;
                block.FontFamily = font;
            }
            ApplyStartText(child, text, muted, font);
        }
    }

    public Task EnsureTerminalAsync(CoreWebView2Environment env, EventHandler<CoreWebView2WebMessageReceivedEventArgs> onMessage, KeyEventHandler onKey)
    {
        return _terminalInit ??= InitTerminalAsync(env, onMessage, onKey);
    }

    private async Task InitTerminalAsync(CoreWebView2Environment env, EventHandler<CoreWebView2WebMessageReceivedEventArgs> onMessage, KeyEventHandler onKey)
    {
        await Terminal.EnsureCoreWebView2Async(env);
        if (Terminal.CoreWebView2 is null) return;
        Terminal.CoreWebView2.Settings.AreDefaultContextMenusEnabled = true;
        Terminal.CoreWebView2.Settings.AreDevToolsEnabled = false;
        Terminal.CoreWebView2.Settings.AreBrowserAcceleratorKeysEnabled = false;
        Terminal.CoreWebView2.NewWindowRequested += (_, args) => args.Handled = true;
        Terminal.CoreWebView2.NavigationStarting += (_, args) =>
        {
            if (!args.Uri.StartsWith("https://ncurity.terminal/", StringComparison.OrdinalIgnoreCase))
                args.Cancel = true;
        };
        Terminal.CoreWebView2.SetVirtualHostNameToFolderMapping(
            "ncurity.terminal",
            AppPaths.TerminalAssetDirectory,
            CoreWebView2HostResourceAccessKind.Allow);
        Terminal.CoreWebView2.WebMessageReceived += onMessage;
        Terminal.CoreWebView2.Navigate("https://ncurity.terminal/terminal.html");
        Terminal.KeyDown += onKey;
    }

    public void FocusCommand()
    {
        CommandBox.Focus();
        CommandBox.SelectAll();
    }

    private void RefreshTabs()
    {
        TabStrip.Children.Clear();
        foreach (var tab in _tabs)
        {
            var close = new Button
            {
                Tag = tab.Id,
                Style = (Style)FindResource("TabCloseButton"),
                Visibility = tab.IsActive ? Visibility.Visible : Visibility.Collapsed,
                ToolTip = "탭 닫기",
                Foreground = ContrastBrush(tab.IsActive ? _tabActiveBackground : _tabInactiveBackground),
                Content = new System.Windows.Shapes.Path
                {
                    Data = (Geometry)FindResource("IconClose"),
                    Style = (Style)FindResource("StrokeIcon"),
                    Width = 12,
                    Height = 12,
                    StrokeThickness = 2.4
                }
            };
            System.Windows.Automation.AutomationProperties.SetName(close, "탭 닫기");
            close.Click += (_, e) =>
            {
                e.Handled = true;
                TabCloseRequested?.Invoke(this, tab.Id);
            };

            var title = new TextBlock
            {
                Text = tab.Title,
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = _tabText,
                FontWeight = tab.IsActive ? FontWeights.SemiBold : FontWeights.Normal,
                Margin = new Thickness(0, 0, 8, 0)
            };

            var row = new DockPanel();
            DockPanel.SetDock(close, Dock.Right);
            row.Children.Add(close);
            row.Children.Add(title);

            var border = new Border
            {
                Tag = tab.Id,
                Background = tab.IsActive ? _tabActiveBackground : _tabInactiveBackground,
                BorderBrush = tab.IsActive ? _tabText : _tabBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Margin = new Thickness(0, 0, 8, 0),
                Padding = new Thickness(10, 5, 8, 5),
                Cursor = Cursors.Hand,
                Child = row
            };
            border.MouseEnter += (_, _) => close.Visibility = Visibility.Visible;
            border.MouseLeave += (_, _) =>
            {
                if (!tab.IsActive) close.Visibility = Visibility.Collapsed;
            };
            border.MouseLeftButtonDown += Tab_MouseLeftButtonDown;
            border.MouseRightButtonUp += Tab_MouseRightButtonUp;
            TabStrip.Children.Add(border);
        }
    }

    private void Tab_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: string id }) return;
        var menu = new ContextMenu();
        var undock = new MenuItem { Header = "창으로 분리" };
        undock.Click += (_, _) => UndockRequested?.Invoke(this, id);
        menu.Items.Add(undock);
        menu.PlacementTarget = (UIElement)sender;
        menu.IsOpen = true;
        e.Handled = true;
    }

    private void Tab_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: string id }) return;
        if (e.OriginalSource is DependencyObject source && FindButton(source) is not null) return;
        _dragStart = e.GetPosition(this);
        _dragTabId = id;
        _dragging = false;
        PaneFocused?.Invoke(this, EventArgs.Empty);
        CaptureMouse();
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_dragTabId is null || e.LeftButton != MouseButtonState.Pressed) return;
        var pos = e.GetPosition(this);
        if (!_dragging)
        {
            if (Math.Abs(pos.X - _dragStart.X) < 8 && Math.Abs(pos.Y - _dragStart.Y) < 8) return;
            _dragging = true;
            TabDragStarted?.Invoke(this, EventArgs.Empty);
        }
        TabDragMoved?.Invoke(this, PointToScreen(pos));
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (_dragTabId is null) return;
        var id = _dragTabId;
        var dragged = _dragging;
        _dragTabId = null;
        _dragging = false;
        if (IsMouseCaptured) ReleaseMouseCapture();
        if (dragged)
        {
            TabDragCompleted?.Invoke(this, new TabDragEnd { TabId = id, ScreenPoint = PointToScreen(e.GetPosition(this)) });
            TabDragEnded?.Invoke(this, EventArgs.Empty);
            return;
        }
        TabActivated?.Invoke(this, id);
    }

    public bool ContainsScreenPoint(Point screen)
    {
        if (!IsVisible || ActualWidth <= 0 || ActualHeight <= 0) return false;
        var topLeft = PointToScreen(new Point(0, 0));
        var bottomRight = PointToScreen(new Point(ActualWidth, ActualHeight));
        return screen.X >= topLeft.X && screen.X <= bottomRight.X && screen.Y >= topLeft.Y && screen.Y <= bottomRight.Y;
    }

    public string ZoneAtScreen(Point screen) => ZoneAt(PointFromScreen(screen));

    public void ShowDropPreview(Point screen) => ShowDropHint(ZoneAtScreen(screen));

    public void ClearDropHint() => DropHint.Visibility = Visibility.Collapsed;

    private void Pane_PreviewMouseDown(object sender, MouseButtonEventArgs e) => PaneFocused?.Invoke(this, EventArgs.Empty);

    private void AddTab_Click(object sender, RoutedEventArgs e)
    {
        PaneFocused?.Invoke(this, EventArgs.Empty);
        AddTabRequested?.Invoke(this, EventArgs.Empty);
    }

    private void CloseAll_Click(object sender, RoutedEventArgs e)
    {
        PaneFocused?.Invoke(this, EventArgs.Empty);
        CloseAllRequested?.Invoke(this, EventArgs.Empty);
    }

    private void SplitMenu_Click(object sender, RoutedEventArgs e)
    {
        PaneFocused?.Invoke(this, EventArgs.Empty);
        if (sender is not Button button) return;
        var menu = new ContextMenu();
        var vertical = new MenuItem { Header = "세로 분할" };
        var horizontal = new MenuItem { Header = "가로 분할" };
        vertical.Click += (_, _) => SplitRequested?.Invoke(this, true);
        horizontal.Click += (_, _) => SplitRequested?.Invoke(this, false);
        menu.Items.Add(vertical);
        menu.Items.Add(horizontal);
        menu.PlacementTarget = button;
        menu.IsOpen = true;
    }

    private void RunCommand_Click(object sender, RoutedEventArgs e)
    {
        PaneFocused?.Invoke(this, EventArgs.Empty);
        CommandRequested?.Invoke(this, EventArgs.Empty);
    }

    private void CommandBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        PaneFocused?.Invoke(this, EventArgs.Empty);
        CommandRequested?.Invoke(this, EventArgs.Empty);
    }

    private void Pane_DragOver(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(DragFormat))
        {
            e.Effects = DragDropEffects.None;
            return;
        }
        e.Effects = DragDropEffects.Move;
        e.Handled = true;
        ShowDropHint(ZoneAt(e.GetPosition(this)));
    }

    private void Pane_DragLeave(object sender, DragEventArgs e) => DropHint.Visibility = Visibility.Collapsed;

    private void Pane_Drop(object sender, DragEventArgs e)
    {
        DropHint.Visibility = Visibility.Collapsed;
        if (e.Data.GetData(DragFormat) is not string tabId) return;
        e.Handled = true;
        PaneFocused?.Invoke(this, EventArgs.Empty);
        TabDropped?.Invoke(this, new TabDropInfo { TabId = tabId, Zone = ZoneAt(e.GetPosition(this)) });
    }

    private string ZoneAt(Point point)
    {
        var width = Math.Max(ActualWidth, 1);
        var height = Math.Max(ActualHeight, 1);
        if (point.Y <= TabBar.ActualHeight + 8) return "center";
        if (point.X < width * 0.22) return "left";
        if (point.X > width * 0.78) return "right";
        if (point.Y < height * 0.22) return "top";
        if (point.Y > height * 0.78) return "bottom";
        return "center";
    }

    private void ShowDropHint(string zone)
    {
        DropHint.Visibility = Visibility.Visible;
        DropHint.HorizontalAlignment = HorizontalAlignment.Stretch;
        DropHint.VerticalAlignment = VerticalAlignment.Stretch;
        DropHint.Width = double.NaN;
        DropHint.Height = double.NaN;
        DropHint.Margin = new Thickness(0);
        switch (zone)
        {
            case "left":
                DropHint.HorizontalAlignment = HorizontalAlignment.Left;
                DropHint.Width = Math.Max(40, ActualWidth * 0.5);
                break;
            case "right":
                DropHint.HorizontalAlignment = HorizontalAlignment.Right;
                DropHint.Width = Math.Max(40, ActualWidth * 0.5);
                break;
            case "top":
                DropHint.VerticalAlignment = VerticalAlignment.Top;
                DropHint.Height = Math.Max(40, ActualHeight * 0.5);
                break;
            case "bottom":
                DropHint.VerticalAlignment = VerticalAlignment.Bottom;
                DropHint.Height = Math.Max(40, ActualHeight * 0.5);
                break;
        }
    }

    private static Button? FindButton(DependencyObject? current)
    {
        while (current is not null)
        {
            if (current is Button button) return button;
            current = VisualTreeHelper.GetParent(current);
        }
        return null;
    }
}

internal sealed class PaneTab
{
    public required string Id { get; set; }
    public required string Title { get; set; }
    public ILiveTerminalSession? Session { get; set; }
    public bool IsActive { get; set; }
}

public sealed class TabDropInfo
{
    public required string TabId { get; init; }
    public required string Zone { get; init; }
}

public sealed class TabDragEnd
{
    public required string TabId { get; init; }
    public required Point ScreenPoint { get; init; }
}
