# 高研院校园网自动登录助手

Windows 与 Linux 桌面程序，当前版本 v0.1.9 Beta。新发布包统一使用 GYY 前缀。

## 使用与发布

最新版位于 `dist/GYY-CampusNet-v0.1.9-beta-win/`，双击其中的「高研院校园网自动登录助手.exe」。对外分发同目录旁的 ZIP 压缩包即可，收件人应先解压再运行。

手动启动会打开设置界面；配置完成后，随 Windows 登录自动启动时可在托盘后台运行。完整说明见 [使用指南](docs/USER-GUIDE.md)。

Linux（Ubuntu/Debian）安装包：`dist/GYY-CampusNet-v0.1.9-beta-linux.deb`。在包所在目录执行 `sudo apt install ./GYY-CampusNet-v0.1.9-beta-linux.deb`，随后从应用菜单打开助手。功能、密钥环和日志说明见 [Linux 使用指南](linux/README.md)。

Linux 源码包：`dist/GYY-CampusNet-v0.1.9-beta-linux-source.tar.gz`。Linux 构建命令为 `python3 linux/build_package.py`，离线测试为 `python3 -m unittest discover -s linux/tests -v`。

## 目录

| 目录 | 内容 |
| --- | --- |
| `src/` | 应用源码、界面与产品信息 |
| `linux/` | Linux 桌面版源码、测试、使用说明与 deb 构建脚本 |
| `tests/` | 离线测试和算法对照数据 |
| `tools/` | 从原网页生成测试数据的工具 |
| `docs/` | 使用指南、实现说明、发布说明、更新记录 |
| `reference/` | 原认证网页及其配套资源，保留相对路径 |
| `artifacts/` | 构建生成的 EXE 与测试程序 |
| `dist/` | 当前版本发布目录、ZIP 和 SHA256 校验文件 |
| `archive/` | 旧程序、历史构建、预览图及临时工具；仅供留档 |

## 构建

在项目根目录运行：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File .\package.ps1
```

第一个命令编译并运行离线测试；第二个命令重新构建并生成发布包。依赖 Windows 自带的 .NET Framework 编译器，无需 NuGet。

如需从参考网页重新生成算法对照数据（需要 Node.js）：

```powershell
node .\tools\make-fixtures.js
```

## 配置与归档

用户配置和日志保存在 `%LOCALAPPDATA%\CampusNetTray`，不在本项目内。整理目录不会改动这些数据。

`archive/bin/`、`archive/release/` 是历史构建；`archive/CampusNetTray-Windows/` 及同名 ZIP 是旧版解压文件与压缩包；`archive/releases/` 保存 v0.1.0 发布文件；`archive/portal-source/` 保存此前的辅助工具。日常运行和发布请使用 `dist/` 中的最新版。

离线测试不能替代校园网现场验证；真实网关认证及长期自动恢复仍需实测。
