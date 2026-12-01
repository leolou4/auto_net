using System;
using System.Net.Http;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using System.Reflection;
using CampusNet;
class Tests {
    sealed class AuthHandler : HttpMessageHandler {
        readonly int mode;
        public AuthHandler(int value) { mode=value; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token) {
            if((mode==0 && request.Method==HttpMethod.Get) || (mode==1 && request.Method==HttpMethod.Post)) {
                var failed=new TaskCompletionSource<HttpResponseMessage>();
                failed.SetException(new HttpRequestException("SECRET",new WebException("SECRET",WebExceptionStatus.ConnectFailure)));
                return failed.Task;
            }
            if(request.Method==HttpMethod.Get) return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content=new StringContent("password_submitBtn onPwdLogin password_disclaimer SECRET") });
            return Task.FromResult(new HttpResponseMessage(mode==2?HttpStatusCode.Forbidden:HttpStatusCode.OK) { Content=new StringContent("{\"success\":false,\"msg\":\"SECRET\"}") });
        }
    }
    static void AuthLogging(int mode,string expected) {
        var records=new System.Collections.Generic.List<string>();
        using(var portal=new PortalClient(records.Add)) {
            portal.CheckId="42";
            var field=typeof(PortalClient).GetField("client",BindingFlags.Instance|BindingFlags.NonPublic);
            ((HttpClient)field.GetValue(portal)).Dispose(); field.SetValue(portal,new HttpClient(new AuthHandler(mode)));
            var result=portal.Login(new Settings { UserName="SECRET",ProtectedPassword=Storage.Protect("SECRET"),AcceptedTerms=true }).GetAwaiter().GetResult();
            string logs=String.Join("\n",records);
            Check(!result.Accepted && logs.Contains(expected),"authentication failure records correct stage "+mode);
            Check(!logs.Contains("SECRET") && records.TrueForAll(x=>x.Contains("check=42")),"authentication logs retain correlation without secrets "+mode);
        }
    }
    sealed class ProbeHandler : HttpMessageHandler {
        public int Calls;
        readonly int mode;
        public ProbeHandler(int value) { mode=value; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token) {
            Calls++;
            if (request.Method!=HttpMethod.Get) throw new Exception("probe must not submit credentials");
            if (mode==2) { var redirect=new HttpResponseMessage(HttpStatusCode.Redirect); redirect.Headers.Location=new Uri("http://2.2.2.3/ac_portal/"); redirect.Content=new StringContent(""); return Task.FromResult(redirect); }
            if (Calls==1 || mode==1) { var failed=new TaskCompletionSource<HttpResponseMessage>(); failed.SetException(new TaskCanceledException()); return failed.Task; }
            if (request.RequestUri.Host!="connect.rom.miui.com") throw new Exception("unexpected fallback host");
            return Task.FromResult(new HttpResponseMessage(mode==4?HttpStatusCode.OK:HttpStatusCode.NoContent) { Content=new StringContent(mode==3?"unexpected":"") });
        }
    }
    static void ProbeFallback(int mode,NetState expected,int requests,string label) {
        var records=new System.Collections.Generic.List<string>();
        using(var portal=new PortalClient(records.Add)) {
            var field=typeof(PortalClient).GetField("client",BindingFlags.Instance|BindingFlags.NonPublic);
            ((HttpClient)field.GetValue(portal)).Dispose();
            var handler=new ProbeHandler(mode); field.SetValue(portal,new HttpClient(handler));
            var result=portal.Probe().GetAwaiter().GetResult();
            Check(result.State==expected && handler.Calls==requests,label);
            Check(records.Exists(x=>x.Contains("stage=probe") && x.Contains("check=")),"probe logs identify stage and check");
            if(mode==3) Check(records.Exists(x=>x.Contains("reason=UnexpectedBody")),"invalid response has a diagnostic reason");
        }
    }
    static int count;
    static void Check(bool ok,string name) { if(!ok) throw new Exception("FAIL: "+name); count++; Console.WriteLine("PASS: "+name); }
    static void Main() { try { Run(); } catch(Exception error) { Console.WriteLine(error.Message); Environment.ExitCode=1; } }
    static void Run() {
        AuthLogging(0,"stage=portal_page event=error");
        AuthLogging(1,"stage=auth_submit event=error");
        AuthLogging(2,"stage=auth_submit event=response HTTP=403");
        AuthLogging(3,"stage=auth_parse event=result accepted=False");
        string safe=Diagnostics.Error(new HttpRequestException("SECRET response",new WebException("SECRET URL",WebExceptionStatus.NameResolutionFailure)));
        Check(safe.Contains("category=DnsFailure") && !safe.Contains("SECRET"),"DNS classification omits raw private exception messages");
        Check(Diagnostics.Error(new System.Net.Sockets.SocketException(10013)).Contains("category=AccessDenied"),"socket access denied is distinguished");
        Check(Diagnostics.Error(new TaskCanceledException()).Contains("TimeoutOrCancelled"),"cancellation does not invent a precise network phase");
        string logDir=System.IO.Path.GetFullPath("artifacts/log-test-"+Guid.NewGuid().ToString("N"));
        string logPath=System.IO.Path.Combine(logDir,"activity.log");
        Storage.WriteLog(logPath,"first",1); Storage.WriteLog(logPath,"second",1); Storage.WriteLog(logPath,"third",1); Storage.WriteLog(logPath,"fourth",1); Storage.WriteLog(logPath,"fifth",1);
        Check(System.IO.File.ReadAllText(logPath).Contains("fifth") && System.IO.File.ReadAllText(logPath+".1").Contains("fourth") && System.IO.File.ReadAllText(logPath+".3").Contains("second"),"rotation preserves three prior logs in order");
        ProbeFallback(0,NetState.Online,2,"primary timeout falls back to verified empty 204 response");
        ProbeFallback(1,NetState.Unknown,2,"both probes fail without claiming offline or authenticating");
        ProbeFallback(2,NetState.NeedLogin,1,"known portal response retains login behavior");
        ProbeFallback(3,NetState.Unknown,2,"unexpected fallback body never establishes connectivity");
        ProbeFallback(4,NetState.Unknown,2,"empty 200 fallback response never establishes connectivity");
        Check(LaunchPolicy.ShowWindow(false,false,false,false,false),"manual launch always opens settings");
        Check(!LaunchPolicy.ShowWindow(false,true,false,false,false),"configured auto start stays in tray");
        Check(LaunchPolicy.ShowWindow(false,true,true,false,false),"missing credentials opens setup");
        Check(LaunchPolicy.ShowWindow(false,true,false,true,false),"broken config opens setup");
        Check(LaunchPolicy.ShowWindow(false,true,false,false,true),"first use opens welcome");
        Check(!LaunchPolicy.ShowWindow(true,false,true,true,true),"smoke mode skips onboarding");
        Check(PortalProtocol.Encrypt("Plaintext","Key")=="bbf316e8d940af0ad3","RC4 known vector");
        Check(PortalProtocol.Encrypt(" \tPlaintext\uFEFF","Key")=="bbf316e8d940af0ad3","portal whitespace trim");
        foreach(string row in System.IO.File.ReadAllLines("tests/fixtures.tsv")) {
            string[] p=row.Split('\t'); string password=System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(p[0]));
            Check(PortalProtocol.Encrypt(password,p[1])==p[2],"original browser JS parity "+count);
        }
        Check(!PortalProtocol.Parse("<html>wrong</html>").Accepted,"HTML is not success");
        Check(!PortalProtocol.Parse("{\"success\":\"false\"}").Accepted,"string false is not success");
        Check(PortalProtocol.Parse("{\"success\":false,\"msg\":\"secret\"}").StopRetry,"rejection stops retries");
        Check(!PortalProtocol.Parse("{\"success\":false,\"msg\":\"secret\"}").Message.Contains("secret"),"no response secrets in logs");
        Check(PortalProtocol.Parse("{\"success\":true,\"action\":\"location\"}").Accepted,"normal response");
        Check(!PortalProtocol.Parse("{\"success\":true,\"action\":\"changePwd\"}").Accepted,"forced password change");
        Check(!PortalProtocol.Parse("{\"success\":true,\"forms\":{}}").Accepted,"third party auth");
        Check(!PortalProtocol.Parse("{\"success\":true,\"pop\":1}").Accepted,"unsupported heartbeat");
        Check(PortalClient.ClassifyProbe(200,null,"Microsoft Connect Test").State==NetState.Online,"online exact body");
        Check(PortalClient.ClassifyProbe(200,null,"Login").State==NetState.Unknown,"unknown body never auto authenticates");
        Check(PortalClient.ClassifyProbe(302,new Uri("http://2.2.2.3/ac_portal/"),"").State==NetState.NeedLogin,"portal redirect");
        Check(PortalClient.ClassifyProbe(302,new Uri("http://example.com/"),"").State==NetState.Unknown,"foreign redirect ignored");
        Check(PortalClient.ClassifyProbe(503,null,"password_submitBtn onPwdLogin password_disclaimer").State==NetState.Unknown,"HTTP error never auth");
        string protectedValue=Storage.Protect("sample-test-password");
        Check(!protectedValue.Contains("sample-test-password") && Storage.Unprotect(protectedValue)=="sample-test-password","DPAPI roundtrip");
        var form=PortalProtocol.Form("a+b&c=中文","demo","1792318367546");
        string body=new FormUrlEncodedContent(form).ReadAsStringAsync().Result;
        Check(body.Contains("a%2Bb%26c%3D") && !body.Contains("demo"),"form escapes username and excludes plaintext");
        Console.WriteLine("All "+count+" checks passed.");
    }
}
