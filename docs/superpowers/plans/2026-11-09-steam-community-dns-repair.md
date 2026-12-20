# Steam 社区解析修复 — 1.4.24

用户要求由当前模型排查、实现、验证和自审，不调用子代理，不提交或推送 GitHub。

## 现场证据

- 1.4.23 日志中社区请求全部超时：`54.234.18.200` 19 次、`104.244.46.93` 10 次、`2a03:2880:f10c:283:face:b00c:0:25de` 29 次，来源标记为 HTTPS DNS。
- 原实现仅查询 AliDNS / DNSPod，返回一个表面上属于公网的结果后便接受；公网地址过滤无法证明该地址属于目标服务。
- 同一网络下 Cloudflare 和 Google 的 HTTPS DNS 返回社区 IPv4 `23.221.132.220`，AAAA 无地址记录。向该 IPv4 保留原始域名与严格证书校验的公开首页请求返回 HTTP 200，约 1.37 秒。
- 商店原本能直连，不能作为社区修复成功证据；没有修改或关闭 Mihomo、AGUnlocker 等其他网络工具，当前网络测试不等同于独立出口测试。

## 修复

- 独立 HTTPS DNS 改为并行查询 Cloudflare / Google，过滤不合格地址后才选择结果，不硬编码 Steam IP。
- 查询端点、A/AAAA 分别并发，某端点或地址族没有结果/超时不阻塞已经取得的有效候选；取消且等待其余请求退出。
- 保留原有 DNS 总预算、仅解析失败才系统降级、不混合来源、TLS 原始域名/链/有效期校验、证书与 hosts 恢复机制。
- 同步设置页说明及用户指南。

## 已执行验证

- RED：三项新增行为测试在旧实现下均失败，分别取得错误公网地址、慢端点取消、首个不可用答案阻断后续来源。
- GREEN：60/60 Steam 专项测试通过，包括追加的取消后所有端点查询归零测试。
- 修正后的真实解析器及 TLS 探针：社区 HTTP 200、www 社区 HTTP 302；商店 200、登录 302、资源域名 301/404、API 根路径 404，均分别记录，不将根路径 404 宣称业务正常。
- 独立临时工具直接调用正式 `SteamUpstreamTls.ConnectAsync` 默认严格路径，社区 HTTP 200、www 社区 HTTP 302。未安装证书、未修改 hosts/系统代理、未登录或下载内容。
- 临时工具与现场证据目录：`C:\Users\Administrator\Documents\Codex\steam-community-2026-11-09`。

## 发布门禁

完整 Release 测试、零警告零错误构建、1.4.24 标准发布、包内 payload 与 SHA256 校验完成后追加结果。Windows 11、独立网络出口及 Steam 客户端登录/工坊订阅下载留作未验证项。需要退出旧月语并启动新版，重新开启加速以清除旧解析缓存。

## 最终交付证据

- 首次发布门禁中，Windows 332/332 通过，UI 733/734；失败为此前已记录的 `PausingDiscardsQueuedOcrWorkBeforeResume` 测试夹具时序问题。发布如实中止，首次 TRX 保存在证据目录 `first-test-results`，原日志为 `publish.log`。
- 该夹具的首个 OCR 会被后续帧发布自动取消，不一定等到测试调用 Pause；它立即退出就可能在 Pause 前消费 E0。仅在测试夹具加入显式释放信号，让首个调用在 Pause 清队列后才退出，保留 C0 和调用次数断言，字幕生产代码完全未改。目标测试通过。
- 第二次标准发布退出码 0：Core 218、Infrastructure 143、Windows 332、UI 734，合计 **1427/1427**，0 失败、0 跳过；Release 构建 **0 警告、0 错误**。日志为 `publish-final.log`。
- 当前模型自行实现、测试、自审，没有子代理。检查了 DNS 预算、失败降级条件、端点与地址族取消排空、证书校验不变以及本次测试修正的完整差异；没有修改或终止用户应用/其他网络工具。
- 程序：`D:\FloatDesk\artifacts\steam-community-1.4.24\publish\win-x64\YueYuOrb.exe`。
- 便携包：`D:\FloatDesk\artifacts\steam-community-1.4.24\YueYuOrb-1.4.24-win-x64-portable.zip`。
- 包校验通过：1410 个条目、10 个关键 payload 与发布目录内容逐个哈希一致，全部发布清单 SHA256 匹配，版本为 1.4.24。
- 便携包 SHA256：`5e0d966d40a8bfec93ae879d5e142bd297f44c880d6661f7bff84b30c2d9aba5`。
- 没有 commit、push、安装或自动切换用户正在运行的版本。上述真实 HTTP 成功仅证明本机当前网络下的公开网页连接，不扩大为独立出口、登录、支付、订阅、下载或 Windows 11 验证结论。
