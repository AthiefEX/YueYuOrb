# 月语 Steam 网络加速：端到端修复与完善执行计划（R1–R12）

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task-by-task. 所有步骤按复现 → 失败测试 → 最小修改 → 验证 → 自审推进；只有用户另行指定时才委派子代理。

**Goal:** 修复真实运行实例中 Steam 社区/创意工坊加速失败，完成只覆盖网络模块的可靠诊断、恢复与交付。

**Architecture:** 保留现有证书 + hosts 的本地 TLS 桥及可选 PAC 路线。先用运行实例证据定位解析、接入、TLS、转发、资源覆盖中的断点，再对该层做最小修复。诊断必须分别覆盖原生直连、独立解析直连、月语桥接以及 Steam 客户端实际路径，不再混用结论。

**Tech Stack:** C# / .NET 10、WPF、HttpClient、Sockets/SslStream、Windows CNG、当前用户证书存储、hosts 管理员助手、xUnit。

**Spec:** `D:\FloatDesk\docs\superpowers\specs\2026-11-09-steam-network-recovery-spec.md`，执行前完整阅读。

## 0. 交接事实：哪些已知，哪些仍未知

- 仓库 `D:\FloatDesk`；分支 `feat/settings-visual-redesign`；编写时 HEAD `18632bdf5df8994574f1ecbcb5c66491d0928456`，约 240 条工作树状态记录。HEAD 不包含当前所有实现，不能只比较 HEAD 或重新检出源码。
- 最新本地包：`D:\FloatDesk\artifacts\steam-community-1.4.24\publish\win-x64\YueYuOrb.exe`。用户反馈加速仍失败，**当前总状态为未修复**。
- 1.4.23 社区日志曾尝试 `54.234.18.200`、`104.244.46.93`、`2a03:2880:f10c:283:face:b00c:0:25de` 并超时；旧解析源为 AliDNS / DNSPod。
- 1.4.24 改为 Cloudflare / Google DoH 并发；临时工具调用正式上游连接器曾得到社区 HTTP 200、www 社区 302。它没有经过完整的运行实例 hosts/TLS 桥/Steam 客户端路径，**不能证明加速有效**。
- 新证据：`app-20261109.log` 中北京时间 12:27:27、12:27:28（UTC 04:27）社区出现 `NoPublicAddress`，`source=https-dns+system-dns`，约 3000ms。不能仅凭来源标签判断两个来源都完成查询，也不能据此断言用户运行的就是 1.4.24；先核对实例版本和真实查询阶段。
- `SteamNetworkResolver` 现有 DNS 总预算 4 秒、DoH 子预算 3 秒。端点解析、TCP/TLS/HTTP DoH 失败原因大多变成空结果。日志缺少具体 DoH 提供方、端点解析与请求阶段，需 R3 补足。
- `SteamCompatibilityDiagnostics` 的独立解析直连会替换 `ConnectCallback`；经过 hosts 的检测则依赖当前系统接入。它返回字符串、不能证明命中的是本实例，也没有完成客户端可用性验收。
- `SteamNetworkController.OnBridgeDiagnostic` 当前任意站点上游 TLS 成功可清除唯一的最后失败；商店成功可能掩盖社区失败，R8 验证并修正。
- 1.4.24 发布时 1427/1427 测试通过，Release 0 警告/0 错误。这是回归基线，不是功能已修复证据。已有字幕测试夹具同步改动必须保留，不再扩展本任务范围。

既有参考文档：

- `D:\FloatDesk\docs\superpowers\plans\2026-11-09-steam-reliability-fix.md`
- `D:\FloatDesk\docs\superpowers\plans\2026-11-09-steam-community-dns-repair.md`
- `C:\Users\Administrator\Documents\Codex\steam-reliability-2026-11-09\terra-final-report.md`
- `C:\Users\Administrator\Documents\Codex\steam-community-2026-11-09\publish-final.log`
- 临时生产连接探针 `C:\Users\Administrator\Documents\Codex\steam-community-2026-11-09\native`；不能用它替代桥接验收。

