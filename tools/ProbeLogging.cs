using System;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using CampusNet;

// Used only by the logging build; never makes requests or changes settings.
public static class ProbeDiagnostics {
    static readonly Stopwatch elapsed = new Stopwatch();
    public static void Request(string unused) { elapsed.Restart(); }
    public static void Response(int status, Uri location, string body) {
        Storage.Log("联网探测 HTTP=" + status + "; elapsedMs=" + elapsed.ElapsedMilliseconds +
            "; exactText=" + (body.Trim() == "Microsoft Connect Test") +
            "; chars=" + body.Length + "; redirect=" + (location != null) +
            "; knownPortalRedirect=" + PortalProtocol.IsPortal(location) +
            "; knownPortalBody=" + PortalProtocol.HasLoginPage(body));
    }
    public static string Describe(Exception error) {
        var result = new StringBuilder();
        int depth = 0;
        while (error != null && depth++ < 8) {
            if (result.Length != 0) result.Append(" -> ");
            result.Append(error.GetType().Name).Append("(0x").Append(error.HResult.ToString("X8")).Append(")");
            var web = error as WebException;
            if (web != null) result.Append(" WebStatus=").Append(web.Status);
            var socket = error as SocketException;
            if (socket != null) result.Append(" SocketError=").Append(socket.SocketErrorCode).Append(" Code=").Append(socket.NativeErrorCode);
            error = error.InnerException;
        }
        return result.ToString();
    }
    public static void Exception(Exception error) {
        // Never include exception messages, URLs, bodies, credentials, or cookies.
        Storage.Log("联网探测异常 elapsedMs=" + elapsed.ElapsedMilliseconds + "; " + Describe(error));
    }
}
