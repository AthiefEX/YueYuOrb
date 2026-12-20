# Steam 网络加速模块 —— 交接文档

> 交接时间：2026-11-09 16:55（GMT+8）
> 交接版本：**1.4.31**（`artifacts/steam-network-repair-1.4.31/`）
> 交接对象：接手继续优化的 Agent
> 原始规格：`docs/superpowers/specs/2026-11-09-steam-network-recovery-spec.md`
> 原始计划：`docs/superpowers/plans/2026-11-09-steam-network-agent-repair-plan.md`（R1–R12 验收口径以它为准）

---

## 0. 先读这三段（其余可以按需查）

1. **这条线路的事实是反直觉的**：对 `steamcommunity.com` 发**带 SNI** 的 ClientHello 会被立即 RST（36 ms），同一地址改发**不带 SNI** 能在 1.4 s 拿到 `CN=steamcommunity.com` 的有效证书。所以「无 SNI 回退」不是可选优化，是唯一通路。不要因为「安全上不好看」删掉它。
2. **失败几乎都是「时间怎么花」，不是「策略对不对」**。1.4.30 用不了，是因为 8 s 单次 + 6 s 建连让一次挂死就吃掉半个窗口；改成 7 s/4 s 并让重置后立即重试，同一份策略就恢复了。
3. **当前 1.4.31 是能用的**：16:46 启机、16:47–16:48 日志里 `community.steamstatic.com` 三次握手 199/178/209 ms（domain）、`steamcommunity.com` 594/1327/1581 ms（none）全部 `certificateValidated: true`，`steam-network-last-failure.json` 为空，hosts 已接管、`127.0.0.1:443` 监听中。用户报的「开始加速不能用了」是 1.4.30 的行为，1.4.31 已回退修复——**但仍缺一次用户视角的社区/工坊确认**。

---

## 1. 任务边界（红线，违反即回滚）

- 只改 `src/FloatDesk.Windows/Network/`、`src/FloatDesk.App/Views/SettingsWindow.Network.cs`、`src/FloatDesk.Core/Models/SteamNetworkSettings.cs`、`tools/SettingsWindowProbe/`、对应测试、`docs/user-guide.md`。**白名单外的功能一行都不改。**
- 不自动 `git commit` / `push` / 安装到用户机器。
- **不终止用户的 Steam 进程**（`steam.exe` / `steamwebhelper.exe`）。
- 只有真实客户端验证通过才能宣称「修复」。探针通过 ≠ 客户端可用。
- 证据落盘：`artifacts/steam-network-repair-<版本>-evidence/`（**注意：`scripts/publish.ps1` 会清空 `artifacts/steam-network-repair-<版本>/`，所以证据必须放在 `-evidence` 后缀目录**）。
- 改行为必须同步 `docs/user-guide.md` 与界面文案；数字（超时、重试次数）必须与代码常量一致。

---

## 2. 代码地图

`src/FloatDesk.Windows/Network/`（共 15 文件 / 3054 行，**未纳入 git 跟踪，全部是 untracked**）：

