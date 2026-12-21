using Ncurity.Terminal;

namespace Ncurity.Terminal.App;

internal static class SessionDetail
{
    public static string Format(SessionProfile session) => session.Protocol switch
    {
        SessionProtocol.Serial => session.SerialPort + "  " + session.BaudRate,
        SessionProtocol.Rdp => "RDP  " + session.Host + ":" + session.Port,
        SessionProtocol.Sftp => "SFTP  " + session.Username + "@" + session.Host + ":" + session.Port,
        _ => "SSH  " + session.Username + "@" + session.Host + ":" + session.Port
    };
}
