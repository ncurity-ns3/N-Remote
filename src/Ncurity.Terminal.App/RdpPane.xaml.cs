using System.Windows.Forms;

namespace Ncurity.Terminal.App;

public partial class RdpPane : System.Windows.Controls.UserControl
{
    private readonly RdpAxHost _ax = new();
    private readonly string _host;
    private readonly int _port;
    private bool _started;

    public RdpPane(string host, int port)
    {
        InitializeComponent();
        _host = host;
        _port = port;
        Host.Child = _ax;
        Loaded += (_, _) => Start();
        StatusText.Text = "RDP  " + host + ":" + port + "  자격 증명은 이 창 안에서 입력합니다.";
    }

    public void Disconnect()
    {
        try
        {
            object? ocx = _ax.GetOcx();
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
            if (!_ax.IsHandleCreated) _ax.CreateControl();
            dynamic ocx = _ax.GetOcx() ?? throw new InvalidOperationException("RDP 컨트롤을 만들지 못했습니다.");
            ocx.Server = _host;
            try { ocx.AdvancedSettings8.RDPPort = _port; } catch { }
            try { ocx.AdvancedSettings2.RDPPort = _port; } catch { }
            ocx.Connect();
            StatusText.Text = "RDP 연결 중  " + _host + ":" + _port;
        }
        catch (Exception ex)
        {
            StatusText.Text = "RDP를 열지 못했습니다: " + ex.Message;
        }
    }

    private sealed class RdpAxHost : AxHost
    {
        public RdpAxHost() : base("3F859AA3-C2D4-4FAA-B0E4-FD0C9C4E5E3A")
        {
        }
    }
}