## Global Constraints / 强制边界

规格中的全部约束适用于每个任务。只修改下列白名单，新增文件也必须位于同一网络责任范围：

| 范围 | 现有文件或位置 | 用途 |
|---|---|---|
| 网络核心 | `D:\FloatDesk\src\FloatDesk.Windows\Network\Steam*.cs` | DNS、TLS、桥接、hosts、证书、诊断、生命周期 |
| 系统代理适配 | `D:\FloatDesk\src\FloatDesk.Windows\Network\WinInetProxyConfiguration.cs` | 仅发现代理租约缺陷时修改 |
| 设置模型 | `D:\FloatDesk\src\FloatDesk.Core\Models\SteamNetworkSettings.cs` | 兼容的网络选项，SchemaVersion=1 |
| 网络 UI | `D:\FloatDesk\src\FloatDesk.App\Views\SettingsWindow.Network.cs`、`ViewModels\SettingsViewModel.Network.cs` | 仅网络设置部分 |
| 运行入口 | `D:\FloatDesk\src\FloatDesk.App\AppRuntime.Network.cs` | 开停、状态和网络提示 |
| 必要公共接线 | `D:\FloatDesk\src\FloatDesk.App\AppRuntime.cs`、`App.xaml.cs`、`ViewModels\SettingsViewModel.cs` | 仅能提交网络相关窄小修改块，需在进度表解释必要性 |
| 测试 | `D:\FloatDesk\tests\FloatDesk.Windows.Tests\Steam*Tests.cs`、`D:\FloatDesk\tests\FloatDesk.Ui.Tests\SteamNetwork*Tests.cs` | 网络回归，不改其他功能测试 |
| 探针 | `D:\FloatDesk\tools\SettingsWindowProbe\Steam*.cs`、该目录 `Program.cs` | 仅新增网络探针入口，保留其他入口 |
| 文档 | 当前规格/计划、网络专用说明、`D:\FloatDesk\docs\user-guide.md` 的网络章节 | 不重写其他模块文档 |

禁止为本任务修改通用打包脚本、项目依赖或全局设置布局来掩盖问题；若发现确实无法在白名单完成，先提交最小范围变更说明，用户授权前不扩展。不得复制 Watt Toolkit 源码、规则表、节点配置或资源。

## Review Focus

1. DoH 端点本身 DNS/TLS 不可达，A/AAAA 或一个提供方超时；另一个成功结果不得丢失。R3–R4。
2. hosts 已指向本地，但 CEF 缓存、IPv6、QUIC、端口占用或其他接管导致未进本实例。R5。
3. TLS 上游成功但半关闭、取消或转发提前结束，使真实网页/资源失败。R6。
4. 商店成功掩盖社区失败，或检测走独立直连却显示加速成功。R7–R8。
5. 启动失败、权限取消、异常退出和并发修改后恢复破坏用户配置。R9。

## 证据与推进规则

执行时新建 `D:\FloatDesk\artifacts\steam-network-repair-evidence-<时间戳>`，不覆盖旧产物。每项记录：状态、实际时间、运行版本/模块哈希、前提条件、命令、结果、文件路径、结论边界。状态只允许 `未开始 / 进行中 / PASS / FAIL / BLOCKED / UNVERIFIED`，不得把后三者标为完成。

网络日志位于 `%LOCALAPPDATA%\FloatDesk\logs`；读取 `settings.json` 等配置时仅提取 SteamNetwork 允许字段，禁止输出其他模块的 API 密钥、凭据。证据优先保留脱敏结构化摘要，原始含内容日志不复制进包或仓库。

任务进度表：

