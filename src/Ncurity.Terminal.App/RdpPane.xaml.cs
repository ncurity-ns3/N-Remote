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

    private readonly System.Windows.Forms.Panel _panel = new()
    {
        Dock = DockStyle.Fill,
        BackColor = System.Drawing.Color.FromArgb(14, 20, 27)
    };
    private readonly string _host;
    private readonly int _port;
    private readonly string _username;
    private readonly string _password;
    private readonly DispatcherTimer _timeout = new() { Interval = TimeSpan.FromSeconds(45) };
    private RdpAxHost? _ax;
    private RdpEventSink? _sink;
    private IConnectionPoint? _connectionPoint;
    private int _adviseCookie;
    private bool _started;
    private bool _finished;

    public event Action<bool, string>? StartCompleted;
    public event Action<string>? SessionEnded;
    public bool IsConnected { get; private set; }
    private bool _closing;

    public RdpPane(string host, int port, string username, string? password = null)
    {
        InitializeComponent();
        _host = host;
        _port = port;
        _username = username;
        _password = password ?? "";
        Host.Child = _panel;
        Loaded += (_, _) => Dispatcher.BeginInvoke(Start, DispatcherPriority.ApplicationIdle);
        SizeChanged += (_, _) => FitRemoteDisplay();
        _panel.SizeChanged += (_, _) => FitRemoteDisplay();
        _timeout.Tick += (_, _) => OnTimeout();
        StatusText.Text = "RDP  " + host + ":" + port + "  자격 증명은 이 창 안에서 입력합니다.";
    }

    public void Disconnect()
    {
        _closing = true;
        _timeout.Stop();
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
        Unadvise();
        IsConnected = false;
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
            try
            {
                Advise(ocx);
            }
            catch (Exception ex)
            {
                WriteRdpEvidence("RDP event sink skipped: " + ex.Message);
            }
            ocx.Server = _host;
            if (!string.IsNullOrWhiteSpace(_username))
            {
                try { ocx.UserName = _username; } catch { }
            }
            if (!string.IsNullOrEmpty(_password))
            {
                try { ocx.AdvancedSettings2.ClearTextPassword = _password; } catch { }
            }
            TrySetPort(ocx, _port);
            TrySetDesktopSize(ocx);
            TryEnableSmartSizing(ocx);
            TryEnableNla(ocx);
            try { ocx.ColorDepth = 32; } catch { }
            ocx.Connect();
            var connected = 0;
            try { connected = (int)ocx.Connected; } catch { }
            var message = "RDP 연결 중  " + _host + ":" + _port + "  상태 " + connected;
            StatusText.Text = message;
            WriteRdpEvidence("RDP start " + clsid + " " + _host + ":" + _port + " connected=" + connected);
            _timeout.Start();
            var poll = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            poll.Tick += (_, _) =>
            {
                if (_finished)
                {
                    poll.Stop();
                    return;
                }
                try
                {
                    var state = (int)ocx.Connected;
                    if (state == 1)
                    {
                        poll.Stop();
                        FitRemoteDisplay();
                        Finish(true, "RDP 연결됨  " + _host + ":" + _port);
                    }
                    else
                    {
                        StatusText.Text = "RDP 연결 중  " + _host + ":" + _port + "  상태 " + state;
                    }
                }
                catch (Exception ex)
                {
                    poll.Stop();
                    Finish(false, "RDP 상태를 읽지 못했습니다: " + ex.Message);
                }
            };
            poll.Start();
        }
        catch (Exception ex)
        {
            Finish(false, "RDP를 열지 못했습니다: " + ex.Message);
            WriteRdpEvidence(ex.ToString());
        }
    }

    private void Advise(object ocx)
    {
        _sink = new RdpEventSink();
        _sink.Connecting += () => Dispatcher.BeginInvoke(() =>
        {
            StatusText.Text = "RDP 연결 중  " + _host + ":" + _port;
        });
        _sink.Connected += () => Dispatcher.BeginInvoke(() => Finish(true, "RDP 연결됨  " + _host + ":" + _port));
        _sink.LoginComplete += () => Dispatcher.BeginInvoke(() => Finish(true, "RDP 로그인됨  " + _host + ":" + _port));
        _sink.Disconnected += reason => Dispatcher.BeginInvoke(() =>
        {
            var detail = DescribeDisconnect(reason);
            var message = "RDP 연결이 끊어졌습니다: " + detail;
            if (!_finished) Finish(false, message);
            else
            {
                IsConnected = false;
                StatusText.Text = message;
                if (!_closing) SessionEnded?.Invoke(message);
            }
        });
        _sink.FatalError += code => Dispatcher.BeginInvoke(() =>
        {
            var message = "RDP 오류 " + code;
            if (!_finished) Finish(false, message);
            else
            {
                IsConnected = false;
                StatusText.Text = message;
                if (!_closing) SessionEnded?.Invoke(message);
            }
        });
        _sink.LogonError += code => Dispatcher.BeginInvoke(() =>
        {
            StatusText.Text = "RDP 로그온 오류 " + code + ". 자격 증명을 이 창에서 다시 입력하십시오.";
        });

        var container = (IConnectionPointContainer)ocx;
        var iid = typeof(IMsTscAxEvents).GUID;
        container.FindConnectionPoint(ref iid, out _connectionPoint);
        _connectionPoint.Advise(_sink, out _adviseCookie);
    }

    private void Unadvise()
    {
        try
        {
            if (_connectionPoint is not null && _adviseCookie != 0)
                _connectionPoint.Unadvise(_adviseCookie);
        }
        catch
        {
        }
        _adviseCookie = 0;
        _connectionPoint = null;
    }

    private void OnTimeout()
    {
        _timeout.Stop();
        if (_finished || IsConnected) return;
        var state = "unknown";
        try
        {
            dynamic? ocx = _ax?.GetOcx();
            if (ocx is not null) state = Convert.ToString(ocx.Connected) ?? "unknown";
        }
        catch
        {
        }

        if (state == "1")
        {
            Finish(true, "RDP 연결됨  " + _host + ":" + _port);
            return;
        }

        Finish(false, "RDP 연결이 끝나지 않았습니다. 상태 " + state + ". 서버가 응답하지 않거나 자격 증명 창이 뒤에 있을 수 있습니다.");
    }

    private void Finish(bool ok, string message)
    {
        if (_finished && ok == IsConnected) 
        {
            StatusText.Text = message;
            return;
        }
        _timeout.Stop();
        _finished = true;
        IsConnected = ok;
        StatusText.Text = message;
        WriteRdpEvidence(message);
        StartCompleted?.Invoke(ok, message);
    }

    private string DescribeDisconnect(int reason)
    {
        try
        {
            dynamic? ocx = _ax?.GetOcx();
            if (ocx is not null)
            {
                var text = Convert.ToString(ocx.GetErrorDescription((uint)reason, 0u));
                if (!string.IsNullOrWhiteSpace(text)) return text + " (" + reason + ")";
            }
        }
        catch
        {
        }
        return "코드 " + reason;
    }

    private static void TryEnableNla(dynamic ocx)
    {
        try { ocx.AdvancedSettings9.EnableCredSspSupport = true; } catch { }
        try { ocx.AdvancedSettings8.EnableCredSspSupport = true; } catch { }
        try { ocx.AdvancedSettings7.EnableCredSspSupport = true; } catch { }
        try { ocx.AdvancedSettings2.EnableCredSspSupport = true; } catch { }
        try { ocx.AdvancedSettings9.AuthenticationLevel = 2; } catch { }
        try { ocx.AllowPromptingForCredentials = true; } catch { }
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

    private static void TryEnableSmartSizing(dynamic ocx)
    {
        try { ocx.AdvancedSettings9.SmartSizing = true; } catch { }
        try { ocx.AdvancedSettings8.SmartSizing = true; } catch { }
        try { ocx.AdvancedSettings7.SmartSizing = true; } catch { }
        try { ocx.AdvancedSettings2.SmartSizing = true; } catch { }
    }

    private void FitRemoteDisplay()
    {
        try
        {
            dynamic? ocx = _ax?.GetOcx();
            if (ocx is null) return;
            TryEnableSmartSizing(ocx);
            var width = Math.Max(640, _panel.ClientSize.Width);
            var height = Math.Max(480, _panel.ClientSize.Height);
            if (width < 200 || height < 200) return;
            try { ocx.DesktopWidth = width; } catch { }
            try { ocx.DesktopHeight = height; } catch { }
            if ((int)ocx.Connected != 1) return;
            try
            {
                ocx.UpdateSessionDisplaySettings((uint)width, (uint)height, (uint)width, (uint)height, 0u, 100u, 100u);
            }
            catch
            {
            }
        }
        catch
        {
        }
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
