using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace CampusNet {
public sealed class HelpForm : Form {
    readonly Panel content=new Panel();
    readonly Button[] tabs=new Button[3];
    public static bool NeedsWelcome { get { return !File.Exists(Path.Combine(Storage.Folder,"welcome-v1.seen")); } }
    public HelpForm(bool welcome) {
        Theme.Setup(this,welcome?"欢迎使用高研院校园网自动登录助手":"高研院校园网自动登录助手 · 使用说明",new Size(620,584));
        Controls.Add(Theme.Header(welcome?"欢迎使用":"使用说明","",620));
        string[] names={"快速上手","托盘状态","运行与排查"};
        for(int i=0;i<3;i++) {
            int index=i; tabs[i]=Theme.Button(names[i],24+i*194,88,184,false);
            tabs[i].Click+=delegate { SelectTab(index); }; Controls.Add(tabs[i]);
        }
        content.Location=new Point(24,140); content.Size=new Size(572,372); content.BackColor=Color.White; Theme.Round(content); Controls.Add(content);
        var foot=Theme.Text("说明已内置 · 可从设置或托盘菜单再次打开",26,540,400,24,9,false); foot.ForeColor=Theme.Muted; Controls.Add(foot);
        var done=Theme.Button(welcome?"开始使用":"关闭说明",454,532,142,true); Controls.Add(done); AcceptButton=done;
        done.Click+=delegate {
            if(welcome) {
                try { Directory.CreateDirectory(Storage.Folder); File.WriteAllText(Path.Combine(Storage.Folder,"welcome-v1.seen"),"1"); }
                catch { MessageBox.Show(this,"无法保存首次提示状态，下次启动可能再次显示。","提示"); }
            }
            Close();
        };
        SelectTab(0);
    }
    public void PreviewStatuses() { SelectTab(1); }
    public void PreviewTroubleshooting() { SelectTab(2); }
    void SelectTab(int index) {
        while(content.Controls.Count>0) content.Controls[0].Dispose();
        for(int i=0;i<3;i++) {
            tabs[i].BackColor=i==index?Theme.Blue:Color.White; tabs[i].ForeColor=i==index?Color.White:Theme.Muted;
            tabs[i].FlatAppearance.BorderSize=0;
        }
        if(index==0) {
            Step("01","填写账号", "在设置窗口输入校园网账号和密码，确认同意学校\n认证页面的条款后，点击“保存设置”。",24);
            Step("02","留在后台", "关闭设置窗口后，程序仍在托盘运行。建议勾选\n“登录 Windows 后自动启动”。",120);
            Step("03","从托盘管理", "右下角找不到图标？点击“显示隐藏的图标”。\n双击打开设置；右键可检查、暂停、查看日志或退出。",216);
            Notice("退出程序请使用托盘右键菜单中的“退出”。",324);
        } else if(index==1) {
            content.Controls.Add(Theme.Text("图标颜色代表什么？",22,18,520,30,12,true));
            StatusCard(Color.FromArgb(32,160,88),"已联网","直连联网检查已通过",22,64);
            StatusCard(Color.FromArgb(230,163,20),"检查或等待","检查中、认证中或状态未确认",292,64);
            StatusCard(Color.FromArgb(211,55,55),"需要处理","认证失败，或需在网页中操作",22,169);
            StatusCard(Color.Gray,"已暂停","暂停自动登录，仍可手动检查",292,169);
            var detail=Theme.Text("悬停查看详情",24,278,520,26,11,true); content.Controls.Add(detail);
            var note=Theme.Text("将鼠标停在托盘图标上，可查看当前状态。\n图标存在表示程序正在运行；颜色表示连接或工作状态。",24,310,520,52,10,false); note.ForeColor=Theme.Muted; content.Controls.Add(note);
        } else {
            Info("检测与重试","默认每 60 秒检查。确认需要认证才自动登录；网络异常\n会延迟重试，认证被拒绝后停止自动提交。",20);
            Info("代理与锁屏","适用于 Clash 系统代理开启、TUN 关闭。锁屏或断开远程\n连接后可继续运行；休眠、注销和关机后不能运行。",104);
            Info("密码保存","密码在本机加密保存，日志不记录密码。已保存密码时，\n设置页留空即可保持原密码；更换账号需重新输入。",188);
            Info("遇到问题","先检查账号设置，再从托盘右键“立即检查并登录”。\n仍失败可查看日志；需要改密等操作时使用校园网网页。",272);
        }
    }
    void Step(string number,string title,string description,int y) {
        var badge=Theme.Text(number,22,y+2,44,34,13,true); badge.ForeColor=Theme.Blue; badge.BackColor=Color.FromArgb(240,240,237); badge.TextAlign=ContentAlignment.MiddleCenter; content.Controls.Add(badge);
        content.Controls.Add(Theme.Text(title,82,y,460,28,12,true));
        var text=Theme.Text(description,82,y+30,466,56,10,false); text.ForeColor=Theme.Muted; content.Controls.Add(text);
    }
    void Notice(string text,int y) {
        var note=Theme.Text(text,22,y,528,32,9,false); note.ForeColor=Theme.Blue; note.BackColor=Color.FromArgb(242,242,239); note.TextAlign=ContentAlignment.MiddleCenter; content.Controls.Add(note);
    }
    void Info(string title,string text,int y) {
        content.Controls.Add(Theme.Text(title,24,y,522,26,11,true));
        var description=Theme.Text(text,24,y+28,522,53,10,false); description.ForeColor=Theme.Muted; content.Controls.Add(description);
    }
    void StatusCard(Color color,string title,string description,int x,int y) {
        var card=new Panel { Location=new Point(x,y),Size=new Size(258,93),BackColor=Color.FromArgb(246,246,244) };
        var dot=new Panel { Location=new Point(16,20),Size=new Size(16,16) };
        dot.Paint+=delegate(object sender,PaintEventArgs e) { e.Graphics.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias; using(var brush=new SolidBrush(color)) e.Graphics.FillEllipse(brush,1,1,14,14); };
        card.Controls.Add(dot); card.Controls.Add(Theme.Text(title,44,14,195,30,11,true));
        var text=Theme.Text(description,16,55,226,32,9,false); text.ForeColor=Theme.Muted; card.Controls.Add(text); Theme.Round(card); content.Controls.Add(card);
    }
}
}
