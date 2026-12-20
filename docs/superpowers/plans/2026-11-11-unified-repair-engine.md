# Unified Diagnosis and Repair Engine Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 统一故障采集、规则匹配、受控修复、实际验证和脱敏归档，优先覆盖本地分身与 Hyper-V 的已知问题。

**Architecture:** 事实采集器生成带来源和状态的快照；纯规则将快照映射为问题及固定动作；串行事务执行器在授权、资源锁和重读前提下执行并验证；事件和故障档案持久化。现有兼容性、环境修复、MCP/助手和日志模块只通过类型化接口接入。

**Tech Stack:** .NET 10/C#、WPF、Windows API、现有测试项目；配置 SchemaVersion=1。

**Spec:** `docs/superpowers/specs/2026-11-11-unified-repair-engine-design.md`

## Global Constraints

- Windows 10 22H2 / Windows 11 x64；不捆绑 ISO、驱动或本地模型。
- 不自动重启、关闭安全组件、接管未知会话、删用户 VM 或更改第三方代理；不得把构建/模拟测试当成实机修复证据。
- 密钥、密码、聊天、网页状态、原始转储默认不归档；规则包不能执行任意命令。
- 保留现有未提交工作，逐文件修改；没有发布请求不推送 GitHub。

## Review Focus

- 权限拒绝或命令超时：应为未知，不能当作组件缺失。
- 重启或升级后的旧事务：只复查，不重放旧系统命令。
- 近期未解释 BugCheck：阻止自动虚拟化批量变更并保留证据。
- 同时来自 UI、MCP、助手的修复：同资源只能有一个执行者。
- 导出包含旧日志：二次脱敏后仍不得泄露用户路径或正文。

### Task 1: 统一事实、问题和规则契约

**Files:** 新增 `src/FloatDesk.Windows/Diagnostics/RepairFacts.cs`、`RepairRule.cs`、`RepairRuleCatalog.cs`；测试 `tests/FloatDesk.Windows.Tests/RepairRuleTests.cs`。

- [x] 写首批失败测试：正常/异常/未知/不适用、宿主/来宾目标隔离。
- [x] 跑聚焦测试并确认 RED（新增契约不存在，编译失败）。
- [x] 实现首个纯规则匹配；仅建议固定 `install-webview` 动作 ID，不执行动作。
- [x] 跑聚焦测试确认 GREEN；5/5，通过时已有 SessionAgent CA1305 警告。
- [x] 拒绝过期、未来时间和矛盾证据；RED→GREEN 回归通过。
- [ ] 补齐严重度优先级和规则签名/版本约束后方可称 Task 1 完整。

### Task 2: 统一扫描与已有检查集成

**Files:** `CompatibilityInspector.cs`、`WindowsEnvironmentHealth.cs`、新增 `RepairSnapshotCollector.cs`；对应 Windows.Tests。

- [ ] 写失败测试：WTS、Hyper-V PowerShell、WebView2、OCR、服务查询失败与确证缺失区分。
- [ ] 接入现有只读采集器，按功能和宿主/来宾目标分层；限制时间、大小和查询并发。
- [ ] 校验真实本机只读采集，记下未能覆盖的来宾和另一台机器。

### Task 3: 故障档案与安全导出

**Files:** 新增 `src/FloatDesk.Infrastructure/Diagnostics/IncidentStore.cs`、`IncidentExporter.cs`；复用 `DiagnosticLogPolicy`；Infrastructure.Tests。

- [ ] 写失败测试：原因已确认/疑似/未知、重复聚合、原子写入、损坏记录、容量上限、导出脱敏和 ZIP 白名单。
- [ ] 实现事件关联和固定导出条目；路径匿名化与大小上限；敏感附件只能显式另选。
- [ ] 验证旧日志二次脱敏、无密钥/正文/原始异常/VM 磁盘及损坏档案不致崩溃。

### Task 4: 修复事务、安全门禁和重启续接

**Files:** 新增 `src/FloatDesk.App/Repair/RepairCoordinator.cs`、`RepairJournal.cs`、`RepairActionRegistry.cs`；App/Ui.Tests。

- [ ] 写失败测试：重复请求、并发、撤权、前置事实变化、超时、取消、待重启、重启后复查、达到重试上限。
- [ ] 固定动作白名单，按资源串行；系统事务不能被取消强杀；记录前后事实和补偿结果。
- [ ] 接入现有修复动作及 ProductOperationService；从真实后验事实决定状态。

### Task 5: 本地分身与 Hyper-V 首批故障规则

**Files:** `RepairRuleCatalog.cs`、`EnvironmentRepairPlan.cs`、`CompatibilityPolicy.cs`、相关 DesktopSessions 诊断；Windows.Tests/Ui.Tests。

- [ ] 写失败测试：BrokerChildSessionMismatch 身份证据、查询失败、旧 Broker 版本、管理模块缺失、Get-VM 失败、待重启、0x800f081f、无交换机、来宾认证失败。
- [ ] 只对已证明自有组件开放修复；物理/嵌套支持未知时阻止危险安装。
- [ ] 在隔离 VM 中验证安装/重启/来宾链路；不能实测的规则标诊断规则而非修复已验证。

