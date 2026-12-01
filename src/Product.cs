using System.Reflection;
using System.Windows.Forms;

[assembly: AssemblyTitle("高研院校园网自动登录助手")]
[assembly: AssemblyDescription("高研院校园网自动认证与托盘状态管理工具（测试版）")]
[assembly: AssemblyProduct("高研院校园网自动登录助手")]
[assembly: AssemblyVersion("0.1.9.0")]
[assembly: AssemblyFileVersion("0.1.9.0")]
[assembly: AssemblyInformationalVersion("0.1.9-beta")]

namespace CampusNet {
internal static class Product {
    internal const string Name="高研院校园网自动登录助手";
    internal const string Version="v0.1.9 Beta";
    internal static void ShowAbout(IWin32Window owner) {
        MessageBox.Show(owner,Name+"\n"+Version+"\n作者：达芬缇\n\n"+
            "用途：高研院校园网自动认证与托盘状态管理。\n"+
            "适用认证地址：2.2.2.3（非通用校园网工具）。\n"+
            "系统要求：Windows 10/11，.NET Framework 4.5 或更高。\n\n"+
            "本版本供小范围试用，真实认证与长期运行仍待实机验证。\n"+
            "这是非官方辅助工具，不代表学校发布或背书。\n\n"+
            "密码在本机加密保存；反馈问题请提供版本和脱敏日志，勿发送密码。",
            "关于 · "+Name,MessageBoxButtons.OK,MessageBoxIcon.Information);
    }
}
}