| 项目 | 初始状态 | 必需证据 |
|---|---|---|
| R1 真实实例与基线 | 未开始 | 版本/哈希/网络配置快照 |
| R2 端到端复现 | 未开始 | 同一运行实例的断点表 |
| R3 安全诊断 | 未开始 | 提供方/阶段可区分，隐私测试 |
| R4 DNS 修复 | 未开始 | NoPublicAddress 真实根因 + RED/GREEN |
| R5 客户端接入 | 未开始 | Steam 请求进入本实例 |
| R6 TLS 与转发 | 未开始 | 严格验证 + 实际响应转发 |
| R7 社区与资源覆盖 | 未开始 | 社区/工坊及依赖结果 |
| R8 状态和设置 | 未开始 | 不误报、失败不跨域清除 |
| R9 恢复 | 未开始 | 正常/异常恢复前后差异 |
| R10 自动化回归与自审 | 未开始 | 完整测试、构建、范围审查 |
| R11 真实客户端验收 | 未开始 | 用户路径及出口边界 |
| R12 打包交接 | 未开始 | 包哈希与真实证据对照 |

---

## R1 — 冻结证据和确认运行实例

**Files:** 只读现有源码/日志；创建证据目录的 `baseline.md`、`scope-manifest.json`、`progress.md`。

- [ ] 记录 `git status --short`、当前分支/HEAD；备份白名单中计划修改的文件并计算 SHA256，区分当前既有工作与本次增量。不得新检出 HEAD 覆盖未提交实现。
- [ ] 查询运行中 YueYuOrb 的 PID、创建时间、可执行路径、版本、exe 与 `FloatDesk.Windows.dll` 哈希，核对是否为 1.4.24；若无权限，标记无法确认，使用最窄只读权限查询。
- [ ] 只读记录网络选项、hosts 中月语块、127.0.0.1:443 与 IPv6 本地监听归属、用户代理/PAC/WinHTTP、DNS 接口/默认路由及其他网络工具是否参与。只记录所需字段，不采集整机软件清单。
- [ ] 不终止现有应用。需要替换运行实例或重启 Steam 时，说明原因、给出待启动程序路径，取得用户操作/授权后继续依赖步骤。

**Gate:** 没有准确实例身份，不得把源代码探针结果归到用户正在用的版本。

## R2 — 用同一次操作定位断点

**Files:** 现有 `SteamNetworkController.cs`、`SteamTlsBridge.cs`、`SteamCompatibilityDiagnostics.cs`（本项先只读）；新建证据 `reproduction.md`。

- [ ] 在用户同一网络、相同站点选项下记录关加速与开加速结果，分别测试社区首页、一个公开社区页面、工坊首页及其关键资源。商店结果单列。
- [ ] 把每次操作关联到诊断操作 ID/时间段，建立五层表：DNS → 客户端本地接入 → 上游 TLS → 双向转发 → Steam/浏览器可见结果。
- [ ] 先复现最近的 `NoPublicAddress`：分别检查 DoH 提供方域名解析、TLS、POST 响应状态、DNS 回包解析、过滤后地址数、系统降级是否真实发生、剩余预算。
- [ ] 如果独立工具成功而月语失败，比较真实实例的账户、进程网络路径、运行版本、DoH 代理绕过、缓存键/TTL、超时配置和任务取消来源；不要先改超时或换第三套地址。
- [ ] 得出一个可以验证/推翻的根因假设；未定位则进入 R3 补证据，不开始广泛重写。

**Gate:** 交付可重复的失败步骤及至少一个确定的失败边界；假设与事实分列。

## R3 — 补足安全、可关联的网络诊断

**Files:** `SteamNetworkDiagnostics.cs`、`SteamNetworkResolver.cs`、`SteamUpstreamTls.cs`、`SteamTlsBridge.cs`；AppRuntime 网络日志接线；网络测试。