| 文件 | 职责 | 接手要点 |
| --- | --- | --- |
| `SteamNetworkController.cs` | 门面：Start/Stop/Recover/Diagnose，失败按组隔离 `startup/store/community` | 预热已移除；`SanitizeDetail` 只保留 `Provider:Code` |
| `SteamUpstreamTls.cs` | **上游连接核心**：候选并发、SNI/无 SNI 两阶段、重试、错误分类 | 所有时间参数在此；改这里等于改全局手感 |
| `SteamTlsBridge.cs` | `127.0.0.1:443` 下游 TLS + 转发；keep-alive/EOF 判定 | `_noSniHosts` 记忆在此；`IsGracefulPeerClose` 抑制误报 |
| `SteamNetworkResolver.cs` | DoH（JSON API：DNSPod/360/Cloudflare/Google）、边缘记忆、IPv4 优先 | `CollectionWindow=700ms`；`Invalidate` 只清 DNS 缓存 |
| `SteamNetworkPolicy.cs` | 域名白名单、端口、PAC | 新增域名要同步测试 |
| `SteamCertificateAuthority.cs` | 根证书持久化 + 叶证书签发 | **证书确认问题在 `EnsureTrust()`**，见 §6 P0-1 |
| `SteamNetworkService.cs` | PAC 模式、隧道计数、`DiagnoseDetailedAsync` | |
| `SteamCompatibilityDiagnostics.cs` | 三条路线自检（系统直连/独立 DNS 直连/本地桥） | 桥接路线必须计数增长才算通过 |
| `SteamHostsHelper.cs` / `SteamHostsLease.cs` / `SteamHostsPatch.cs` | hosts 段落写入、租约、UAC 助手指令 | 异常退出恢复靠 lease |
| `SteamDnsMessage.cs` | RFC 8484 wire 编解码 | |
| `SteamProxyLease.cs` / `WinInetProxyConfiguration.cs` | 系统代理路径 | 默认不走 |

入口与界面：
- `src/FloatDesk.App/Views/SettingsWindow.Network.cs`（网络设置页，全部文案在此）
- `src/FloatDesk.App/SteamNetworkNativeProbe.cs`（诊断版探针）
- `src/FloatDesk.Core/Models/SteamNetworkSettings.cs`（7 个开关）

工具：`tools/SettingsWindowProbe/SteamBridgeProbe.cs` —— 只读桥接探针，**不写 hosts、不写证书存储**，是首选复现手段。

---

## 3. 当前参数快照（1.4.31）

`SteamUpstreamTls.cs`：

| 常量 | 值 | 位置 |
| --- | --- | --- |
| `TotalTimeout` | 24 s | L18 |
| `AttemptTimeout` | 7 s | L24 |
| `StaggerDelay` | 200 ms | L~25 |
| `MaximumCandidates` | 6 | 默认 limits |
| `MaximumConcurrentAttempts` | 4 | 默认 limits |
| `StandardResetRetries` | 2 | L248 |
| `ResetRetries`（无 SNI 阶段） | 2 | L240 |
| 单候选 TCP 建连 | 4 s（默认实参） | L478 |
| 重解析轮次上限 | 4（剩余 <6 s 停止） | L129 |

其他：
- 边缘记忆 10 分钟（`steam-network-edges.json`），**`Invalidate` 不再丢弃已验证边缘**。
- 无 SNI 记忆 10 分钟（`SteamTlsBridge._noSniHosts`，仅内存，重启即失效）。
- IPv4 有答案时不查 AAAA（`Ipv6IsOnlyAskedWhenIpv4HasNoAnswer`）。
- CA 90 天有效，剩余 <7 天自动换新；根证书持久化，停止只删叶密钥。

**调参依据（别凭感觉改）**：
- 建连 4 s：Windows 首个 SYN 重传约 3 s，4 s 正好覆盖一次重传；6 s 没有额外收益，只会让死地址多占 2 s。
- 单次 7 s：实测可用边缘「建连 0.3–1.3 s + 无 SNI 握手 1.4–4.1 s」需要 5 s 以上余量；丢包突发时 SYN 可能被丢数秒。
- 重置重试 2：重置 0.04–0.3 s 就返回，重试极便宜；但同一地址连续猛试也会加剧阻断，2 次是实测平衡点。

---

## 4. 环境事实（改代码前必须接受这 5 条）

```
23.15.140.216  sni    tcp= 295ms tls=  36ms tls-SocketException      ← 带 SNI 立即被重置
23.15.140.216  nosni  tcp=1297ms tls=1423ms tls-ok CN=steamcommunity.com
199.96.59.61   sni    tcp=6001ms tls=     ms tcp-timeout             ← 污染地址，永不可达
```

