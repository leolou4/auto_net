# 用户反馈日志说明（v0.1.9）

用户从托盘选择“查看日志”。反馈时提供出错时间，以及 `%LOCALAPPDATA%\CampusNetTray` 中的 `activity.log`；若故障发生较早，附上存在的 `activity.log.1`、`.2`、`.3`。无需运行独立诊断工具。

每个文件约 500 KB 后轮转，最多保留三份历史。日志均为本机文件，不自动上传。手动结束进程或系统强制关机可能没有结束行。

## 如何串起一轮检查

- `session`：每次启动生成的随机标识，不是账号或设备标识。
- `check`：该次启动中的检查编号；与 session 一起定位一轮检查。
- `startup`：版本、启动方式、运行时、进程位数、检查间隔。
- `check event=start`：手动或自动触发，以及暂停、认证停止状态。
- `probe`：主备站点、认证前后阶段、HTTP 状态、响应判定、耗时。
- `portal_page`：读取并确认校园认证页。
- `auth_submit`：提交认证及其 HTTP 状态。
- `auth_parse`：认证被接受、拒绝或要求网页处理，是否停止重试。
- `retry`：失败次数、下次等待秒数、是否停止自动认证。
- `check event=end`：本轮总耗时、最终提示及计划下次检查时间。

## 错误分类

| 字段值 | 含义与边界 |
| --- | --- |
| `TimeoutOrCancelled` | 请求被取消或超时；退出程序也可能取消请求，不能推断卡在 DNS、连接还是响应阶段 |
| `DnsFailure` | 底层明确报告域名解析失败 |
| `ConnectFailure` | 底层明确报告连接失败；结合 socketError/nativeCode 查看拒绝连接、主机不可达等细节 |
| `AccessDenied` | 底层套接字明确报告访问被拒绝，不据此断言一定是防火墙 |
| `TlsFailure` | 底层明确报告证书信任或安全通道错误 |
| `HttpError` | 已收到 HTTP 400 及以上状态，查看具体状态码 |
| `UnexpectedRedirect` | 跳转目标未被识别为固定校园认证地址；不记录原始跳转地址 |
| `UnexpectedBody` | 返回正文不符合严格联网判据，记录字符数但不记录内容 |
| `PortalPage` / `PortalRedirect` | 已识别校园认证页或其跳转 |
| `ExpectedResponse` | 满足当前站点的联网判据 |

异常链只记录类型、HResult、WebException 状态、Socket 错误和数值代码。日志不包含账号、密码、认证密文、Cookie、原始网页、服务器原始错误消息或带参数的跳转地址。

这些记录能定位应用失败的阶段和底层明确报告的错误。它们不能替代 Windows 网卡事件或校园网服务器日志，也不能仅凭时间相近证明断网的因果关系。