**Interfaces:** 保留现有 `SteamNetworkDiagnostic` 构造签名。增加只含受控值的可选 init 字段，例如 `OperationId`、`ResolverProvider`、`RecordType`、`AttemptStage`；所有写入层统一白名单校验。新增操作 ID 仅用于本次请求相关性，不作持久用户标识。

- [ ] 先增加失败测试：两个 DoH 端点一个 TLS 错误、一个超时，输出可区分；HTTP 200 但无 DNS 答案与回包解析拒绝可区分；原始异常带 URL/token 时不泄漏。
- [ ] 将受控阶段定义为 `endpoint-dns / doh-connect / doh-tls / doh-http / dns-parse / dns-filter / system-dns / upstream-tcp / upstream-tls / downstream-tls / transfer`，不直接写异常 Message。
- [ ] 记录提供方标识、A/AAAA、受控错误码、HTTP 状态（仅状态值）、过滤前后数量、耗时、预算是否用尽、是否缓存命中。不上报原始 DNS 包或正文。
- [ ] 源端和最终日志接线同时测试字段保留及脱敏；UI 不每次请求重绘/弹通知，日志有界且不逐字节输出。

**Gate:** 能从一次用户失败追到具体解析提供方和阶段；证据不足时 UI 明确显示未知，不统一误归类证书失败。

## R4 — 修复真实 DNS 失败，保留有效结果与预算

**Files:** `SteamNetworkResolver.cs`、`SteamDnsMessage.cs`（仅回包验证缺陷确实成立时）、`SteamDnsProviderTests.cs`、`SteamNetworkTests.cs`。

**Interfaces:** 保持 `ResolveAsync(string host, bool httpsDns, CancellationToken)`；内部 `ResolveCandidatesAsync(...)` 保留来源，R3 诊断字段不得丢失。

- [ ] 为 R2 确认的根因先写最小失败测试。必测：A 成功但 AAAA 悬挂；一个端点失败另一个成功；DoH 无答案/畸形/错误问题名；全体超时；调用方取消；缓存命中与实例重启；hosts 自回环拒绝。
- [ ] 审核当前 3 秒子预算与 4 秒总预算：DoH 端点域名解析是否已耗尽预算？系统降级是否因 hosts 指向本地必然无结果？不能只把字符串标为“DoH+系统”而未实际查询。
- [ ] 采用有界并发、按地址族保留成功结果、取消排空失败方；不得因慢 AAAA 丢掉已有 A，也不得永久排除后到但可用的 IPv6。缓存只存合格成功结果，取消不写负缓存，清缓存需有明确入口。
- [ ] 如确认 DoH 端点的启动解析有问题，可实现有证据的 HTTPS DNS bootstrap：仅用于受控提供方，仍以其原始域名进行 TLS/Host 验证；不能把提供方 IP 当作证书校验名，不能硬编码 Steam 业务 IP。bootstrap 地址及更新来源必须有依据并有失败降级。
- [ ] DoH 成功时不混合系统地址；仅失败/过滤为空时允许系统降级，拒绝本地 hosts 回环和不合格地址。DNS 成功但上游连接失败如需切换另一 DoH 来源，保持来源独立并受同一总预算，不无条件混合系统 DNS。
- [ ] 保持原有 30 秒上游总时限、4 秒 DNS 预算、35 秒外层保护为基线；只有测量证明需调整时才同步更新文档与超时测试，禁止随意全局加大时限。

**Gate:** 在真实运行实例中解释并消除 `NoPublicAddress` 根因，或准确证明当前所有解析路径不可达并标记 BLOCKED。不以一次外部查询成功结案。

## R5 — 确认 Steam 客户端确实经过月语

**Files:** `SteamHostsPatch.cs`、`SteamHostsLease.cs`、`SteamHostsHelper.cs`、`SteamProxyLease.cs`、`WinInetProxyConfiguration.cs`、`SteamTlsBridge.cs`，仅修改已证实有缺陷的部分；对应测试。