1. SNI 握手被阻断是**逐次概率事件**，不是逐地址固定：同一地址同一分钟内可能 3 次里 2 次重置。
2. 污染 DNS 稳定返回不可达地址（`199.x`、`69.171.x`、`157.240.x`），每条要吃一次建连窗口。
3. 网络**分钟级剧烈波动**：`23.77.15.30` 20 分钟前 1.0 s 握手成功，之后 22 s 连 SYN 都不回。失败归因前先确认「是边缘不可达还是代码超时」。
4. 高频探测**本身可能触发阻断**（一轮 40 次后两个商店边缘同时失联）。诊断时控制频率，别连续打。
5. 商店首字节天然慢（535 KB 页面 6–10 s），不要把它当故障。

---

## 5. 已修 / 已验收

| 项 | 状态 | 说明 |
| --- | --- | --- |
| R1–R4 复现与失败测试 | PASS | 见 `report.md` §4 |
| R5 客户端接入 | **PASS**（16:05 实测） | 下游 TLS 接入 8 / 上游验证成功 5 / 双向 287708 B |
| R6 传输截断 | **PARTIAL** | 误报已抑制（`IsGracefulPeerClose` + 3 条参数化用例），**仍缺「修复前必然截断」的 RED 用例** |
| R7 诊断脱敏 | PARTIAL | 字段集受控，仍有个别自由文本入口 |
| R8 白名单 | PASS | |
| R9 停止/退出恢复 | PASS（正常路径） | hosts 回 `4C95A3BA…`，无证书残留、无 443 监听；**异常退出（断电/杀进程）未验证** |
| R10 单测 | PASS | |
| R11 真实客户端 | **PASS（1.4.29，15:05）** | 用户确认开加速社区/工坊可用、关加速不可用；**1.4.31 尚未复测** |
| R12 诊断测试版 | PASS | |

修复过的 7 类可实测断点：DoH 提供方不可达 / wire 与 JSON 接口差异导致错误边缘 / 兼容模式系统降级无效 / SNI 阻断与逐次重置 / 死地址重试耗尽预算 / 失败跨域清除与转发早退截断 / keep-alive 对端关闭误报。

---

## 6. 待办（按优先级，含验收标准）

### P0-1 证书确认仍然每次「开始加速」都弹

**现象**：用户原话「启动时仍然会弹出证书」，1.4.30 复现；1.4.31 未改证书代码。

**现场证据（16:46）**：`%LOCALAPPDATA%\FloatDesk\steam-network-trust.json` 的 `NotAfterUtcTicks=639375867740000000` 换算为 `2027-02-07 08:46:14Z`，按 90 天有效期倒推 **notBefore 正是今天 16:46:14（本地时间）** —— 说明 16:46 那次开始**重建了根证书**，而 `X509Store.Add` 必弹「安全警告」。同时 `Cert:\CurrentUser\Root` 里 `CN=YueYu Steam Local CA 2ee99cb4…` 与记录一致、`HasPrivateKey=False`（私钥在 CNG 容器，属正常）。

**最可能的解释（待证实）**：退出 1.4.28 时走的是旧 `Dispose → RecoverTrust`，把根证书删了；1.4.31 首次开始只能重建。**若如此，这是一次性迁移，第二次开始就不会再弹**——但必须实测确认，不能假设。

**下一步**：
1. 在 1.4.31 上：停止 → 再开始 → 再停止 → 再开始，观察是否还弹；同时比对 `steam-network-trust.json` 的 `Thumbprint` 是否保持不变。
2. 若仍弹：在 `SteamCertificateAuthority.EnsureTrust()`（L73）加一条诊断日志，记录「store 查到证书 / 私钥容器可用 / 走 Add」三个分支，再跑一轮定位。注意 `EnsureTrust` 的 `SaveRecord()`（L101/136）会刷新文件 mtime，**mtime 变化不能作为「重建」证据，只看 Thumbprint**。
3. 用户的明确要求是「安装时和删除时各弹一次」，即**开始不弹、停止不弹、恢复配置时弹一次删除**。达成标准：连续三次启停，确认框出现 0 次。

