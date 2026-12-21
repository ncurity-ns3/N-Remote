using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Forms;
using System.Windows.Threading;

namespace Ncurity.Terminal.App;

public partial class RdpPane : System.Windows.Controls.UserControl
{
    private static readonly string[] CandidateClsids =
    [
        "1DF7C823-B2D4-4B54-975A-F2AC5D7CF8B8",
        "A0C63C30-F08D-4AB4-907C-34905D770C7D",
        "8B918B82-7985-4C24-89DF-C33AD2BBFBCD",
        "A3BC03A0-041D-42E3-AD22-882B7865C9C5",
        "3F859AA3-C2D4-4FAA-B0E4-FD0C9C4E5E3A"
    ];

    private readonly System.Windows.Forms.Panel _panel = new() { Dock = DockStyle.Fill };
    private readonly string _host;
    private readonly int _port;
    private RdpAxHost? _ax;
    private bool _started;

    public event Action<bool, string>? StartCompleted;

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
            var clsid = ResolveClsid();
            _ax = new RdpAxHost(clsid) { Dock = DockStyle.Fill };
            _panel.Controls.Add(_ax);
            if (!_ax.IsHandleCreated) _ax.CreateControl();
            dynamic ocx = _ax.GetOcx() ?? throw new InvalidOperationException("RDP 컨트롤을 만들지 못했습니다.");
            ocx.Server = _host;
            TrySetPort(ocx, _port);
            TrySetDesktopSize(ocx);
            ocx.Connect();
            var message = "RDP 연결 중  " + _host + ":" + _port;
            StatusText.Text = message;
            WriteRdpEvidence("RDP start " + clsid + " " + _host + ":" + _port);
            StartCompleted?.Invoke(true, message);
        }
        catch (Exception ex)
        {
            var message = "RDP를 열지 못했습니다: " + ex.Message;
            StatusText.Text = message;
            WriteRdpEvidence(ex.ToString());
            StartCompleted?.Invoke(false, message);
        }
    }

    private static string ResolveClsid()
    {
        foreach (var clsid in CandidateClsids)
        {
            try
            {
                var type = Type.GetTypeFromCLSID(Guid.Parse(clsid), throwOnError: true);
                if (type is null) continue;
                var instance = Activator.CreateInstance(type);
                if (instance is null) continue;
                Marshal.FinalReleaseComObject(instance);
                return clsid;
            }
            catch
            {
            }
        }

        throw new InvalidOperationException("이 PC에서 사용할 수 있는 RDP 컨트롤을 찾지 못했습니다.");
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
        try { ocx.AdvancedSettings9.RDPPort = port; } catch { }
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
        public RdpAxHost(string clsid) : base(clsid)
        {
        }
    }
}