- [ ] 核对所有选定域名的实际 hosts 接入和真实目标地址；检查已存在 IPv6 hosts、DNS/CEF 缓存、应用内 DoH、QUIC/HTTP3 或其他代理接管，但不直接关闭它们。
- [ ] 判定没有接入、只接入部分域名、接入其他进程三种情况。为本实例加入不会泄漏内容的 operation/probe 关联标记，并能在诊断确认本地桥接计数与目标请求匹配。
- [ ] hosts/代理修改后只做必要的本应用缓存失效；需要用户重启 Steam 的情况给出准确提示，不能自动杀进程或清理 Steam 全部缓存。
- [ ] 如确认 IPv6 本地接入存在缺口，设计与 hosts 记录一致的监听/映射，先测试端口冲突、IPv4-only 与 IPv6-first，禁止为“修复”全局禁用 IPv6。
- [ ] 证书错误必须分清 Steam 下游是否不信任本地叶证书、系统/CEF 信任差异和上游证书拒绝。受约束客户端不接受本地证书时如实显示，不关闭其安全校验。

**Gate:** 用真实 Steam 请求证明已进入正确月语实例；没有这项证据，不进入“客户端加速已修复”结论。

## R6 — TLS 和字节转发的最小修复

**Files:** `SteamUpstreamTls.cs`、`SteamTlsBridge.cs`、`SteamNetworkService.cs`；`SteamUpstream*Tests.cs`、`SteamTlsBridgeTests.cs`、`SteamNetworkServiceTests.cs`。

- [ ] 先测原始域名/链/有效期拒绝、标准 SNI 成功、可选无 SNI 回退限制、30 秒总预算、取消时 socket/stream 释放和胜者取消败者；不削弱原测试。
- [ ] 用受控上游复现请求体、响应头/分块响应、较长响应、复用连接、任一侧 FIN/半关闭/取消；核对当前 `WhenAny + Cancel` 是否截断尚需传送的数据。只有复现截断才改转发结束逻辑。
- [ ] 若确需改变复制协调，明确 graceful EOF 与 abort 的差异，保留终止有界；不解压或重写网页正文，不降级证书策略，不存储请求/响应内容。
- [ ] 保留独立计数：下游接入、上游验证成功、正在传输、双向有字节、失败；一个 CONNECT 或握手不能计为页面成功。

**Gate:** 可证明严格 TLS 与正常响应传输都成立，并有受控负面用例；真实链路失败不得被成功计数掩盖。

## R7 — 社区、工坊及静态依赖的完整性

**Files:** `SteamNetworkPolicy.cs`、`SteamCompatibilityDiagnostics.cs`，必要时新增 `SteamNetworkProbe.cs`；相关网络测试。

- [ ] 从用户失败路径提取**域名级**依赖和重定向链；检查当前精确域名白名单是否漏掉实际社区资源。只记录域名、受控探针名、状态码，不记录用户页面路径和查询。
- [ ] 仅添加已核实为必需的 Steam 官方依赖，不能放行任意子域或全网代理；反例测试恶意后缀、非443端口、重定向到不允许域名必须拒绝/停止。
- [ ] 检测重定向时逐跳检查目标，禁止无约束跟随；区分正常登录跳转、认证需求、限流/验证码与网络传输失败。
- [ ] 工坊首页和至少一个不需登录的公开资源路径单独验收。资源根路径 404 不能证明实际 CSS/JS/图片可用；正文如需临时内存判别，不写日志/文件，不解析私人数据。

**Gate:** 不再只测 `/`；存在社区/工坊/关键资源的分别结果与失败归属。

## R8 — 修复“检测成功”误导和状态丢失

**Files:** `SteamCompatibilityDiagnostics.cs`、`SteamNetworkDiagnostics.cs`、`SteamNetworkController.cs`、网络设置 ViewModel/视图；`SteamNetworkControllerTests.cs`、`SteamNetworkSettingsTests.cs`。