### P0-2 1.4.31 的真实客户端复测（R11）

**必须用户操作**：退出旧实例 → 跑 `artifacts/steam-network-repair-1.4.31/publish/win-x64/YueYuOrb.exe` → 开始加速 → 打开社区与创意工坊 → 停止 → 确认恢复不可用。

判定用的日志（`%LOCALAPPDATA%\FloatDesk\logs\app-*.log`，`network.upstream` 事件）：
- 成功标志：`stage=tls-handshake`、`certificateValidated=true`、`errorCode=None`，社区稳定态 300–1600 ms。
- 失败标志：`stage=tcp-connect` + `errorCode=Timeout` → 边缘不可达，不是代码问题；`stage=tls-handshake` + `TotalTimeout` → 时间预算问题，回 §3 调参。

### P1-1 无 SNI 记忆在真实客户端疑似未生效

**证据**：16:48:24 `steamcommunity.com` 以 `sniMode=none` 成功（594 ms，应写入记忆）；29 秒后 16:48:53 同一主机却**先走 `sniMode=domain`**，吃了一次 318 ms 重置，才在 1580 ms 转无 SNI 成功。

**两个假设**（按可能性排序）：
1. 这 29 秒内用户点了停止/开始（或应用重启），`_noSniHosts` 是纯内存字典，实例重建即清空。→ 若是，考虑把无 SNI 记忆与边缘记忆一起持久化到 `steam-network-edges.json`，或者干脆按「该域名历史上出现过重置」持久化 10 分钟。
2. 连接来自另一个桥实例（当时有 2 个 `YueYuOrb.exe` 进程：31364 是 1.4.31，9908 是旧实例/助手），各自的字典互不可见。→ 若是，需要确认是否应共用一份记忆。

**验证方法**：探针 `--repeat 4`，看第 2 条起是否直接 `sniMode=none`（本机已验证会）。若探针正常而真机不正常，就是实例/生命周期问题。

### P1-2 传输按空闲数据流判定（原「优化 4」）

当前固定 4 s 排空宽限，大页面（市场 535 KB / 10 s）可能不够。改成「连续 N 秒无新字节才判空闲关闭」，并补一条大响应用例。验收：市场页连续 3 次不出现 `TransferFailed`。

### P2-1 可观测性（原「优化 5」）

按主机记录成功率与首字节耗时（写入现有 journal），用于长期调参。别引入新依赖，别把原始错误文本写进日志（脱敏规则见 `SanitizeDetail`）。

### P2-2 R6 的 RED 用例

补一条「修复前必然截断」的测试（构造下游先关、上游仍要写的场景），把 R6 从 PARTIAL 推到 PASS。

### 不建议做（已试过，会退化）

| 方案 | 结果 |
| --- | --- |
| 删掉无 SNI 回退，只靠 SNI 重试 | 该线路上社区完全不可达（重置是稳定事实） |
| 无 SNI 与 SNI 在**同一地址**并行竞速 | 两个 ClientHello 互相加剧阻断，两者都失败 |
| 把单次尝试拉到 8 s / 建连 6 s | 一次挂死吃掉 14 s，24 s 窗口只发得出 3 个 ClientHello，报总超时 |
| 把并发从 4 降到 2 | 商店 7.7 s → 17 s（污染地址串行吃预算） |
| 开始加速时后台预热 3 个域名 | 与用户首个页面抢同一批边缘，双方互相重置，状态栏出现「预热未完成」 |
| 解析失效时连边缘记忆一起丢 | 下一轮只剩污染地址，冷启动直接失败 |

---

## 7. 复现 / 验证手册

