using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using CampusNet;

// Diagnostic entry point only. The build instruments a COPY of Core.cs;
// the released application and its configuration are not changed.
public static class ProbeDiagnostics {
    static readonly StringBuilder report = new StringBuilder();
    static readonly Stopwatch elapsed = new Stopwatch();
    public static void Log(string value) {
        report.AppendLine(value);
        Console.WriteLine(value);
    }
    public static void Request(string url) {
        elapsed.Restart();
        Log("Request: Microsoft Connect Test; unique timestamp query; timeout=10s; proxy=false; redirects=false");
    }
    public static void Response(int status, Uri location, string body) {
        Log("ElapsedMs=" + elapsed.ElapsedMilliseconds + "; HTTP=" + status + "; TextLength=" + body.Length);
        Log("ExactExpectedText=" + (body.Trim() == "Microsoft Connect Test") +
            "; KnownPortalRedirect=" + PortalProtocol.IsPortal(location) +
            "; HasRedirect=" + (location != null) +
            "; KnownPortalBody=" + PortalProtocol.HasLoginPage(body));
        // Do not record response bodies, Location values, cookies, or arbitrary headers.
    }
    public static void Exception(Exception error) {
        Log("ElapsedMs=" + elapsed.ElapsedMilliseconds + "; RequestFailed=true");
        int depth = 0;
        while (error != null && depth++ < 8) {
            string detail = error.GetType().FullName + "; HResult=0x" + error.HResult.ToString("X8");
            var web = error as WebException;
            if (web != null) detail += "; WebStatus=" + web.Status;
            var socket = error as SocketException;
            if (socket != null) detail += "; SocketError=" + socket.SocketErrorCode + "; NativeCode=" + socket.NativeErrorCode;
            Log(detail);
            error = error.InnerException;
        }
        // Exception messages and stack traces may contain local paths or returned URLs.
    }
    static async Task DotNet(PortalClient client, string label) {
        Log(""); Log(label + " @ " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss zzz"));
        ProbeResult result = await client.Probe();
        Log("ProgramState=" + result.State + "; " + result.Message);
    }
    static async Task Curl(bool appUserAgent) {
        Log(""); Log(appUserAgent ? "curl comparison: application User-Agent" : "curl comparison: default User-Agent");
        string url = "http://www.msftconnecttest.com/connecttest.txt?campusnet=" + DateTime.UtcNow.Ticks;
        var info = new ProcessStartInfo("curl.exe",
            "--noproxy \"*\" --max-time 10 --max-filesize 1048576 --silent --show-error --include " +
            (appUserAgent ? "--user-agent \"CampusNetTray/1.0\" " : "") + "\"" + url + "\"");
        info.UseShellExecute = false; info.CreateNoWindow = true;
        info.RedirectStandardOutput = true; info.RedirectStandardError = true;
        var watch = Stopwatch.StartNew();
        try {
            using (var process = Process.Start(info)) {
                Task<string> output = process.StandardOutput.ReadToEndAsync();
                Task<string> errors = process.StandardError.ReadToEndAsync();
                bool exited = await Task.Run(() => process.WaitForExit(15000));
                if (!exited) {
                    process.Kill();
                    await Task.WhenAll(output, errors);
                    Log("curl exceeded diagnostic deadline (15s).");
                    return;
                }
                string raw = await output;
                await errors; // Drain stderr without recording potentially identifying text.
                Log("ElapsedMs=" + watch.ElapsedMilliseconds + "; CurlExitCode=" + process.ExitCode);
                int firstEnd = raw.IndexOf('\n');
                string first = firstEnd < 0 ? raw : raw.Substring(0, firstEnd).Trim();
                string[] parts = first.Split(' ');
                int status;
                if (parts.Length >= 2 && parts[0].StartsWith("HTTP/") && Int32.TryParse(parts[1], out status))
                    Log("HTTP=" + status);
                int boundary = raw.IndexOf("\r\n\r\n", StringComparison.Ordinal);
                int skip = 4;
                if (boundary < 0) { boundary = raw.IndexOf("\n\n", StringComparison.Ordinal); skip = 2; }
                if (boundary >= 0) {
                    string body = raw.Substring(boundary + skip);
                    Log("ExactExpectedText=" + (body.Trim() == "Microsoft Connect Test") +
                        "; KnownPortalBody=" + PortalProtocol.HasLoginPage(body));
                }
            }
        } catch (Exception error) { Exception(error); }
    }
    static async Task Run() {
        using (var client = new PortalClient()) {
            await DotNet(client, "1. Actual application Probe() with diagnostic logging");
            await Curl(true);
            await Curl(false);
            await DotNet(client, "2. Repeat application Probe() with the same client");
        }
        using (var fresh = new PortalClient()) {
            await DotNet(fresh, "3. Application Probe() with a fresh client");
        }
    }
    static void SelfTest() {
        Request("http://example.invalid/?private-value");
        Response(200, null, "Microsoft Connect Test");
        Response(302, new Uri("http://2.2.2.3/ac_portal/?private-value"), "private-body");
        Exception(new System.Net.Http.HttpRequestException("private-message",
            new WebException("private-message", WebExceptionStatus.NameResolutionFailure)));
        string value = report.ToString();
        if (!value.Contains("ExactExpectedText=True") || !value.Contains("KnownPortalRedirect=True") ||
            !value.Contains("NameResolutionFailure") || value.Contains("private-"))
            throw new InvalidOperationException("Diagnostic output self-test failed.");
        Log("SELF-TEST PASS: response classification details, exception chain, and private text omission.");
    }
    static string SaveReport() {
        string name = "network-diagnostic-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + Process.GetCurrentProcess().Id + ".txt";
        try {
            string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, name);
            File.WriteAllText(path, report.ToString(), new UTF8Encoding(true));
            return path;
        } catch (IOException) { }
          catch (UnauthorizedAccessException) { }
        string fallback = Path.Combine(Path.GetTempPath(), name);
        File.WriteAllText(fallback, report.ToString(), new UTF8Encoding(true));
        return fallback;
    }
    public static int Main(string[] args) {
        bool noPause = Array.IndexOf(args, "--no-pause") >= 0;
        Console.OutputEncoding = Encoding.UTF8;
        Log("CampusNet v0.1.7 network diagnostics v1");
        Log("Time=" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss zzz"));
        Log("CLR=" + Environment.Version + "; OSVersionReportedByRuntime=" + Environment.OSVersion.Version + "; Process64Bit=" + Environment.Is64BitProcess);
        Log("HTTP assembly=" + typeof(System.Net.Http.HttpClient).Assembly.GetName().Version +
            "; HTTP file version=" + FileVersionInfo.GetVersionInfo(typeof(System.Net.Http.HttpClient).Assembly.Location).FileVersion);
        Log("仅检测公开联网地址；不读取账号密码，不登录或注销校园网，不修改代理或程序设置。");
        Log("请保持当前网络和代理状态；通常在 60 秒内完成。\n");
        int exitCode = 0;
        try {
            if (Array.IndexOf(args, "--self-test") >= 0) SelfTest();
            else Run().GetAwaiter().GetResult();
        } catch (Exception error) { Exception(error); exitCode = 1; }
        try {
            string path = SaveReport();
            Console.WriteLine("\n诊断结果已保存：\n" + path + "\n请将这个 TXT 文件发回给开发者。");
        } catch (Exception error) {
            Console.WriteLine("无法保存文件：" + error.GetType().Name + "。请复制窗口中的结果。");
            exitCode = 1;
        }
        if (!noPause && !Console.IsInputRedirected) { Console.WriteLine("\n按回车键退出。"); Console.ReadLine(); }
        return exitCode;
    }
}