**Interfaces:** 新增结构化 `SteamNetworkProbeResult`，字段至少为 `ProbeId / Route / Host / Stage / HttpStatus? / ReachedLocalBridge / ErrorCode / DurationMs`；`Route` 是 `SystemDirect / IndependentDnsDirect / LocalBridge`，`HttpStatus` 可空。保留 `DiagnoseAsync(...)` 字符串兼容包装供旧调用使用，内部和 UI 依据结构化结果判定。

- [ ] 失败测试：商店成功不能清除社区未恢复失败；独立解析直连成功不能显示“加速成功”；本地桥未命中不能显示“经月语可用”；停止/回滚/重开设置保留社区失败。
- [ ] 最后失败按允许域名或站点组隔离保存，明确的同目标成功才解除；无关 TLS 成功不清除，支持手动清除。旧单记录格式无损迁移，不触及其他模块设置。
- [ ] 网络设置页保留整体玻璃风格，显示启动状态、当前故障阶段、各站点结果、最后一次检测时间。把“启动成功”“独立直连成功”“通过月语访问成功”使用不同文案。
- [ ] 增加明确的网络诊断导出和本模块缓存清理/重试入口，仅导出脱敏信息；不改通用设置布局或其他标签。

**Gate:** 失败可见且不会被商店成功覆盖，检测路线与结论一致。

## R9 — 正常、失败与异常退出恢复

**Files:** `SteamHosts*`、`SteamProxyLease.cs`、`SteamCertificateAuthority.cs`、`SteamNetworkController.cs`；对应网络测试；必要时仅新增网络测试脚本。

- [ ] 真实测试前保存 hosts 原始字节摘要、月语块、当前用户相关根证书 thumbprint、月语 CNG key 名称、PAC/代理相关值与注册表值类型。
- [ ] 自动化验证启动中权限取消、证书安装拒绝、443被占、DoH不可用、重复启停、停止与请求并发；不得残留半启用状态。
- [ ] 异常退出测试只终止测试器自己启动且已核对 PID、路径、创建时间的独立测试进程，不能匹配名称终止用户月语或 Steam。使用独立日志/租约文件。
- [ ] 验证 hosts 内容有用户并发改动时，只去除月语块；代理被第三方接管时不覆盖第三方新值，显示恢复冲突；证书/密钥按归属清理。
- [ ] Windows 证书/UAC确认不能自动绕过；未完成真实授权的项目标为 BLOCKED 或 UNVERIFIED。

**Gate:** 逐项列前后差异及归属恢复证据；“程序退出了”不是恢复证明。

## R10 — 完整回归、自审和范围审计

- [ ] 运行所有 Steam 专项测试：

```powershell
Set-Location D:\FloatDesk
dotnet test tests/FloatDesk.Windows.Tests/FloatDesk.Windows.Tests.csproj -c Release --no-restore --filter FullyQualifiedName~Steam --logger "console;verbosity=minimal"
dotnet test tests/FloatDesk.Ui.Tests/FloatDesk.Ui.Tests.csproj -c Release --no-restore --filter "FullyQualifiedName~SteamNetwork" --logger "console;verbosity=minimal"
```

- [ ] 运行全套和构建，记录首跑失败与后续结果，不能只展示通过的一次：

```powershell
dotnet test FloatDesk.sln -c Release --no-restore -p:NuGetAudit=false --logger "console;verbosity=minimal"
dotnet build FloatDesk.sln -c Release --no-restore -p:NuGetAudit=false
git -c core.safecrlf=false diff --check
```

- [ ] 若缺少依赖，先 `dotnet restore FloatDesk.sln --locked-mode -p:NuGetAudit=false`；不升级依赖或改锁文件来绕过问题。产物占用时用独立 ArtifactsPath，并相应 restore。
- [ ] 审核 TLS 验证、DNS预算与取消释放、异常边界、日志隐私、回滚归属，以及任务白名单。和 R1 原文件逐一比较，不能把先前未提交实现当成本次改动。
- [ ] 其他模块测试失败只保留证据并单列；若阻塞发布，报告 BLOCKED，不修改该模块或用跳过开关伪造全绿。

