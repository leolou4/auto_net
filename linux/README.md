# 高研院校园网自动登录助手 · Linux v0.1.10 Beta

面向 Ubuntu 20.04/22.04/24.04 和 Debian 12+ 桌面环境，目标设备为 Intel/AMD 64 位。程序为 Python 实现，deb 的 Architecture 标记为 all；这不代表其他架构已经实测。

## 安装与启动

将 `GYY-CampusNet-v0.1.10-beta-linux.deb` 保存到本机，在其所在目录运行：

```bash
sudo apt install ./GYY-CampusNet-v0.1.10-beta-linux.deb
```

如果 v0.1.9 因 Python 版本或托盘依赖报错，请重新下载 v0.1.10，在下载目录执行以下命令修复依赖并替换未完成安装的旧包，无需升级系统 Python：

```bash
sudo apt install --fix-broken ./GYY-CampusNet-v0.1.10-beta-linux.deb
```

新安装请使用 `apt install ./文件名.deb` 自动补齐依赖。

从应用菜单打开“高研院校园网自动登录助手”，或运行 `gyy-campusnet`。首次输入账号密码并同意学校认证条款后，点击“保存设置”。首次安装依赖需要可访问软件源；若尚未认证，请先用浏览器完成一次登录。

密码可保存在桌面的 Secret Service 密钥环（如 GNOME Keyring）中。请先通过系统密码管理器创建并解锁默认密钥环。不可用时取消“使用系统密钥环记住密码”，密码仅保留在本次运行的内存中，重启后需重新输入。不会退回明文密码文件。

Windows 保存的密码不能直接迁移到 Linux。

## 日常使用

- 默认每 60 秒检查，支持修改间隔、暂停、立即检查、托盘菜单和登录桌面自启动。
- 主站点失败时检查独立备用站点；只有严格符合预期的响应才判定联网。
- 只有确认固定校园网认证页时才自动提交密码。手动检查可以在状态未知时尝试登录，但仍须先确认固定认证页。
- 认证拒绝后停止自动提交，修改并保存设置或手动重试后恢复。
- 已支持托盘时，关闭窗口后继续运行；没有托盘服务时，关闭窗口将退出。原生 GNOME 可能需要 AppIndicator 扩展；无需扩展也可保留窗口使用。
- 登录桌面自启动不是开机系统服务。休眠、注销或关机期间不能工作。仅内存密码模式不能在下一次登录后无人值守认证。
- 探测和认证绕过普通环境代理，不修改 DNS、网卡或系统代理。VPN/TUN 路由仍可能影响请求。

## 配置与日志

配置：`~/.config/gyy-campusnet/settings.json`（遵循 XDG_CONFIG_HOME）。

日志：`~/.local/state/gyy-campusnet/activity.log`（遵循 XDG_STATE_HOME）。日志有时间、会话与检查编号、触发方式、主备探测结果、认证阶段、错误类别及重试等待时间。最多保留三份历史日志。

反馈时请提供故障时间与日志；不要提供密码。日志不包含账号、密码、Cookie、认证原文或异常中的原始 URL。`Timeout` 只能说明请求超时，不能据此断定 DNS、线路或服务器中的哪一方有问题。

卸载程序：`sudo apt remove gyy-campusnet`。卸载前请在程序中取消自启动并退出；个人配置、日志和密钥环内容不随软件包删除。

## 源码与验证

依赖：Python 3.8+、GTK 3/PyGObject、Ayatana AppIndicator（或旧版 AppIndicator）、SecretStorage。开发运行：

```bash
PYTHONPATH=linux python3 -m gyy_campusnet
python3 -m unittest discover -s linux/tests -v
python3 linux/build_package.py
```

自启动仅适用于已安装 `gyy-campusnet` 命令的环境。源码包内含构建脚本、离线测试与原网页算法对照数据。

图形界面可在隔离的配置和 D-Bus 会话中通过 `--smoke-test` 检查；该模式不发起网络请求，也不读取真实密钥环。真实校园账号认证、长期运行及各发行版桌面托盘兼容性仍需现场验证。

v0.1.10 已在 Ubuntu 20.04 x86_64（Python 3.8.10、原版 AppIndicator、SecretStorage 2.3.1）和 Ubuntu 24.04 x86_64（Python 3.12.3、Ayatana AppIndicator、SecretStorage 3.3.3）的隔离环境中通过11项核心与打包检查，以及托盘创建、窗口显示、自启动文件、后台窗口恢复、暂停取消、单实例唤起和临时密钥环的保存/读取/替换/删除测试。Ubuntu 22.04 与 Debian 12 是兼容目标，尚未逐一实机验证。

GTK 使用 LGPL 许可证，系统依赖由发行版独立提供；本包不捆绑其二进制库。实现参考 GTK 3、SecretStorage 和 freedesktop 自启动规范：
- https://docs.gtk.org/gtk3/
- https://secretstorage.readthedocs.io/
- https://specifications.freedesktop.org/autostart/latest/
