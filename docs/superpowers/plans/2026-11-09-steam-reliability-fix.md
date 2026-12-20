# Steam reliability fix — 1.4.23

方案裁定：gpt-6.1-sol / medium，agent 01a1be26-3a02-7122-8470-160094af86df (Zeno)。首个 Sol 调用超过 12 分钟未返回，已关闭；本方案由同型号紧凑重试完成。用户授权顺序：Sol 确定方案 → gpt-6-luna / max 修复 → gpt-6.1-terra / medium 测试 → 同一 Luna 构建程序与便携包。6.1 Luna 不可用，用户明确接受 6 Luna max 替代。

## Sol 确定的方案

### 连接策略
- 默认原始域名 SNI，连接指定公网 IP，HTTP Host 原样保留。
- 始终验证原始域名、可信证书链和有效期；证书验证失败不得切换模式绕过。
- 无 SNI 只作为用户显式启用的兼容选项，默认关闭。先标准 SNI；仅证书验证前的 TLS reset、握手失败或超时允许回退，同一 IP 一次、每请求最多两个 IP；HTTP 与证书错误不触发回退。
- 单次上游建立统一不可续期 30 秒总截止，包含 DNS、排队、连接、握手和回退；外层 35 秒保护。
- DNS 最多 4 秒，候选最多 6 个，至多并发 2 路、第二路错开 250ms，每路 TCP+TLS 至多 4 秒并受剩余总预算限制。标准候选优先；无 SNI 不挤占未尝试标准候选。
- 首个验证成功者胜出，取消并释放其余尝试；停止取消所有任务。

### DNS 与地址
- DoH 和系统 DNS 不无条件混合，保留来源。
- 仅 DoH 失败、超时或过滤后为空时才系统降级；DoH 有有效地址但连接失败不系统降级。
- 仅全球可路由单播；明确拒绝 2001:2::/48、回环、私网、链路本地、文档、基准、多播、未指定、保留段。映射 IPv4 的 IPv6 归一化判断。
- 系统降级拒绝 hosts 指向自身与已知合成/重定向地址；无合格地址则明确失败。

### 诊断与状态
- 分别统计下游 TLS 接入、上游验证成功、实际双向传输，另有活动上游、双向字节数和失败数。
- 日志仅域名、合格公网 IP、来源、SNI 模式、阶段、耗时、受控错误码、证书验证结果，不写原始异常全文。
- 禁止正文、完整 URL/查询、Cookie、密码、私钥和敏感证书材料。
- 最后失败独立于生命周期保存，停止、回滚、对象销毁和 UI 每秒刷新都不清除。下一次明确成功或用户清除后再解除。
- 运行状态与最后失败分开展示；启动回滚后仍显示启动失败原因。

### 安全和边界
保留现有证书/hosts/CNG 密钥、管理员管道身份校验、正常和异常恢复。CA 密钥内存；已授权当前用户受保护临时 CNG 叶密钥，不扩大信任，不绕过 Windows 确认。
不禁用或修改 Mihomo/AGUnlocker；不安装其他软件；不记录内容。保留大量既有未提交工作，不 reset、不批量暂存、不 commit/push。
Windows 10 22H2 / Windows 11 x64，.NET 10，SchemaVersion=1。只修改网络层、App 网络接入/设置、相关 Steam 测试和指南。

## 执行与门槛
- [x] Luna max 实现与聚焦回归完成；修复和复测证据见协调目录中的 `luna-repair-report.md`、`luna-retest-repair-report.md`、`luna-counter-test-fix-report.md`。
- [x] Terra medium 完成基线审查、完整 Release 门禁并批准有限本地包；Windows 10 设置窗口探针此前通过。Windows 11、原生 hosts/trust/proxy 崩溃恢复快照仍未验证，见 `terra-final-report.md`。
- [x] 两项 P2 与转发计数测试竞态已由 Luna 修复并交 Terra；最终完整门禁通过，见 `terra-final-report.md`。
- [x] Terra 通过后构建 1.4.23 程序与便携 ZIP，并完成 Agent/Client/Broker/MCP payload、文档、ZIP 内容及 SHA256 核验，见协调目录 `package-report.md`。

纯逻辑、受控故障、原生 Windows、当前网络证据分开记录。实际商店/社区/工坊/资源测试需上游与传输证据，不以接入数/构建/模拟通过代替。
当前存在 TUN/AGUnlocker，独立网络未隔离必须标明；不能擅自关闭。Windows 11 等缺少真实设备的项目标注未验证，可交付范围清晰的本地测试包，不宣称独立网络全修复。

## 协调与审查材料
源码基线：C:\Users\Administrator\Documents\Codex\steam-reliability-2026-11-09\baseline（35 文件）。同级 baseline-manifest.json、git-status-before.txt、test-gate.md、progress.md。
原始分析：docs/superpowers/plans/2026-11-09-steam-failure-analysis.md。

## 完成证据（2026-11-09）

- 发布命令：`scripts/publish.ps1 -Version 1.4.23 -ArtifactRoot artifacts/steam-network-1.4.23`；目标目录运行前不存在。脚本退出码 0。
- 发布流程 Release 测试：1,423/1,423 通过，0 失败、0 跳过（Core 218、Infrastructure 143、Windows 328、UI 734）；Release 构建 0 警告、0 错误。
- payload verifier 通过，10 项必需文件齐全；Coordinator ZIP 校验 1,410 entries、10 项必需 payload 一致、版本 1.4.23，portable ZIP SHA256 `39241ab7655bd232dae18055cbc49a0df8b22915fcc5edb096ef8adfbfaae651`。20 个预发布源码哈希未变。
- 发布指南与源文件及 portable ZIP 内 `docs/user-guide.md` 完全一致，SHA256 `864af74638e4b90c63d5cf9185ae3f4864d8c5e7c5b7edb12f624795d6cbf506`。
- 日志与报告：`C:\Users\Administrator\Documents\Codex\steam-reliability-2026-11-09\publish-1.4.23.log`、同目录 `package-report.md` 与 `terra-final-report.md`。
- Windows 11、原生 hosts/trust/proxy 崩溃恢复快照、过期证书原生握手、真实 Steam 流量及独立加速仍未验证；本次产物范围是有限本地测试包。