**Gate:** 网络专项、完整回归、Release 0 警告/0 错误、范围审计通过；原生/Win11未验证项明确标注。

## R11 — 真实客户端验收：必须通过的最终门

- [ ] 在已经确认版本和接入路径的运行实例，执行开加速 → 社区 → 工坊 → 资源 → 停止 → 再开，至少三轮；每轮都有时间范围、站点结果、桥接命中与传输证据。
- [ ] 对照系统直连、独立解析直连与桥接结果；本来能直连的商店只作对照。不能用 curl 的 `--resolve` 绕过 DNS、改 `--insecure`、或临时 IP 得到200来代替真实路径。
- [ ] 另行检验干净网络条件需用户明确同意切换，不自动关闭其他软件。未能隔离时只声明现有网络结果，不能宣称无其他网络工具依赖。
- [ ] 若用户可见页面仍失败，回到 R2 依据实际断点修复；三次假设/修复仍失败时先审视“本地定向桥是否有可达上游”的架构前提，不能继续盲换 DNS/SNI。
- [ ] 如果 DNS/上游在当前网络客观无可达路径，交付清晰诊断与限制，状态保持 BLOCKED；引入远端中继是新架构，需要另行设计授权，不在本计划偷偷加入。

**Gate:** 实际客户端社区和工坊公开页面可用才可称“加速修复”；否则仅交付诊断改进测试包并明确未修复。

## R12 — 本地交付与可复查报告

- [ ] R10通过后可生成本地测试包；若R11未通过，文件/报告标记“诊断测试版”，不得标为正式修复版。
- [ ] 下一个未占用版本可从 1.4.25 起核对；选择全新任务产物目录，运行前确认不存在。标准脚本会递归删除指定产物目录，不能覆盖用户已有包。

```powershell
# 示例：核对版本和目录无冲突后再运行；不自动安装或推送。
Set-Location D:\FloatDesk
.\scripts\publish.ps1 -Version 1.4.25 -ArtifactRoot artifacts/steam-network-repair-1.4.25
```

- [ ] 使用现有发布流程保留整包既有分身/MCP payload，但不修改这些模块；校验 payload 清单、版本、exe/DLL 与 ZIP 内一致性、README/LICENSE/指南、SHA256。
- [ ] 报告按“根因事实 → 修改文件 → 测试证据 → 真实客户端结果 → 恢复结果 → 环境依赖 → 未验证项 → 包路径/哈希”排序。记录首跑失败，不隐去回滚/权限未完成。
- [ ] 更新 R1–R12 进度表；未通过真实客户端/恢复条件时不勾成 PASS。不自动提交、推送 GitHub或安装软件。

## 给接手 agent 的启动指令（可直接复制）

> 仅修复 D:\FloatDesk 的 Steam 网络加速模块。先读取 D:\FloatDesk\docs\superpowers\specs\2026-11-09-steam-network-recovery-spec.md 和 D:\FloatDesk\docs\superpowers\plans\2026-11-09-steam-network-agent-repair-plan.md，按 R1–R12 顺序执行。当前1.4.24用户反馈仍失败，最新社区日志为 NoPublicAddress；先确认真实运行版本并复现，不把独立直连HTTP200或测试通过视为加速修复。所有实现、测试、自审由当前执行模型完成，不委派子代理，不改网络白名单之外的功能，不自动commit/push。保留既有未提交工作和配置。逐项保存安全证据，只有实际Steam社区/工坊经本实例可用且恢复验证通过，才能宣称修复；其他情况如实标记BLOCKED/UNVERIFIED。需要真实用户进程/系统网络变更时遵守文档授权边界，继续完成不依赖该操作的工作。
