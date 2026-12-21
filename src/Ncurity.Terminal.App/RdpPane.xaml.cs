using System.IO;
using System.Windows;
using System.Windows.Forms;
using System.Windows.Threading;

namespace Ncurity.Terminal.App;

public partial class RdpPane : System.Windows.Controls.UserControl
{
    private readonly System.Windows.Forms.Panel _panel = new() { Dock = DockStyle.Fill };
    private readonly string _host;
    private readonly int _port;
    private RdpAxHost? _ax;
    private bool _started;

    public RdpPane(string host, int port)
    {
        InitializeComponent();
        _host = host;
        _port = port;
        Host.Child = _panel;
        Loaded += (_, _) => Dispatcher.BeginInvoke(Start, DispatcherPriority.ApplicationIdle);
        StatusText.Text = "RDP  " + host + ":" + port + "  자격 증명은 이 창 안에서 입력합니다.";
    }

    public void Disconnect()
    {
        try
        {
            object? ocx = _ax?.GetOcx();
            if (ocx is null) return;
            dynamic client = ocx;
            if (client.Connected != 0) client.Disconnect();
        }
        catch
        {
        }
    }

    private void Start()
    {
        if (_started) return;
        _started = true;
        try
        {
            _ax = new RdpAxHost { Dock = DockStyle.Fill };
            _panel.Controls.Add(_ax);
            if (!_ax.IsHandleCreated) _ax.CreateControl();
            dynamic ocx = _ax.GetOcx() ?? throw new InvalidOperationException("RDP 컨트롤을 만들지 못했습니다.");
            ocx.Server = _host;
            TrySetPort(ocx, _port);
            TrySetDesktopSize(ocx);
            ocx.Connect();
            StatusText.Text = "RDP 연결 중  " + _host + ":" + _port;
            WriteRdpEvidence("RDP start " + _host + ":" + _port);
        }
        catch (Exception ex)
        {
            StatusText.Text = "RDP를 열지 못했습니다: " + ex.Message;
            WriteRdpEvidence(ex.ToString());
        }
    }

    private void TrySetDesktopSize(dynamic ocx)
    {
        var width = Math.Max(800, _panel.ClientSize.Width);
        var height = Math.Max(600, _panel.ClientSize.Height);
        try { ocx.DesktopWidth = width; } catch { }
        try { ocx.DesktopHeight = height; } catch { }
    }

    private static void TrySetPort(dynamic ocx, int port)
    {
        try { ocx.AdvancedSettings8.RDPPort = port; } catch { }
        try { ocx.AdvancedSettings2.RDPPort = port; } catch { }
    }

    private static void WriteRdpEvidence(string content)
    {
        try
        {
            Directory.CreateDirectory(AppPaths.EvidenceDirectory);
            File.WriteAllText(Path.Combine(AppPaths.EvidenceDirectory, "rdp-embed.txt"), content);
        }
        catch
        {
        }
    }

    private sealed class RdpAxHost : AxHost
    {
        public RdpAxHost() : base("3F859AA3-C2D4-4FAA-B0E4-FD0C9C4E5E3A")
        {
        }
    }
}
