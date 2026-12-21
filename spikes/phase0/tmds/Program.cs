using System.Diagnostics;
using System.Text;
using Phase0;
using Tmds.Ssh;

LocalLab.EnsureLocalOnly();
var log = new CheckLog();
var outDir = args.Length > 0 ? args[0] : "/tmp/ncurity-phase0/out";
Directory.CreateDirectory(outDir);
Directory.CreateDirectory(LocalLab.WorkDir);

log.Info($"Tmds.Ssh spike against {LocalLab.Host}:{LocalLab.Port} as {LocalLab.User}");
log.Info("library=Tmds.Ssh 0.90.1 license=MIT");

var settings = new SshClientSettings($"{LocalLab.User}@{LocalLab.Host}:{LocalLab.Port}")
{
    Credentials =
    [
        new PasswordCredential(LocalLab.Password),
        new PrivateKeyCredential(LocalLab.KeyPath)
    ],
    UserKnownHostsFilePaths = [],
    HostAuthentication = (ctx, _) =>
    {
        log.Info($"host key {ctx.ConnectionInfo.ServerKey.Key.Type} SHA256={ctx.ConnectionInfo.ServerKey.Key.SHA256FingerPrint} accepted for local lab only");
        return ValueTask.FromResult(true);
    },
    AutoReconnect = false
};

var before = LocalLab.CountEstablishedToTestPort();
log.Info($"established client sockets to :2222 before connect = {before}");

using var client = new SshClient(settings);
try
{
    await client.ConnectAsync();
    log.Pass("tmds-connect", "SshClient.ConnectAsync succeeded");
}
catch (Exception ex)
{
    log.Fail("tmds-connect", ex.ToString());
    File.WriteAllText(Path.Combine(outDir, "tmds.txt"), log.Dump());
    return log.ExitCode;
}

var afterConnect = LocalLab.CountEstablishedToTestPort();
log.Info($"established client sockets after ConnectAsync = {afterConnect}");
log.Info("sockets after connect: " + LocalLab.DescribeEstablishedToTestPort());
log.Expect("tmds-single-tcp-after-auth", afterConnect - before == 1,
    $"delta sockets={afterConnect - before}");

using (var exec = await client.ExecuteAsync("echo TMDS_EXEC_OK; whoami"))
{
    var (stdout, stderr) = await exec.ReadToEndAsStringAsync();
    var exit = await exec.GetExitCodeAsync();
    log.Expect("tmds-exec", exit == 0 && stdout.Contains("TMDS_EXEC_OK"),
        $"exit={exit} stdout={stdout.Trim()} stderr={stderr.Trim()}");
}

using (var korean = await client.ExecuteAsync("printf '%s\\n' '한글확인-Tmds'"))
{
    var (stdout, _) = await korean.ReadToEndAsStringAsync();
    log.Expect("tmds-utf8-korean-exec", stdout.Contains("한글확인-Tmds"), $"stdout={stdout.Trim()}");
}

var shellOptions = new ExecuteOptions
{
    AllocateTerminal = true,
    TerminalType = "xterm",
    TerminalSize = new TerminalSize(80, 24)
};
using var shell = await client.ExecuteShellAsync(shellOptions);
log.Expect("tmds-pty-allocated", shell.HasTerminal, $"HasTerminal={shell.HasTerminal}");
await shell.WriteLineAsync("echo TMDS_PTY_OK");
var ptyText = await ReadUntilAsync(shell, "TMDS_PTY_OK", TimeSpan.FromSeconds(4));
log.Expect("tmds-pty-shell", ptyText.Contains("TMDS_PTY_OK"), Truncate(ptyText));

var socketsWithShell = LocalLab.CountEstablishedToTestPort();
log.Info($"established client sockets while shell is open = {socketsWithShell}");

SftpClient? sftp = null;
try
{
    sftp = await client.OpenSftpClientAsync();
    var names = new List<string>();
    await foreach (var entry in sftp.GetDirectoryEntriesAsync(".", (ref SftpFileEntry e) => e.FileName.ToString()))
    {
        names.Add(entry);
    }
    log.Pass("tmds-sftp-open-on-existing-client", "OpenSftpClientAsync succeeded: " + string.Join(", ", names));
}
catch (Exception ex)
{
    log.Fail("tmds-sftp-open-on-existing-client", ex.ToString());
}