```bash
# 构建
cd /d/FloatDesk
dotnet build FloatDesk.sln -c Release --nologo -v q

# Steam 专项（当前 82 条）
dotnet test tests/FloatDesk.Windows.Tests/FloatDesk.Windows.Tests.csproj -c Release \
  --filter "FullyQualifiedName~Steam" --nologo -v q

# 全量回归（当前 1449 条：143 + 218 + 354 + 734）
dotnet test FloatDesk.sln -c Release --no-build --nologo -v q
```

只读桥接探针（**不写 hosts、不写证书**，安全）：

```bash
cd /d/FloatDesk/tools/SettingsWindowProbe/bin/Release/net10.0-windows10.0.19041.0
OUT=/d/FloatDesk/artifacts/steam-network-repair-<版本>-evidence/live

# 单次
./SettingsWindowProbe.exe --steam-bridge-probe steamcommunity.com --no-sni-off
# 连续 4 次（验证记忆是否生效：第 2 条起应直接 sniMode=none）
./SettingsWindowProbe.exe --steam-bridge-probe steamcommunity.com --no-sni-off --repeat 4
```

输出字段：`status / bodyBytes / elapsedMs / requests[] / events[]（Stage,ErrorCode,Address,SniMode,ElapsedMilliseconds）/ counters`。

打包：

```powershell
& "D:\FloatDesk\scripts\publish.ps1" -Version 1.4.32 -ArtifactRoot "artifacts/steam-network-repair-1.4.32"
```

⚠️ 该脚本**会先清空 ArtifactRoot**，证据与报告不要放在里面。打包后核对 `SHA256SUMS.txt` 与 `publish/win-x64/YueYuOrb.exe` 实际哈希。

---

## 8. 工作区状态（很重要，别乱动）

- 仓库有**大量与本模块无关的未提交改动**（`DesktopSessions`、`HyperV`、`SettingsWindow` 等 40+ 文件），来自并行开发。**不要 `git checkout` / `git stash` / `git reset`**，会毁掉别人的工作。
- 本模块文件全部是 **untracked**（`src/FloatDesk.Windows/Network/`、`SteamNetworkSettings.cs`、`SettingsWindow.Network.cs`、Steam 测试、探针）。所以 `git diff` 看不到本模块历史——**改之前先备份文件**，或依赖 `artifacts/*-evidence/` 里的记录。
- 未提交、未推送、未安装。1.4.25–1.4.30 的包仅留档，不要拿来当基线。

---

## 9. 关键文件索引

| 类型 | 路径 |
| --- | --- |
| 主报告（R1–R12 + 三轮追加） | `artifacts/steam-network-repair-evidence-20261109-125730/report.md` |
| 进度流水 | `artifacts/steam-network-repair-evidence-20261109-125730/progress.md` |
| 1.4.31 专项报告 | `artifacts/steam-network-repair-1.4.31-evidence/report.md` |
| 1.4.31 实测原始数据 | `artifacts/steam-network-repair-1.4.31-evidence/live/` |
| 边缘直连探针脚本 | 同目录 `raw-edge-probe.ps1` |
| 1.4.31 包 | `artifacts/steam-network-repair-1.4.31/`（exe `8bc21ec3…b25cc1`） |
| 用户手册（已同步新参数） | `docs/user-guide.md` |
| 说明文案 | `src/FloatDesk.App/Views/SettingsWindow.Network.cs` |

---

## 10. 接手后前 30 分钟建议

1. 读 §0 与 §4，接受环境事实（别先怀疑代码）。
2. `dotnet test --filter "FullyQualifiedName~Steam"`，确认 82 条全过，建立基线。
3. 看 `%LOCALAPPDATA%\FloatDesk\logs\app-20261109.log` 最后 50 条 `network.upstream`，确认当前实例（pid 31364）状态。
4. 处理 **P0-1 证书确认**（用户唯一明确交办、且被搁置两次的问题）：先做「停止/再开始」两次，比对 Thumbprint，再决定是否需要动 `EnsureTrust`。
5. 再谈 P1/P2。**任何改动前先跑一轮探针留基线**，否则改完无法归因（这条线路 5 分钟就变一次）。