### Task 6: 其余功能规则与功能验证

**Files:** `RepairRuleCatalog.cs`、各功能状态探针；Windows/Ui.Tests。

- [ ] 分批加入浏览器、助手、截图/OCR、亮度/音频、网络加速、配置存储规则。
- [ ] 每项至少验证一个真实功能边界；无法安全自动修改的情况输出证据和人工路径。
- [ ] 检查旧“安装运行时”泛化建议不会掩盖目录权限、窗口穿透或代码错误。

### Task 7: 设置 UI、MCP 和助手接入

**Files:** `SettingsWindow.Compatibility.cs`、`SettingsWindow.EnvironmentRepair.cs`、`ProductOperationService.cs`、McpServer/Assistant 桥接和 Ui.Tests。

- [ ] 写失败测试：只读权限、修复预览/确认、任务进度、导出、来宾不能隐式修改宿主。
- [ ] 增加统一“诊断与修复”入口，原入口跳转；显示待重启/部分解决/未知/需人工处理。
- [ ] MCP 与助手使用同一权限和作业状态，所有变更在执行前重新验权。

### Task 8: 规则更新与跨机器验收

**Files:** 新增 `RepairRulePackageVerifier.cs`、文档和测试。

- [ ] 验证签名、兼容范围、版本回退、撤销和大小/深度限制；更新不能添加执行器。
- [ ] 检查规则来源与日期；保留离线内置版本。
- [ ] Win10/11、新安装系统、嵌套 VM、重启前后、疑似崩溃环境分层验收，记录真实成功率分母和不可测项。
- [ ] 完整 Release 测试、构建、脱敏包检查、体积差值及新目录便携包；交接文档逐项区分模拟和实测。

## Progress

2026-11-12 续做：首个便携测试包 1.4.57 已通过完整 Release 测试 1743/1743，构建 0 错误、51 条分析警告；随后自审发现并修复设置与 MCP 执行器之间的进程内并发和构造后事务日志漏读，相关测试先失败后 6/6 通过。MCP 授权现在传到执行入口，在扫描后、系统动作前再次检查；UI 和 MCP 同时重新读取规则适用性。原生外框测试原先使用 PrintWindow 读取 WPF 窗口，中心像素也无法采到；改为仅在屏幕像素能确认探针可见时检查边缘，否则记录 UNAVAILABLE，仍验证窗口区域和外框约束。环境中的真实边缘像素尚未得到可见屏幕验证。最终包需在这些后续修改后重新构建。

2026-11-12 最终测试包：`artifacts/release-1.4.57-verified`；完整 Release 测试 Core 218、Infrastructure 230、Windows 458、UI 838，共 1744/1744 通过；构建 51 条分析警告、0 错误。`git diff --check` 通过。便携 ZIP SHA256 `3a3df687f9618a3467b70b1cfafb4603e6f7e65f03e0531d0d9ea3cdb4c5dbaa`，ZIP 内含 `project-handover-1.4.57.md`、`repair-rule-catalog.md` 与可执行文件。未运行会停止用户进程的 smoke 脚本，未安装组件或进行真实系统修复。51 条警告涉及原有未提交探针/窗口等代码，不应称为无警告构建。

进度裁定：当前为第一阶段诊断与安全修复的测试版，不代表 Task 1–8 全部完成。真实系统组件启用、跨重启、不同物理机、Win11 和 VM 来宾链路未演练；规则签名更新、完整事实采集、跨进程资源锁及可信根因关联仍待实施。已有诊断与导出可以帮助继续定位，但不能保证规避蓝屏或修复全部环境问题。

2026-11-12：Task 1 最小规则切片已 RED→GREEN，Windows 聚焦测试 8/8。规则拒绝过期、矛盾、未知、跨目标证据；现有兼容性报告经新门禁，设置和 MCP 入口在关键状态未知或近期崩溃时不会提出系统修复。子会话查询错误保留为未知事实。仅明确的 WebView2 运行时缺失事实可提出固定动作。Task 3 最小故障档案已 RED→GREEN，Infrastructure 聚焦测试 2/2；兼容性扫描异常、修复异常和失败退出码可保存脱敏摘要，设置页可导出最近档案。Task 4 独立执行器首批 RED→GREEN，事务测试 2/2；退出成功仍需读回、重复 ID 不重跑、撤权拒绝动作。该执行器尚未接到实际修复流程。完整 Release 测试在后两项改动之前退出 0，Core 218、Infrastructure 217、UI 835；Windows 套件通过，完整计数未保留。完整构建在后两项改动之前 0 错误、50 条现有警告。未实测主机安装、重启或真实来宾修复。Task 1 完整规则模型、Task 2 全部采集、Task 3 时间线/容量、Task 4 持久化与接线、Task 5–8 仍未完成。尚无新包。
