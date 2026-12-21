using System.Diagnostics;
using System.Text;
using Phase0;
using Renci.SshNet;

LocalLab.EnsureLocalOnly();
var log = new CheckLog();
var outDir = args.Length > 0 ? args[0] : "/tmp/ncurity-phase0/out";
Directory.CreateDirectory(outDir);
Directory.CreateDirectory(LocalLab.WorkDir);

log.Info($"SSH.NET spike against {LocalLab.Host}:{LocalLab.Port} as {LocalLab.User}");
log.Info($"library=SSH.NET 2026.0.1 license=MIT");

var password = LocalLab.Password;
var before = LocalLab.CountEstablishedToTestPort();
log.Info($"established client sockets to :2222 before connect = {before}");

using var ssh = new SshClient(LocalLab.Host, LocalLab.Port, LocalLab.User, password);
ssh.HostKeyReceived += (_, e) =>
{
    e.CanTrust = true;
    log.Info($"host key {e.HostKeyName} SHA256 accepted for local lab only: {e.FingerPrintSHA256}");
};

try
{
    ssh.Connect();
    log.Expect("sshnet-connect", ssh.IsConnected, "SshClient.Connect succeeded");
}
catch (Exception ex)
{
    log.Fail("sshnet-connect", ex.ToString());
    File.WriteAllText(Path.Combine(outDir, "sshnet.txt"), log.Dump());
    return log.ExitCode;
}

var afterSsh = LocalLab.CountEstablishedToTestPort();
log.Info($"established client sockets after SshClient.Connect = {afterSsh}");
log.Info("sockets after SSH: " + LocalLab.DescribeEstablishedToTestPort());

var cmd = ssh.RunCommand("echo SSHNET_SHELL_OK; whoami; uname -s");
log.Expect("sshnet-exec", cmd.ExitStatus == 0 && cmd.Result.Contains("SSHNET_SHELL_OK"),
    $"exit={cmd.ExitStatus} stdout={cmd.Result.Trim()}");

var korean = ssh.RunCommand("printf '%s\\n' '한글확인-SSH.NET'");
log.Expect("sshnet-utf8-korean-exec", korean.Result.Contains("한글확인-SSH.NET"),
    $"stdout={korean.Result.Trim()}");

// Interactive shell on the first connection
using var shellStream = ssh.CreateShellStream("xterm", 80, 24, 800, 600, 4096);
shellStream.WriteLine("echo SSHNET_PTY_OK");
shellStream.Flush();
var ptyOut = ReadShell(shellStream, TimeSpan.FromSeconds(3));
log.Expect("sshnet-pty-shell", ptyOut.Contains("SSHNET_PTY_OK"), Truncate(ptyOut));

var afterShell = LocalLab.CountEstablishedToTestPort();
log.Info($"established client sockets while shell is open = {afterShell}");

// Public API: SftpClient is a separate client. Measure whether it opens a second TCP connection.
using var sftp = new SftpClient(LocalLab.Host, LocalLab.Port, LocalLab.User, password);
sftp.HostKeyReceived += (_, e) => { e.CanTrust = true; };
try
{
    sftp.Connect();
    var listing = sftp.ListDirectory(".").Select(f => f.Name).ToArray();
    log.Expect("sshnet-sftp-public-connect", sftp.IsConnected, "SftpClient.Connect succeeded via public API");
    log.Info("sftp listing: " + string.Join(", ", listing));
}
catch (Exception ex)
{
    log.Fail("sshnet-sftp-public-connect", ex.ToString());
}

var afterSftp = LocalLab.CountEstablishedToTestPort();
log.Info($"established client sockets after SftpClient.Connect = {afterSftp}");
log.Info("sockets after SFTP: " + LocalLab.DescribeEstablishedToTestPort());
var extraConnections = afterSftp - afterShell;
var reused = extraConnections == 0 && sftp.IsConnected && ssh.IsConnected && afterShell > 0;
if (reused)
{
    log.Pass("sshnet-sftp-same-transport-public-api", "SFTP reused the existing TCP transport");
}
else
{
    log.Fail("sshnet-sftp-same-transport-public-api",
        $"public SftpClient did not reuse one authenticated transport. sockets shell={afterShell} shell+sftp={afterSftp} delta={extraConnections}. Password had to be supplied again to SftpClient.Connect.");
}

