using System;
using System.IO;
using System.Text;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace CampusNet {
public static class LaunchPolicy {
    public static bool ShowWindow(bool smoke,bool background,bool needsCredentials,bool configError,bool needsWelcome) {
        return !smoke && (!background || needsCredentials || configError || needsWelcome);
    }
}
public sealed class Settings {
    public string UserName = "";
    public string ProtectedPassword = "";
    public int IntervalSeconds = 60;
    public bool AcceptedTerms = false;
}
public static class Diagnostics {
    public static readonly string Session=Guid.NewGuid().ToString("N").Substring(0,12);
    public static string Error(Exception error) {
        var details=new StringBuilder();
        string category="UnexpectedException";
        for(int depth=0;error!=null && depth<8;depth++,error=error.InnerException) {
            if(depth>0) details.Append(" -> ");
            details.Append(error.GetType().Name).Append("(0x").Append(error.HResult.ToString("X8")).Append(")");
            if(error is OperationCanceledException) category="TimeoutOrCancelled";
            var web=error as WebException;
            if(web!=null) {
                details.Append(" webStatus=").Append(web.Status);
                if(web.Status==WebExceptionStatus.NameResolutionFailure || web.Status==WebExceptionStatus.ProxyNameResolutionFailure) category="DnsFailure";
                else if(web.Status==WebExceptionStatus.Timeout) category="Timeout";
                else if(web.Status==WebExceptionStatus.ConnectFailure) category="ConnectFailure";
                else if(web.Status==WebExceptionStatus.TrustFailure || web.Status==WebExceptionStatus.SecureChannelFailure) category="TlsFailure";
            }
            var socket=error as System.Net.Sockets.SocketException;
            if(socket!=null) {
                details.Append(" socketError=").Append(socket.SocketErrorCode).Append(" nativeCode=").Append(socket.NativeErrorCode);
                if(socket.SocketErrorCode==System.Net.Sockets.SocketError.AccessDenied) category="AccessDenied";
            }
        }
        return "category="+category+" error="+details;
    }
    public static string Prefix(string check,string stage) { return "session="+Session+" check="+check+" stage="+stage+" "; }
}
public static class Storage {
    static readonly object logLock=new object();
    public static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CampusNetTray");
    public static string ConfigPath { get { return Path.Combine(Folder, "settings.json"); } }
    public static string LogPath { get { return Path.Combine(Folder, "activity.log"); } }
    public static Settings Load() {
        if (!File.Exists(ConfigPath)) return new Settings();
        Settings s = new JavaScriptSerializer().Deserialize<Settings>(File.ReadAllText(ConfigPath, Encoding.UTF8));
        if (s == null) throw new InvalidDataException("配置为空");
        s.IntervalSeconds = Math.Max(30, Math.Min(1800, s.IntervalSeconds));
        return s;
    }
    public static void Save(Settings s) {
        Directory.CreateDirectory(Folder);
        string tmp = ConfigPath + ".tmp";
        File.WriteAllText(tmp, new JavaScriptSerializer().Serialize(s), Encoding.UTF8);
        if (File.Exists(ConfigPath)) File.Replace(tmp, ConfigPath, null); else File.Move(tmp, ConfigPath);
    }
    public static string Protect(string password) {
        return Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(password), null, DataProtectionScope.CurrentUser));
    }
    public static string Unprotect(string value) {
        if (String.IsNullOrEmpty(value)) return "";
        return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(value), null, DataProtectionScope.CurrentUser));
    }
    public static void Log(string message) {
        try {
            WriteLog(LogPath,DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss.fff zzz ")+message,512000);
        } catch { }
    }
    internal static void WriteLog(string path,string line,long limit) {
        lock(logLock) {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            if(File.Exists(path) && new FileInfo(path).Length>=limit) {
                for(int i=3;i>=1;i--) {
                    string source=i==1?path:path+"."+(i-1), target=path+"."+i;
                    if(File.Exists(target)) File.Delete(target);
                    if(File.Exists(source)) File.Move(source,target);
                }
            }
            File.AppendAllText(path,line+Environment.NewLine,Encoding.UTF8);
        }
    }
}
public static class PortalProtocol {
    // jQuery 1.x trim: JavaScript whitespace plus BOM/NBSP. Do not encode UTF-8 before RC4.
    public static string TrimPassword(string text) {
        return System.Text.RegularExpressions.Regex.Replace(text ?? "", @"^[\s\uFEFF\xA0]+|[\s\uFEFF\xA0]+$", "");
    }
    public static string Encrypt(string password, string key) {
        if (String.IsNullOrEmpty(key)) throw new ArgumentException("Empty key");
        string src = TrimPassword(password);
        int[] box = new int[256];
        for (int i=0; i<256; i++) box[i]=i;
        int j=0;
        for (int i=0; i<256; i++) {
            j=(j+box[i]+key[i % key.Length]) % 256;
            int t=box[i]; box[i]=box[j]; box[j]=t;
        }
        int a=0,b=0; StringBuilder result=new StringBuilder();
        foreach (char ch in src) {
            a=(a+1)%256; b=(b+box[a])%256;
            int t=box[a]; box[a]=box[b]; box[b]=t;
            result.Append(((int)ch ^ box[(box[a]+box[b])%256]).ToString("x2"));
        }
        return result.ToString();
    }
    public static Dictionary<string,string> Form(string user, string password, string tag) {
        return new Dictionary<string,string> { {"opr","pwdLogin"}, {"userName",user}, {"pwd",Encrypt(password,tag)}, {"auth_tag",tag}, {"rememberPwd","0"} };
    }
    public static bool IsPortal(Uri uri) { return uri != null && uri.IsAbsoluteUri && uri.Scheme == "http" && uri.Host == "2.2.2.3" && uri.Port == 80; }
    public static bool HasLoginPage(string body) { return body.Contains("password_submitBtn") && body.Contains("onPwdLogin") && body.Contains("password_disclaimer"); }
    public static LoginResult Parse(string body) {
        try {
            var obj=new JavaScriptSerializer().DeserializeObject(body) as Dictionary<string,object>;
            if (obj==null || !obj.ContainsKey("success") || !(obj["success"] is bool)) return new LoginResult(false,true,"认证响应格式未知，请使用网页登录");
            if (!(bool)obj["success"]) return new LoginResult(false,true,"认证被拒绝，请检查账号密码或使用网页登录");
            if (obj.ContainsKey("forms") && obj["forms"] != null) return new LoginResult(false,true,"需要额外认证，请使用网页登录");
            if (obj.ContainsKey("pop") && (Convert.ToString(obj["pop"])=="1" || Convert.ToString(obj["pop"])=="True")) return new LoginResult(false,true,"服务器要求网页保活，请使用网页登录");
            string action=obj.ContainsKey("action") ? Convert.ToString(obj["action"]) : "";
            if (action=="changePwd") return new LoginResult(false,true,"服务器要求修改密码，请使用网页登录");
            if (action!="" && action!="location" && action!="logout") return new LoginResult(false,true,"需要额外网页操作，请使用网页登录");
            return new LoginResult(true,false,"服务器已接受认证");
        } catch { return new LoginResult(false,true,"无法解析认证响应，请使用网页登录"); }
    }
}
public sealed class LoginResult {
    public bool Accepted, StopRetry; public string Message;
    public LoginResult(bool accepted,bool stop,string message) { Accepted=accepted; StopRetry=stop; Message=message; }
}
public enum NetState { Online, NeedLogin, Unknown }
public sealed class ProbeResult {
    public NetState State; public string Message;
    public ProbeResult(NetState state,string message) { State=state; Message=message; }
}
public sealed class PortalClient : IDisposable {
    public const string LoginUrl="http://2.2.2.3/ac_portal/login.php";
    public const string PageUrl="http://2.2.2.3/ac_portal/20210120210326/pc.html";
    readonly HttpClient client;
    readonly Action<string> log;
    public string CheckId="-", ProbePhase="before_login";
    void Trace(string stage,string detail) { log(Diagnostics.Prefix(CheckId,stage)+detail); }
    public PortalClient() : this(Storage.Log) { }
    internal PortalClient(Action<string> logger) {
        log=logger;
        var handler=new HttpClientHandler { UseProxy=false, AllowAutoRedirect=false, UseCookies=true, CookieContainer=new CookieContainer() };
        client=new HttpClient(handler); client.Timeout=TimeSpan.FromSeconds(10);
        client.MaxResponseContentBufferSize=1024*1024;
        client.DefaultRequestHeaders.UserAgent.ParseAdd("CampusNetTray/1.0");
    }
    public static ProbeResult ClassifyProbe(int status, Uri location, string body) {
        return ClassifyProbe(status,location,body,"Microsoft Connect Test");
    }
    static ProbeResult ClassifyProbe(int status, Uri location, string body,string expected) {
        if ((expected!="" && status==200 && body.Trim()==expected) || (expected=="" && status==204 && body.Length==0 && location==null)) return new ProbeResult(NetState.Online,"直连互联网正常");
        if ((status>=300 && status<400 && PortalProtocol.IsPortal(location)) || (status==200 && PortalProtocol.HasLoginPage(body)))
            return new ProbeResult(NetState.NeedLogin,"校园网要求认证");
        return new ProbeResult(NetState.Unknown,"网络状态不明，未自动提交密码");
    }
    async Task<ProbeResult> ProbeOne(string url,string expected) {
        var elapsed=System.Diagnostics.Stopwatch.StartNew();
        string host=new Uri(url).Host;
        Trace("probe","event=start phase="+ProbePhase+" host="+host+" timeoutMs=10000 proxy=false redirects=false");
        try {
            using (var r=await client.GetAsync(url+"?campusnet="+DateTime.UtcNow.Ticks)) {
                string body=await r.Content.ReadAsStringAsync();
                int status=(int)r.StatusCode;
                var result=ClassifyProbe(status,r.Headers.Location,body,expected);
                string reason=result.State==NetState.Online?"ExpectedResponse":result.State==NetState.NeedLogin?(status==200?"PortalPage":"PortalRedirect"):
                    status>=300 && status<400?"UnexpectedRedirect":status>=400?"HttpError":status==200 || status==204?"UnexpectedBody":"UnexpectedStatus";
                Trace("probe","event=response phase="+ProbePhase+" host="+host+" HTTP="+status+" state="+result.State+" reason="+reason+" chars="+body.Length+" redirect="+(r.Headers.Location!=null)+" elapsedMs="+elapsed.ElapsedMilliseconds);
                return result;
            }
        } catch (Exception error) {
            Trace("probe","event=error phase="+ProbePhase+" host="+host+" elapsedMs="+elapsed.ElapsedMilliseconds+" "+Diagnostics.Error(error));
            return new ProbeResult(NetState.Unknown,"联网暂未确认，探测站点可能不可达");
        }
    }
    public async Task<ProbeResult> Probe() {
        var primary=await ProbeOne("http://www.msftconnecttest.com/connecttest.txt","Microsoft Connect Test");
        if(primary.State!=NetState.Unknown) return primary;
        Trace("probe","event=fallback reason=PrimaryUnknown");
        return await ProbeOne("http://connect.rom.miui.com/generate_204","");
    }
    public async Task<LoginResult> Login(Settings settings) {
        if (!settings.AcceptedTerms || String.IsNullOrWhiteSpace(settings.UserName)) { Trace("credentials","event=skip reason=MissingAccountOrTerms"); return new LoginResult(false,true,"请先设置账号并同意校园网条款"); }
        string password;
        try { password=Storage.Unprotect(settings.ProtectedPassword); }
        catch (Exception error) { Trace("credentials","event=error "+Diagnostics.Error(error)); return new LoginResult(false,true,"无法解密本机密码，请重新保存设置"); }
        if (PortalProtocol.TrimPassword(password).Length==0) { Trace("credentials","event=skip reason=MissingPassword"); return new LoginResult(false,true,"请先保存密码"); }
        string stage="portal_page";
        var elapsed=System.Diagnostics.Stopwatch.StartNew();
        try {
            // Read the known page before sending credentials. Never follow an arbitrary redirect.
            Trace(stage,"event=start timeoutMs=10000");
            using (var page=await client.GetAsync(PageUrl)) {
                bool confirmed=page.StatusCode==HttpStatusCode.OK && PortalProtocol.HasLoginPage(await page.Content.ReadAsStringAsync());
                Trace(stage,"event=response HTTP="+(int)page.StatusCode+" confirmed="+confirmed+" elapsedMs="+elapsed.ElapsedMilliseconds);
                if (!confirmed)
                    return new LoginResult(false,false,"未确认认证页面，暂不提交密码");
            }
            stage="auth_submit"; elapsed.Restart(); Trace(stage,"event=start timeoutMs=10000");
            string tag=((long)(DateTime.UtcNow-new DateTime(1970,1,1)).TotalMilliseconds).ToString(System.Globalization.CultureInfo.InvariantCulture);
            using (var req=new HttpRequestMessage(HttpMethod.Post,LoginUrl)) {
                req.Headers.Referrer=new Uri(PageUrl); req.Headers.Add("Origin","http://2.2.2.3"); req.Headers.Add("X-Requested-With","XMLHttpRequest");
                req.Content=new FormUrlEncodedContent(PortalProtocol.Form(settings.UserName,password,tag));
                using (var r=await client.SendAsync(req)) {
                    Trace(stage,"event=response HTTP="+(int)r.StatusCode+" elapsedMs="+elapsed.ElapsedMilliseconds);
                    if (r.StatusCode!=HttpStatusCode.OK) return new LoginResult(false,true,"认证返回异常 HTTP 状态，请使用网页登录确认");
                    stage="auth_parse";
                    var result=PortalProtocol.Parse(await r.Content.ReadAsStringAsync());
                    Trace(stage,"event=result accepted="+result.Accepted+" stopRetry="+result.StopRetry+" message="+result.Message);
                    return result;
                }
            }
        } catch (Exception error) { Trace(stage,"event=error elapsedMs="+elapsed.ElapsedMilliseconds+" "+Diagnostics.Error(error)); return new LoginResult(false,false,"认证服务器不可达或请求超时，稍后重试"); }
        finally { password=null; }
    }
    public void Dispose() { client.Dispose(); }
}
}