var socketsWithSftp = LocalLab.CountEstablishedToTestPort();
log.Info($"established client sockets while shell+SFTP are open = {socketsWithSftp}");
log.Info("sockets shell+sftp: " + LocalLab.DescribeEstablishedToTestPort());
log.Expect("tmds-sftp-same-transport",
    sftp is not null && socketsWithSftp == socketsWithShell && socketsWithSftp - before == 1,
    $"sockets before={before} shell={socketsWithShell} shell+sftp={socketsWithSftp}");

if (sftp is not null)
{
    var remoteDir = "/tmp/ncurity-phase0-tmds-sftp";
    var remoteFile = remoteDir + "/move-src.txt";
    var remoteMoved = remoteDir + "/moved.txt";
    var localSrc = Path.Combine(LocalLab.WorkDir, "tmds-upload.txt");
    var localDst = Path.Combine(LocalLab.WorkDir, "tmds-download.txt");
    File.WriteAllText(localSrc, "tmds-sftp-payload-한글");
    try
    {
        try { await sftp.DeleteDirectoryAsync(remoteDir, recursive: true); } catch { /* first run */ }
        await sftp.CreateDirectoryAsync(remoteDir, createParents: true);
        await sftp.UploadFileAsync(localSrc, remoteFile);
        await sftp.DownloadFileAsync(remoteFile, localDst, overwrite: true);
        var downloaded = File.ReadAllText(localDst);
        log.Expect("tmds-sftp-upload-download", downloaded == "tmds-sftp-payload-한글", $"downloaded='{downloaded}'");

        // Same-directory rename is the protocol primitive for a same-filesystem drag-move.
        await sftp.RenameAsync(remoteFile, remoteMoved);
        FileEntryAttributes? srcAttrs = null;
        var srcGone = false;
        try
        {
            srcAttrs = await sftp.GetAttributesAsync(remoteFile);
            srcGone = srcAttrs is null;
        }
        catch
        {
            srcGone = true;
        }
        var movedAttrs = await sftp.GetAttributesAsync(remoteMoved);
        var movedLength = movedAttrs?.Length ?? 0;
        log.Expect("tmds-sftp-rename-move", srcGone && movedLength > 0,
            $"source gone={srcGone} dest length={movedLength}");
        await sftp.DeleteDirectoryAsync(remoteDir, recursive: true);
    }
    catch (Exception ex)
    {
        log.Fail("tmds-sftp-upload-download", ex.ToString());
    }
}

// Second shell channel while first shell and SFTP stay open
try
{
    using var shell2 = await client.ExecuteShellAsync(shellOptions);
    await shell2.WriteLineAsync("echo TMDS_PTY2_OK");
    var pty2 = await ReadUntilAsync(shell2, "TMDS_PTY2_OK", TimeSpan.FromSeconds(4));
    using var exec2 = await client.ExecuteAsync("echo TMDS_MULTI_OK");
    var (stdout2, _) = await exec2.ReadToEndAsStringAsync();
    var socketsMulti = LocalLab.CountEstablishedToTestPort();
    log.Expect("tmds-multiple-channels",
        pty2.Contains("TMDS_PTY2_OK") && stdout2.Contains("TMDS_MULTI_OK") && socketsMulti - before == 1,
        $"pty2={Truncate(pty2)} exec={stdout2.Trim()} sockets={socketsMulti}");
    await shell2.WriteLineAsync("exit");
}
catch (Exception ex)
{
    log.Fail("tmds-multiple-channels", ex.ToString());
}

// Close SFTP, shell must stay up
sftp?.Dispose();
await shell.WriteLineAsync("echo TMDS_AFTER_SFTP_CLOSE");
var afterClose = await ReadUntilAsync(shell, "TMDS_AFTER_SFTP_CLOSE", TimeSpan.FromSeconds(4));
var socketsAfterSftpClose = LocalLab.CountEstablishedToTestPort();
log.Expect("tmds-shell-survives-sftp-close",
    afterClose.Contains("TMDS_AFTER_SFTP_CLOSE") && socketsAfterSftpClose - before == 1,
    $"{Truncate(afterClose)} sockets={socketsAfterSftpClose}");