// SCP on a third public client
using var scp = new ScpClient(LocalLab.Host, LocalLab.Port, LocalLab.User, password);
scp.HostKeyReceived += (_, e) => { e.CanTrust = true; };
var scpSrc = Path.Combine(LocalLab.WorkDir, "sshnet-scp-src.txt");
var scpDstLocal = Path.Combine(LocalLab.WorkDir, "sshnet-scp-dst.txt");
File.WriteAllText(scpSrc, "sshnet-scp-payload");
try
{
    scp.Connect();
    scp.Upload(new FileInfo(scpSrc), "/tmp/ncurity-phase0-sshnet-scp.txt");
    scp.Download("/tmp/ncurity-phase0-sshnet-scp.txt", new FileInfo(scpDstLocal));
    var payload = File.ReadAllText(scpDstLocal);
    log.Expect("sshnet-scp", payload == "sshnet-scp-payload", $"downloaded='{payload}'");
    ssh.RunCommand("rm -f /tmp/ncurity-phase0-sshnet-scp.txt");
}
catch (Exception ex)
{
    log.Fail("sshnet-scp", ex.ToString());
}

var afterScp = LocalLab.CountEstablishedToTestPort();
log.Info($"established client sockets after ScpClient.Connect = {afterScp}");

// Multiple channels on the SshClient connection: second shell + exec while first shell lives
try
{
    using var shell2 = ssh.CreateShellStream("xterm", 80, 24, 800, 600, 4096);
    shell2.WriteLine("echo SSHNET_PTY2_OK");
    shell2.Flush();
    var pty2 = ReadShell(shell2, TimeSpan.FromSeconds(3));
    var still1 = ssh.RunCommand("echo SSHNET_MULTI_OK");
    log.Expect("sshnet-multiple-channels",
        ptyOut.Contains("SSHNET_PTY_OK") && pty2.Contains("SSHNET_PTY2_OK") && still1.Result.Contains("SSHNET_MULTI_OK"),
        $"pty2={Truncate(pty2)} exec={still1.Result.Trim()} sockets={LocalLab.CountEstablishedToTestPort()}");
}
catch (Exception ex)
{
    log.Fail("sshnet-multiple-channels", ex.ToString());
}

// Close SFTP and confirm shell still works
sftp.Disconnect();
shellStream.WriteLine("echo SSHNET_AFTER_SFTP_CLOSE");
shellStream.Flush();
var afterClose = ReadShell(shellStream, TimeSpan.FromSeconds(3));
log.Expect("sshnet-shell-survives-sftp-close",
    ssh.IsConnected && afterClose.Contains("SSHNET_AFTER_SFTP_CLOSE"),
    Truncate(afterClose));

ssh.Disconnect();
File.WriteAllText(Path.Combine(outDir, "sshnet.txt"), log.Dump());
return log.ExitCode;

static string ReadShell(ShellStream stream, TimeSpan timeout)
{
    var sw = Stopwatch.StartNew();
    var sb = new StringBuilder();
    var buf = new byte[4096];
    while (sw.Elapsed < timeout)
    {
        if (stream.DataAvailable)
        {
            var n = stream.Read(buf, 0, buf.Length);
            if (n > 0) sb.Append(Encoding.UTF8.GetString(buf, 0, n));
            if (sb.ToString().Contains('\n') && sw.ElapsedMilliseconds > 200) break;
        }
        else
        {
            Thread.Sleep(40);
        }
    }
    return sb.ToString();
}

static string Truncate(string s)
{
    s = s.Replace("\r", "\\r").Replace("\n", "\\n");
    return s.Length <= 240 ? s : s[..240] + "...";
}
