using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;

namespace CampusNet {
internal static class Theme {
    internal static readonly Color Ink=Color.FromArgb(32,33,35), Muted=Color.FromArgb(108,108,108), Blue=Color.FromArgb(35,35,35), Background=Color.FromArgb(249,249,248);
    internal static GraphicsPath Rounded(Rectangle bounds,int radius) {
        int d=Math.Min(radius*2,Math.Min(bounds.Width,bounds.Height));
        var path=new GraphicsPath();
        path.AddArc(bounds.Left,bounds.Top,d,d,180,90);
        path.AddArc(bounds.Right-d,bounds.Top,d,d,270,90);
        path.AddArc(bounds.Right-d,bounds.Bottom-d,d,d,0,90);
        path.AddArc(bounds.Left,bounds.Bottom-d,d,d,90,90);
        path.CloseFigure(); return path;
    }
    internal static void Round(Control c) {
        // Paint the curve against its parent, rather than clipping to a binary Region.
        c.Paint+=delegate(object sender,PaintEventArgs e) {
            e.Graphics.Clear(c.Parent==null?Background:c.Parent.BackColor);
            e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
            using(var path=Rounded(new Rectangle(1,1,c.Width-2,c.Height-2),10))
            using(var brush=new SolidBrush(c.BackColor)) e.Graphics.FillPath(brush,path);
        };
    }
    internal static Label Text(string text,int x,int y,int width,int height,float size,bool bold) {
        return new Label { Text=text,Location=new Point(x,y),Size=new Size(width,height),ForeColor=Ink,Font=new Font("Microsoft YaHei UI",size,bold?FontStyle.Bold:FontStyle.Regular) };
    }
    internal static Button Button(string text,int x,int y,int width,bool primary) {
        var b=new SoftButton { Text=text,Location=new Point(x,y),Size=new Size(width,40),FlatStyle=FlatStyle.Flat,BackColor=primary?Blue:Color.White,ForeColor=primary?Color.White:Ink,Cursor=Cursors.Hand,Font=new Font("Microsoft YaHei UI",10) };
        b.FlatAppearance.BorderSize=0; b.FlatAppearance.MouseOverBackColor=primary?Color.FromArgb(65,65,65):Color.FromArgb(236,236,234); b.FlatAppearance.MouseDownBackColor=primary?Color.FromArgb(80,80,80):Color.FromArgb(225,225,223); return b;
    }
    internal static void Setup(Form f,string title,Size size) {
        using(var stream=typeof(Theme).Assembly.GetManifestResourceStream("CampusNet.AppIcon")) { if(stream!=null) { using(var icon=new Icon(stream)) f.Icon=(Icon)icon.Clone(); } }
        f.Text=title; f.Font=new Font("Microsoft YaHei UI",10); f.BackColor=Background;
        f.AutoScaleDimensions=new SizeF(96,96); f.AutoScaleMode=AutoScaleMode.Dpi;
        f.ClientSize=size; f.FormBorderStyle=FormBorderStyle.FixedDialog; f.MaximizeBox=false; f.StartPosition=FormStartPosition.CenterScreen;
    }
    internal static Panel Header(string title,string subtitle,int width) {
        var panel=new Panel { Location=Point.Empty,Size=new Size(width,72),BackColor=Color.White };
        
        var heading=Text(title,24,20,width-48,36,16,true);
        panel.Controls.Add(heading);
        panel.Paint+=delegate(object sender,PaintEventArgs e) { using(var pen=new Pen(Color.FromArgb(232,232,230))) e.Graphics.DrawLine(pen,0,panel.Height-1,panel.Width,panel.Height-1); };
        return panel;
    }
    internal static Panel Input(TextBox field,int x,int y,int width) {
        var panel=new Panel { Location=new Point(x,y),Size=new Size(width,38),BackColor=Color.FromArgb(246,246,244) };
        field.BorderStyle=BorderStyle.None; field.BackColor=panel.BackColor; field.Location=new Point(12,9); field.Width=width-24;
        Round(panel); panel.Controls.Add(field);
        panel.Paint+=delegate(object sender,PaintEventArgs e) { using(var pen=new Pen(field.Focused?Blue:Color.FromArgb(221,221,218))) { e.Graphics.SmoothingMode=SmoothingMode.AntiAlias; using(var path=Rounded(new Rectangle(1,1,panel.Width-2,panel.Height-2),10)) e.Graphics.DrawPath(pen,path); } };
        field.GotFocus+=delegate { panel.Invalidate(); }; field.LostFocus+=delegate { panel.Invalidate(); };
        return panel;
    }
}
internal sealed class SoftButton : Button {
    bool hover,pressed;
    internal SoftButton() { SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true); }
    protected override void OnMouseEnter(EventArgs e) { hover=true; base.OnMouseEnter(e); Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { hover=false; pressed=false; base.OnMouseLeave(e); Invalidate(); }
    protected override void OnMouseDown(MouseEventArgs e) { pressed=true; base.OnMouseDown(e); Invalidate(); }
    protected override void OnMouseUp(MouseEventArgs e) { pressed=false; base.OnMouseUp(e); Invalidate(); }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    protected override void OnPaint(PaintEventArgs e) {
        e.Graphics.Clear(Parent==null?Theme.Background:Parent.BackColor);
        e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
        Color fill=pressed?FlatAppearance.MouseDownBackColor:(hover?FlatAppearance.MouseOverBackColor:BackColor);
        using(var path=Theme.Rounded(new Rectangle(1,1,Width-3,Height-3),12)) {
            using(var brush=new SolidBrush(fill)) e.Graphics.FillPath(brush,path);
            using(var pen=new Pen(BackColor.GetBrightness()<0.4f?fill:Color.FromArgb(222,222,219))) e.Graphics.DrawPath(pen,path);
        }
        TextRenderer.DrawText(e.Graphics,Text,Font,ClientRectangle,Enabled?ForeColor:SystemColors.GrayText,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
        if(Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(e.Graphics,new Rectangle(6,6,Width-12,Height-12),ForeColor,fill);
    }
}
public sealed class SettingsForm : Form {
    readonly TextBox user=new TextBox(),password=new TextBox();
    readonly NumericUpDown interval=new NumericUpDown();
    readonly CheckBox terms=new CheckBox(),startup=new CheckBox();
    readonly Label status=new Label();
    readonly Settings original; readonly Action<Settings> onSave;
    public SettingsForm(Settings s,string current,Action<Settings> save) {
        original=s; onSave=save; Theme.Setup(this,"高研院校园网自动登录助手 · 设置",new Size(620,568));
        Controls.Add(Theme.Header("高研院校园网自动登录助手","",620));
        var state=new Panel { Location=new Point(24,88),Size=new Size(572,62),BackColor=Color.FromArgb(238,238,235) };
        state.Controls.Add(Theme.Text("当前状态",16,10,90,20,9,true));
        status.Location=new Point(16,31); status.Size=new Size(540,26); status.ForeColor=Theme.Blue; status.Text=current; status.AutoEllipsis=true;
        Theme.Round(state); state.Controls.Add(status); Controls.Add(state);
        var account=new Panel { Location=new Point(24,162),Size=new Size(572,182),BackColor=Color.White };
        account.Controls.Add(Theme.Text("账户设置",20,16,250,28,12,true));
        account.Controls.Add(Theme.Text("校园网账号",20,59,120,26,10,false));
        user.Text=s.UserName; user.TabIndex=0; account.Controls.Add(Theme.Input(user,146,50,400));
        account.Controls.Add(Theme.Text("登录密码",20,103,120,26,10,false));
        password.UseSystemPasswordChar=true; password.TabIndex=1; account.Controls.Add(Theme.Input(password,146,96,400));
        var hint=Theme.Text(s.ProtectedPassword==""?"密码仅在本机加密保存，不会写入日志。":"已保存密码 · 留空保持不变，更换账号需重新输入。",146,138,400,36,9,false); hint.ForeColor=Theme.Muted; account.Controls.Add(hint); Theme.Round(account); Controls.Add(account);
        var preferences=new Panel { Location=new Point(24,356),Size=new Size(572,96),BackColor=Color.White };
        preferences.Controls.Add(Theme.Text("后台运行",20,16,110,25,12,true));
        startup.Location=new Point(146,16); startup.Size=new Size(400,26); startup.Text="登录 Windows 后自动启动";
        try { startup.Checked=Startup.Enabled; } catch { startup.Checked=false; } preferences.Controls.Add(startup);
        preferences.Controls.Add(Theme.Text("检查间隔",20,57,110,26,10,false));
        interval.Location=new Point(146,54); interval.Size=new Size(108,30); interval.Minimum=30; interval.Maximum=1800; interval.Increment=30; interval.Value=Math.Max(30,Math.Min(1800,s.IntervalSeconds)); preferences.Controls.Add(interval);
        var units=Theme.Text("秒    建议保持 60 秒",268,57,260,26,9,false); units.ForeColor=Theme.Muted; preferences.Controls.Add(units); Theme.Round(preferences); Controls.Add(preferences);
        terms.Text="我已阅读并同意校园网认证页面的条款"; terms.Checked=s.AcceptedTerms; terms.Location=new Point(28,462); terms.Size=new Size(560,30); Controls.Add(terms);
        var help=Theme.Button("使用说明",24,516,112,false); help.Click+=delegate { using(var f=new HelpForm(false)) f.ShowDialog(this); }; Controls.Add(help);
        var about=Theme.Button("关于",150,516,80,false); about.Click+=delegate { Product.ShowAbout(this); }; Controls.Add(about);
        var hide=Theme.Button("关闭窗口",352,516,112,false); hide.Click+=delegate { Close(); }; Controls.Add(hide);
        var saveButton=Theme.Button("保存设置",478,516,118,true); saveButton.Click+=Save; Controls.Add(saveButton); AcceptButton=saveButton;
        var tip=Theme.Text("关闭窗口后，程序仍在右下角托盘运行。",28,492,560,18,8,false); tip.ForeColor=Theme.Muted; Controls.Add(tip);
    }
    public void UpdateStatus(string text) { status.Text=text; }
    void Save(object sender,EventArgs args) {
        if (String.IsNullOrWhiteSpace(user.Text) || user.Text.Length>95) { MessageBox.Show(this,"请输入有效账号（最多95个字符）。","检查账号"); return; }
        if (!terms.Checked) { MessageBox.Show(this,"请先阅读校园网认证页条款，确认同意后勾选。","确认条款"); return; }
        if (password.Text=="" && (original.ProtectedPassword=="" || user.Text!=original.UserName)) { MessageBox.Show(this,"首次设置或更换账号时，请输入密码。","输入密码"); return; }
        if (password.Text!="" && PortalProtocol.TrimPassword(password.Text)=="") { MessageBox.Show(this,"密码不能仅包含空白字符。","检查密码"); return; }
        try {
            var s=new Settings { UserName=user.Text,ProtectedPassword=password.Text==""?original.ProtectedPassword:Storage.Protect(password.Text),IntervalSeconds=(int)interval.Value,AcceptedTerms=true };
            Startup.Set(startup.Checked); Storage.Save(s); password.Clear(); onSave(s); Close();
        } catch { MessageBox.Show(this,"保存失败，请检查本机配置目录和启动项权限。\n"+Storage.Folder,"保存失败"); }
    }
}
}