// SCP is not a first-class Tmds.Ssh API. Probe a sink/source transfer on an exec channel
// of the same authenticated connection. This does not implement SSH crypto.
try
{
    var socketsBeforeScp = LocalLab.CountEstablishedToTestPort();
    var payload = "tmds-scp-payload";
    var remoteScp = "/tmp/ncurity-phase0-tmds-scp.txt";
    await ScpUploadAsync(client, remoteScp, payload);
    var downloaded = await ScpDownloadAsync(client, remoteScp);
    using var rm = await client.ExecuteAsync("rm -f " + remoteScp);
    await rm.ReadToEndAsStringAsync();
    var socketsAfterScp = LocalLab.CountEstablishedToTestPort();
    log.Expect("tmds-scp-via-exec-same-transport",
        downloaded == payload && socketsAfterScp == socketsBeforeScp,
        $"downloaded='{downloaded}' sockets before={socketsBeforeScp} after={socketsAfterScp}");
}
catch (Exception ex)
{
    log.Fail("tmds-scp-via-exec-same-transport", ex.ToString());
}

await shell.WriteLineAsync("exit");
File.WriteAllText(Path.Combine(outDir, "tmds.txt"), log.Dump());
return log.ExitCode;

static async Task<string> ReadUntilAsync(RemoteProcess process, string token, TimeSpan timeout)
{
    using var cts = new CancellationTokenSource(timeout);
    var sb = new StringBuilder();
    var buf = new byte[4096];
    try
    {
        while (!cts.IsCancellationRequested)
        {
            var (eof, n) = await process.ReadAsync(buf, null, cts.Token);
            if (n > 0) sb.Append(Encoding.UTF8.GetString(buf, 0, n));
            if (sb.ToString().Contains(token) || eof) break;
        }
    }
    catch (OperationCanceledException)
    {
    }
    return sb.ToString();
}

static string Truncate(string s)
{
    s = s.Replace("\r", "\\r").Replace("\n", "\\n");
    return s.Length <= 240 ? s : s[..240] + "...";
}

static async Task ScpUploadAsync(SshClient client, string remotePath, string payload)
{
    using var proc = await client.ExecuteAsync($"scp -t {remotePath}");
    await ReadScpAckAsync(proc);
    var header = $"C0644 {Encoding.UTF8.GetByteCount(payload)} {Path.GetFileName(remotePath)}\n";
    await proc.WriteAsync(Encoding.ASCII.GetBytes(header));
    await ReadScpAckAsync(proc);
    await proc.WriteAsync(Encoding.UTF8.GetBytes(payload));
    await proc.WriteAsync(new byte[] { 0 });
    await ReadScpAckAsync(proc);
    proc.WriteEof();
    await proc.GetExitCodeAsync();
}

static async Task<string> ScpDownloadAsync(SshClient client, string remotePath)
{
    using var proc = await client.ExecuteAsync($"scp -f {remotePath}");
    await proc.WriteAsync(new byte[] { 0 });
    var header = await ReadScpLineAsync(proc);
    if (!header.StartsWith('C')) throw new InvalidOperationException("unexpected scp header: " + header);
    var parts = header.Split(' ', 3);
    var size = int.Parse(parts[1]);
    await proc.WriteAsync(new byte[] { 0 });
    var buf = new byte[size];
    var read = 0;
    while (read < size)
    {
        var (_, n) = await proc.ReadAsync(buf.AsMemory(read), null);
        if (n <= 0) break;
        read += n;
    }
    var ack = new byte[1];
    _ = await proc.ReadAsync(ack, null);
    await proc.WriteAsync(new byte[] { 0 });
    proc.WriteEof();
    await proc.GetExitCodeAsync();
    return Encoding.UTF8.GetString(buf, 0, read);
}

static async Task ReadScpAckAsync(RemoteProcess proc)
{
    var buf = new byte[1];
    var (_, n) = await proc.ReadAsync(buf, null);
    if (n <= 0 || buf[0] != 0)
    {
        throw new InvalidOperationException("scp ack failed: " + (n <= 0 ? "eof" : buf[0].ToString()));
    }
}

static async Task<string> ReadScpLineAsync(RemoteProcess proc)
{
    var bytes = new List<byte>();
    var buf = new byte[1];
    while (true)
    {
        var (_, n) = await proc.ReadAsync(buf, null);
        if (n <= 0) break;
        if (buf[0] == (byte)'\n') break;
        bytes.Add(buf[0]);
    }
    return Encoding.ASCII.GetString(bytes.ToArray());
}
