# 1.4.22 Steam 网页失败日志分析

日期：2026-11-09（香港时间）。用户确认范围为商店、社区、创意工坊网页打不开，而非客户端登录失败。本轮只读排查，没有启停任何代理、修改 hosts/证书或发布新包；仅新增只读上游探针。

## 已确认的现场

- 当前月语进程使用 `artifacts/steam-network-1.4.22/publish/win-x64/YueYuOrb.exe`，启动于 05:28:38。
- Steam `cef_log.txt` 本轮相关记录：`[1109/053010.604] handshake failed; returned -1, SSL error code 1, net_error -101`。Chromium 将 -101 定义为 CONNECTION_RESET/TCP RST。这说明握手连接被重置，但不能单凭这一行判定是本地桥接、代理还是远端发出。
- `webhelper.txt` 在 05:29—05:31 反复进入 error 页面。
- 月语最新 `app-20261108.log` 中 `network.*` 事件数为 **0**。日志文件按 UTC 日期命名，05:30 香港时间属于 11 月 8 日 UTC，不能只按本地日期查找。
- 检查时加速已停止：没有月语 hosts 块、临时证书或恢复记录，没有 `127.0.0.1:443` 月语监听。停止后的状态不能还原本次失败的内存异常。
- 系统代理开关为关闭，没有活动 PAC；但 Mihomo/Meta Tunnel 网卡为 Up，有 IPv4/IPv6 默认路由，DNS 为 `198.18.0.2`。`C:\ProgramData\AGUnlocker\ag_dns.exe` 正在 `127.65.71.1:443` 和 `.2:443` 监听。这不是 `127.0.0.1:443` 的直接端口占用冲突，但说明存在其他网络接管层。

## 只读上游对照

工具：`SettingsWindowProbe.exe --steam-upstream-analysis`。只对官方域名做 DNS、TLS 与无登录 GET 请求，保留原始域名及证书链校验，只读取 HTTP 状态行，不读取/保存正文或 Cookie。

| 目标 | 无 SNI | 原始 SNI |
| --- | --- | --- |
| steamcommunity.com / 205.186.152.122 | 8 秒超时 | 约 1.6 秒 HTTP 200 |
| store.steampowered.com / 2.21.165.187 | HTTP 200 | HTTP 200 |
| login.steampowered.com / 两个测试地址 | TLS AuthenticationException | HTTP 302 |
| api.steampowered.com / 两个测试地址 | TLS AuthenticationException | HTTP 404（根路径响应，非连接失败） |
| community.cloudflare.steamstatic.com / 两个测试地址 | 原始域名证书不匹配，正确拒绝 | HTTP 301 |
| shared.fastly.steamstatic.com | 原始域名证书不匹配，正确拒绝 | HTTP 404（根路径响应，非连接失败） |

这些结果仍处于当前 Mihomo/AGUnlocker 网络环境，不能当作排除外部工具后的独立直连结果。

## 已确认的软件缺陷

1. **一律先无 SNI，再标准握手。** 当前多个 Steam 域名的实测表明该策略会先走必失败或超时路径。每个地址两种模式各 4 秒、最多 6 个地址，理论尝试时间可达 48 秒，超过桥接 35 秒总预算，尚未计入 DNS 时间。客户端最终可能只看到连接重置。
2. **地址过滤不完整。** DNS 候选出现 `2001:2::35` 等地址。IANA 将 `2001:2::/48` 定义为基准测试网段，不是全球可达公网。当前 IsPublicAddress 只用 `2000::/3` 范围并排除文档段，错误地允许了这些地址。
3. **解析来源被混合。** 独立 DoH 结果与系统 DNS 直接合并，缺少来源标记和污染/本地合成地址区分；无法从现有日志判断哪个候选被采用。
4. **失败证据丢失。** 上游详细异常只在 `SteamTlsBridge.LastException` 内存中；停止即销毁。启动回滚会把状态改成“已停止”，UI 异常提示又会被每秒状态刷新覆盖，没有落入生产日志。
5. **计数不是成功指标。** “接入”在本地 TLS 完成后、上游连接前递增；此前 14 条接入不能证明 14 条上游成功，更不能证明网页完整加载。

## 归因结论与修复顺序

可确认：本次错误属于 TLS 连接重置，并且上游策略、地址过滤、来源混合和日志存在上述缺陷。现有证据不足以声称唯一根因已锁定，也没有本轮证据支持“证书不受信任”。其他网络工具确实运行，但尚未证明它们就是直接故障源。

建议先补充受限诊断日志（域名、地址来源/公网 IP、阶段、耗时、错误码和链校验结果；无正文、查询参数、凭据），并保留最后失败状态；再修复保留地址过滤与候选选择；默认标准 SNI，兼容策略按域名实测启用，并设置合理并行/总预算。最后在用户可控的 Mihomo/AGUnlocker 开/关对照环境中验证完整 Steam 页面，分别记录上游连接成功、HTTP 响应、资源完成与客户端错误，不能再以“接入数”验收。

## 原始定义参考
- Chromium net errors: https://chromium.googlesource.com/chromium/src/+/d121b8990ce25cca9e21e3e9946de23df8880c01/net/base/net_error_list.h
- IANA IPv6 special-purpose registry: https://www.iana.org/assignments/iana-ipv6-special-registry
