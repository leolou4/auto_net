using System;
using System.Drawing;
using System.Windows.Forms;
using System.Threading;
using System.IO;
using System.Diagnostics;
using Microsoft.Win32;
using System.Runtime.InteropServices;

namespace CampusNet {
static class Program {
    [STAThread] static void Main(string[] args) {
        bool first;
        using (var mutex=new Mutex(true,"Local\\CampusNetTray_"+Environment.UserName+(Array.IndexOf(args,"--smoke-test")>=0?"_Preview":""),out first)) {
            if (!first) {
                if (Array.IndexOf(args,"--background")<0) {
                    try { using(var signal=EventWaitHandle.OpenExisting("Local\\CampusNetTray_Show_"+Environment.UserName)) signal.Set(); }
                    catch { MessageBox.Show("程序已在运行，请双击右下角托盘图标打开设置。","高研院校园网自动登录助手"); }
                }
                return;
            }
            Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += delegate { Storage.Log("界面发生异常"); MessageBox.Show("程序发生异常，请查看日志或重新启动。","高研院校园网自动登录助手"); };
            Application.Run(new TrayApp(Array.IndexOf(args,"--smoke-test")>=0,Array.IndexOf(args,"--background")>=0));
        }
    }
}
public static class Startup {
    const string Key=@"Software\Microsoft\Windows\CurrentVersion\Run";
    public static bool Enabled {
        get { using (var key=Registry.CurrentUser.OpenSubKey(Key)) { return key!=null && Convert.ToString(key.GetValue("CampusNetTray"))=="\""+Application.ExecutablePath+"\" --background"; } }
    }
    public static void Set(bool enabled) {
        using (var key=Registry.CurrentUser.CreateSubKey(Key)) {
            if (enabled) key.SetValue("CampusNetTray","\""+Application.ExecutablePath+"\" --background");
            else key.DeleteValue("CampusNetTray",false);
        }
    }
}
public sealed class TrayApp : ApplicationContext {
    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr icon);
    static Icon Dot(Color color) {
        using (var bitmap=new Bitmap(32,32)) {
            using (var g=Graphics.FromImage(bitmap)) {
                g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                using (var brush=new SolidBrush(color)) g.FillEllipse(brush,3,3,26,26);
                using (var pen=new Pen(Color.White,2)) g.DrawEllipse(pen,3,3,26,26);
            }
            IntPtr handle=bitmap.GetHicon();
            try { using (var source=Icon.FromHandle(handle)) return (Icon)source.Clone(); }
            finally { DestroyIcon(handle); }
        }
    }
    readonly Icon green=Dot(Color.FromArgb(32,160,88)), yellow=Dot(Color.FromArgb(230,163,20)), red=Dot(Color.FromArgb(211,55,55)), gray=Dot(Color.Gray);
    readonly NotifyIcon tray=new NotifyIcon();
    readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer();
    readonly PortalClient client=new PortalClient();
    readonly EventWaitHandle showSignal;
    readonly ToolStripMenuItem stateItem=new ToolStripMenuItem("启动中…");
    readonly ToolStripMenuItem pauseItem=new ToolStripMenuItem("暂停自动登录");
    Settings settings;
    SettingsForm window;
    bool busy,paused,blocked,exiting;
    int failures;
    int checkSequence;
    string activeCheck="-";
    DateTime next=DateTime.MinValue;
    string last="等待首次检查", loadError="";
    public TrayApp(bool smoke,bool background) {
        showSignal=new EventWaitHandle(false,EventResetMode.AutoReset,"Local\\CampusNetTray_Show_"+Environment.UserName+(smoke?"_Preview":""));
        try { settings=Storage.Load(); } catch { settings=new Settings(); loadError="配置读取失败，请重新设置"; }
        var menu=new ContextMenuStrip(); stateItem.Enabled=false; menu.Items.Add(stateItem); menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("立即检查并登录",null,async delegate { await Check(true); });
        pauseItem.Click += delegate { paused=!paused; pauseItem.Text=paused?"恢复自动登录":"暂停自动登录"; next=DateTime.MinValue; SetStatus(paused?"已暂停自动登录":"自动登录已恢复",paused?SystemIcons.Application:SystemIcons.Information); Storage.Log(Diagnostics.Prefix("-","user_action")+"paused="+paused); };
        menu.Items.Add(pauseItem);
        menu.Items.Add("设置",null,delegate { ShowSettings(); });
        menu.Items.Add("使用说明",null,delegate { using(var help=new HelpForm(false)) help.ShowDialog(); });
        menu.Items.Add("关于 · "+Product.Version,null,delegate { Product.ShowAbout(null); });
        menu.Items.Add("查看日志",null,delegate { try { Storage.Log("打开日志"); Process.Start("notepad.exe","\""+Storage.LogPath+"\""); } catch { MessageBox.Show("无法打开日志。路径："+Storage.LogPath); } });
        menu.Items.Add(new ToolStripSeparator()); menu.Items.Add("退出",null,delegate { ExitThread(); });
        tray.ContextMenuStrip=menu; tray.Icon=yellow; tray.Text="高研院校园网自动登录助手：正在运行"; tray.Visible=true;
        tray.DoubleClick += delegate { ShowSettings(); };
        timer.Interval=1000;
        if (smoke) {
            using (var preview=new SettingsForm(new Settings(),"正在运行 · 等待配置账号",delegate(Settings unused) {})) {
                preview.StartPosition=FormStartPosition.Manual;
                preview.Location=new Point(-10000,-10000);
                preview.ShowInTaskbar=false;
                preview.Show();
                preview.PerformLayout();
                Application.DoEvents();
                using (var snapshot=new Bitmap(preview.Width,preview.Height)) {
                    preview.DrawToBitmap(snapshot,new Rectangle(0,0,snapshot.Width,snapshot.Height));
                    snapshot.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"settings-preview.png"),System.Drawing.Imaging.ImageFormat.Png);
                }
            }
            using (var help=new HelpForm(false)) {
                help.StartPosition=FormStartPosition.Manual; help.Location=new Point(-10000,-10000); help.ShowInTaskbar=false;
                help.Show(); help.PerformLayout(); Application.DoEvents();
                using (var snapshot=new Bitmap(help.Width,help.Height)) {
                    help.DrawToBitmap(snapshot,new Rectangle(0,0,snapshot.Width,snapshot.Height));
                    snapshot.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"help-preview.png"),System.Drawing.Imaging.ImageFormat.Png);
                }
                help.PreviewStatuses(); help.PerformLayout(); Application.DoEvents();
                using(var snapshot=new Bitmap(help.Width,help.Height)) {
                    help.DrawToBitmap(snapshot,new Rectangle(0,0,snapshot.Width,snapshot.Height));
                    snapshot.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"status-preview.png"),System.Drawing.Imaging.ImageFormat.Png);
                }
                help.PreviewTroubleshooting(); help.PerformLayout(); Application.DoEvents();
                using(var snapshot=new Bitmap(help.Width,help.Height)) {
                    help.DrawToBitmap(snapshot,new Rectangle(0,0,snapshot.Width,snapshot.Height));
                    snapshot.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"troubleshooting-preview.png"),System.Drawing.Imaging.ImageFormat.Png);
                }
            }
            timer.Tick += delegate { Storage.Log("托盘启动冒烟验证通过（未进行网络请求）"); ExitThread(); };
        } else {
            timer.Tick += delegate { if(showSignal.WaitOne(0)) ShowSettings(); };
            timer.Tick += async delegate { if (!busy && !paused && DateTime.Now>=next) await Check(false); };
        }
        timer.Start(); Storage.Log(Diagnostics.Prefix("-","startup")+"version="+Product.Version+" mode="+(smoke?"smoke":background?"background":"manual")+" clr="+Environment.Version+" process64="+Environment.Is64BitProcess+" intervalSeconds="+settings.IntervalSeconds);
        if (LaunchPolicy.ShowWindow(smoke,background,String.IsNullOrEmpty(settings.ProtectedPassword),loadError!="",HelpForm.NeedsWelcome)) {
            ShowSettings();
            if (HelpForm.NeedsWelcome) window.BeginInvoke(new Action(delegate {
                if (!exiting && window!=null && !window.IsDisposed) using(var help=new HelpForm(true)) help.ShowDialog(window);
            }));
        }
    }
    void ShowSettings() {
        if (window!=null && !window.IsDisposed) { window.Show(); window.WindowState=FormWindowState.Normal; window.Activate(); return; }
        window=new SettingsForm(settings,last,delegate(Settings s) {
            settings=s; blocked=false; failures=0; next=DateTime.MinValue;
            SetStatus("设置已保存，等待检查",SystemIcons.Information); Storage.Log("设置已保存");
        });
        window.Show(); if (loadError!="") { MessageBox.Show(loadError); loadError=""; }
    }
    void SetStatus(string text,Icon icon) {
        if (exiting) return;
        if(activeCheck!="-") Storage.Log(Diagnostics.Prefix(activeCheck,"status")+"message="+text);
        last=text; tray.Icon=paused?gray:(icon==SystemIcons.Shield?green:(icon==SystemIcons.Error?red:yellow));
        string tip="高研院校园网自动登录助手："+text;
        tray.Text=tip.Length>63?tip.Substring(0,63):tip;
        stateItem.Text=text;
        if (window!=null && !window.IsDisposed) window.UpdateStatus(text);
    }
    async System.Threading.Tasks.Task Check(bool manual) {
        if (busy || exiting) { Storage.Log(Diagnostics.Prefix(activeCheck,"check")+"event=skip trigger="+(manual?"manual":"automatic")+" reason="+(exiting?"Exiting":"Busy")); return; }
        busy=true;
        activeCheck=(++checkSequence).ToString(); client.CheckId=activeCheck; client.ProbePhase="before_login";
        var elapsed=System.Diagnostics.Stopwatch.StartNew();
        Storage.Log(Diagnostics.Prefix(activeCheck,"check")+"event=start trigger="+(manual?"manual":"automatic")+" paused="+paused+" authBlocked="+blocked);
        // Preserve the settings snapshot while awaiting network operations.
        Settings current=settings;
        try {
            SetStatus("正在检查网络…",SystemIcons.Information);
            ProbeResult probe=await client.Probe(); if (exiting) return;
            string stamp=DateTime.Now.ToString("HH:mm:ss");
            if (probe.State==NetState.Online) {
                failures=0; SetStatus("已联网 · "+stamp+(paused?" · 自动登录暂停":""),SystemIcons.Shield);
                next=DateTime.Now.AddSeconds(current.IntervalSeconds); return;
            }
            if (String.IsNullOrEmpty(current.ProtectedPassword) || !current.AcceptedTerms) {
                SetStatus("请先在设置中保存账号密码并同意条款",SystemIcons.Warning);
                next=DateTime.Now.AddSeconds(current.IntervalSeconds); return;
            }
            if (blocked && !manual) {
                SetStatus("自动认证已停止，请检查设置或手动重试",SystemIcons.Error);
                next=DateTime.Now.AddSeconds(current.IntervalSeconds); return;
            }
            if (!manual && (paused || current!=settings)) { Storage.Log(Diagnostics.Prefix(activeCheck,"check")+"event=skip reason="+(paused?"Paused":"SettingsChanged")); return; }
            if (probe.State==NetState.Unknown && !manual) {
                SetStatus(probe.Message+" · "+stamp,SystemIcons.Warning); Backoff(); return;
            }
            SetStatus("正在认证校园网…",SystemIcons.Information);
            LoginResult result=await client.Login(current); if (exiting) return;
            Storage.Log(Diagnostics.Prefix(activeCheck,"authentication")+"accepted="+result.Accepted+" stopRetry="+result.StopRetry+" message="+result.Message); blocked=result.StopRetry;
            if (!result.Accepted) { SetStatus(result.Message,SystemIcons.Error); Backoff(); return; }
            // Wait briefly for the gateway to apply authentication, without blocking the UI.
            await System.Threading.Tasks.Task.Delay(1500);
            if (exiting) return;
            client.ProbePhase="after_login";
            probe=await client.Probe(); if (exiting) return;
            if (probe.State==NetState.Online) { failures=0; SetStatus("认证成功，已联网 · "+DateTime.Now.ToString("HH:mm:ss"),SystemIcons.Shield); Storage.Log("认证后联网验证通过"); next=DateTime.Now.AddSeconds(current.IntervalSeconds); }
            else { SetStatus("认证已被接受，联网尚未验证；稍后检查",SystemIcons.Warning); Backoff(); }
        } catch (Exception error) { if (!exiting) { SetStatus("检查异常，请稍后重试",SystemIcons.Warning); Storage.Log(Diagnostics.Prefix(activeCheck,"check")+"event=error "+Diagnostics.Error(error)); Backoff(); } }
        finally { Storage.Log(Diagnostics.Prefix(activeCheck,"check")+"event=end elapsedMs="+elapsed.ElapsedMilliseconds+" exiting="+exiting+" nextCheck="+next.ToString("yyyy-MM-ddTHH:mm:ss")+" status="+last); activeCheck="-"; client.CheckId="-"; busy=false; }
    }
    void Backoff() { failures=Math.Min(failures+1,5); double wait=Math.Min(900,settings.IntervalSeconds*Math.Pow(2,failures-1)); next=DateTime.Now.AddSeconds(wait); Storage.Log(Diagnostics.Prefix(activeCheck,"retry")+"failures="+failures+" delaySeconds="+wait+" authBlocked="+blocked); }
    protected override void ExitThreadCore() {
        exiting=true; timer.Stop(); timer.Dispose(); client.Dispose(); tray.Visible=false; tray.Dispose();
        if (window!=null) window.Dispose(); showSignal.Dispose(); green.Dispose(); yellow.Dispose(); red.Dispose(); gray.Dispose(); Storage.Log(Diagnostics.Prefix(activeCheck,"shutdown")+"程序退出"); base.ExitThreadCore();
    }
}
}
