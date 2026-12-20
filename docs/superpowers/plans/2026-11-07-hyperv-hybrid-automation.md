# Hyper-V Hybrid Automation Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 将 Hyper-V 分身从“创建并挂载 ISO”完善为可配置、可联网、可自动安装、可部署 Agent、可配对并进入月语桌面视图的混合自动化流程。

**Architecture:** 保留现有 Hyper-V PowerShell 管理层作为唯一 VM 控制边界，在其上增加配置模型、预检/资源事务、安装状态机和 Agent 配对编排。首次创建走 ISO 无人值守安装，后续创建走已验证 VHDX 模板复制；桌面显示以月语视图和自动重连为主，`vmconnect.exe` 只作安装/排障备用入口。

**Tech Stack:** .NET 10 / WPF, PowerShell Hyper-V cmdlets, Hyper-V sockets, RDP/现有桌面视图, Windows DPAPI/Credential Manager, xUnit。

**Spec:** `docs/superpowers/specs/2026-11-07-hyperv-hybrid-automation-design.md`

## Global Constraints

- 保持 Windows 10 22H2 x64 和 Windows 11 x64 兼容。
- SchemaVersion 保持 `1`，旧配置必须可读取并使用安全默认值。
- 不记录密码、配对密钥、ISO 内容、来宾文字或任务敏感参数。
- 不默认启用 DDA；GPU-P 失败必须安全回退到虚拟显示适配器。
- 不删除外部 VM、外部 VHDX、用户选择的模板或共享网络。
- 所有新增生产代码遵守 TDD：先写测试并观察 RED，再实现 GREEN。
- 不使用 `git add -A`；每个任务只提交任务所属文件。

## Review Focus

- 用户选择系统盘以外的安装目录时，预检、创建、回滚和重新打开都必须使用同一绝对路径。
- `Get-VM`/PowerShell 在 0/1/多 VM、数字状态、空输出和非交互环境下不能误报或挂死。
- 外部交换机缺失、主机无网络、来宾 DHCP 失败和无网络模式必须产生不同的可操作状态。
- ISO 安装中途取消或断电后不能删除外部资源，也不能留下未标记的可误删 VM。
- Agent 未运行、密钥缺失、身份不匹配、Socket 暂时不可用和首帧黑屏必须支持重试/排障，不得伪报成功。
- 运行中资源修改必须明确区分热修改与需要关机的修改，不能只改本地设置。
- GPU-P/DDA 能力不足时不能影响主桌面显示或静默切换到危险配置。

### Task 1: Hyper-V configuration contracts and migration

**Files:**
- Create: `src/FloatDesk.Core/Models/HyperVAutomationSettings.cs`
- Modify: `src/FloatDesk.Core/Models/DesktopSessionSettings.cs`
- Modify: `src/FloatDesk.Core/Models/AppSettings.cs`
- Modify: `src/FloatDesk.App/ViewModels/SettingsViewModel.DesktopSessions.cs`
- Test: `tests/FloatDesk.Core.Tests/HyperVAutomationSettingsTests.cs`
- Test: `tests/FloatDesk.Ui.Tests/DesktopSessionSettingsTests.cs`

**Produces:** Immutable settings for install source, selected storage path, CPU, startup/max memory, disk size, switch, secure boot, GPU mode, unattended install, Agent deployment and view auto-open. Existing settings deserialize with defaults and validate without persisting secrets.

- [ ] Write tests for schema-v1 default migration, absolute path validation, resource bounds, GPU mode defaults, and password non-persistence.
- [ ] Run the focused Core/UI tests and observe RED for the new contract behavior.
- [ ] Implement records, enums, normalization and `AppSettings` integration without changing existing JSON schema version.
- [ ] Run focused tests and verify GREEN.
- [ ] Commit: `feat: add Hyper-V automation configuration contracts`.

### Task 2: VM storage, resource and switch discovery

**Files:**
- Modify: `src/FloatDesk.Windows/DesktopSessions/HyperVVirtualMachineManager.cs`
- Modify: `src/FloatDesk.Windows/DesktopSessions/PowerShellHyperVHost.cs`
- Create: `src/FloatDesk.Windows/DesktopSessions/HyperVResourceManager.cs`
- Test: `tests/FloatDesk.Windows.Tests/HyperVResourceManagerTests.cs`
- Modify: `tests/FloatDesk.Windows.Tests/HyperVVirtualMachineManagerTests.cs`

**Consumes:** Task 1 resource contracts.

**Produces:** Structured discovery of writable fixed drives/directories, free space, Hyper-V switches, VM resource state, and safe scripts to create/apply resources. All scripts return structured JSON and never depend on interactive prompts.

- [ ] Write RED tests for drive/path normalization, free-space minimums, switch parsing, resource script bounds, hot-change classification, and JSON 0/1/many shapes.
- [ ] Implement discovery and resource transaction APIs; add explicit disk path and switch parameters to create requests.
- [ ] Implement safe apply/rollback for CPU, memory, disk expansion, network and secure boot; reject shrink and unsafe running changes.
- [ ] Run focused Windows tests and verify GREEN.
- [ ] Commit: `feat: add Hyper-V storage and resource management`.

### Task 3: Network setup and diagnostics

**Files:**
- Create: `src/FloatDesk.Windows/DesktopSessions/HyperVNetworkManager.cs`
- Modify: `src/FloatDesk.Windows/DesktopSessions/HyperVVirtualMachineManager.cs`
- Modify: `src/FloatDesk.App/Views/SettingsWindow.HyperVManagement.cs`
- Test: `tests/FloatDesk.Windows.Tests/HyperVNetworkManagerTests.cs`

**Consumes:** Task 2 switch discovery and resource manager.

**Produces:** Switch selection, adapter connection, host/guest network readiness states, Default Switch fallback only when explicitly selected, and actionable errors for missing switch, disconnected adapter, DHCP, DNS or firewall problems.

- [ ] Write RED tests for switch types, missing switch, explicit no-network mode, safe adapter binding, and diagnostic classification.
- [ ] Implement network scripts and status records; never alter shared host networking without explicit action.
- [ ] Add a settings UI network selector and preflight result.
- [ ] Run focused tests and verify GREEN.
- [ ] Commit: `feat: add Hyper-V network selection and diagnostics`.

### Task 4: ISO/template creation workflow and rollback state machine

**Files:**
- Create: `src/FloatDesk.Windows/DesktopSessions/HyperVCreationWorkflow.cs`
- Create: `src/FloatDesk.Windows/DesktopSessions/HyperVUnattendedMediaBuilder.cs`
- Create: `src/FloatDesk.Core/Models/HyperVCreationState.cs`
- Modify: `src/FloatDesk.Windows/DesktopSessions/HyperVVirtualMachineManager.cs`
- Test: `tests/FloatDesk.Windows.Tests/HyperVCreationWorkflowTests.cs`
- Test: `tests/FloatDesk.Windows.Tests/HyperVUnattendedMediaBuilderTests.cs`

**Consumes:** Tasks 1–3.

**Produces:** Cancellable, resumable stages: preflight, storage, VM, media, first boot, Windows install, first login, Agent, pairing, view. Supports ISO and template sources, records owned resources, and offers keep-for-diagnostics versus cleanup on failure.

- [ ] Write RED tests for stage transitions, cancellation, idempotent resume, ISO injection safety, template copy isolation, and owned-resource rollback.
- [ ] Implement unattended media generation with DPAPI-protected credential handoff; do not write passwords to logs or settings JSON.
- [ ] Implement workflow orchestration and durable non-secret state; add timeout and explicit “waiting for guest” status.
- [ ] Implement template VHDX copy/expand path and mark successful installations as reusable templates.
- [ ] Run focused tests and verify GREEN.
- [ ] Commit: `feat: add Hyper-V hybrid creation workflow`.

### Task 5: Agent deployment, pairing and guest readiness

**Files:**
- Create: `src/FloatDesk.Windows/DesktopSessions/HyperVGuestAgentProvisioner.cs`
- Modify: `src/FloatDesk.SessionAgent/HyperVAgentListener.cs`
- Modify: `src/FloatDesk.App/AppRuntime.DesktopSessions.cs`
- Modify: `src/FloatDesk.Windows/DesktopSessions/HyperVSessionBackend.cs`
- Test: `tests/FloatDesk.Windows.Tests/HyperVGuestAgentProvisionerTests.cs`
- Test: `tests/FloatDesk.Windows.Tests/HyperVSessionBackendTests.cs`

**Consumes:** Task 4 workflow and existing pairing protocol.

**Produces:** Agent payload hash validation, first-boot deployment, startup registration, endpoint reporting, DPAPI pairing secret creation, and structured readiness errors replacing the opaque `UnavailableHyperVGuestAgentProbe` path.

- [ ] Write RED tests for manifest mismatch, missing Agent, wrong VM identity, stale BootId, missing secret, successful pairing and retry.
- [ ] Implement provisioning through a documented trusted channel (unattended ISO/virtual media first); never execute an unverified guest payload.
- [ ] Implement a production guest probe/endpoint lifecycle and wire it into the Hyper-V backend.
- [ ] Add structured user actions: install Agent, retry pairing, open troubleshooting console, stop VM.
- [ ] Run focused tests and verify GREEN.
- [ ] Commit: `feat: automate Hyper-V Agent provisioning and pairing`.

### Task 6: Desktop view reliability and black-screen recovery

**Files:**
- Modify: `src/FloatDesk.App/DesktopSessions/RdpChildSessionHost.cs`
- Modify: `src/FloatDesk.App/DesktopSessions/RdpChildSessionLauncher.cs`
- Modify: `src/FloatDesk.App/Views/DesktopSessionWindow.xaml`
- Modify: `src/FloatDesk.App/Views/DesktopSessionWindow.xaml.cs`
- Create: `src/FloatDesk.App/DesktopSessions/DesktopViewConnectionMonitor.cs`
- Test: `tests/FloatDesk.Ui.Tests/DesktopViewConnectionMonitorTests.cs`
- Test: `tests/FloatDesk.Ui.Tests/DesktopSessionWindowTests.cs`

**Consumes:** Task 5 paired identity and transport.

**Produces:** Own desktop view as the normal display, first-frame and no-update detection, bounded reconnect, clear state messages, and a fallback console button. The console remains a troubleshooting tool and is not restyled by injecting into Microsoft UI.

- [ ] Write RED tests for first-frame timeout, no-update timeout, reconnect backoff, cancellation and successful recovery.
- [ ] Implement monitor and reconnect without blocking the WPF dispatcher.
- [ ] Apply YueYu visual tokens to the desktop view chrome and status bar while preserving the actual guest display.
- [ ] Run focused UI tests and verify GREEN.
- [ ] Commit: `fix: recover Hyper-V desktop view connections`.

### Task 7: Settings wizard and runtime resource editing

**Files:**
- Modify: `src/FloatDesk.App/Views/SettingsWindow.HyperVManagement.cs`
- Modify: `src/FloatDesk.App/Views/SettingsWindow.DesktopSessions.cs`
- Modify: `src/FloatDesk.App/ViewModels/SettingsViewModel.DesktopSessions.cs`
- Create: `src/FloatDesk.App/Views/HyperVCreationWizard.cs`
- Test: `tests/FloatDesk.Ui.Tests/HyperVCreationWizardTests.cs`

**Consumes:** Tasks 1–6.

**Produces:** Ice-blue glass stepper: source, location, resources, network/GPU, Windows/Agent, preflight and execution. Allows storage path selection, CPU/memory/disk editing before creation, and safe post-creation editing with restart requirements.

- [ ] Write RED tests for location selection, resource binding, preflight blocking, legacy configuration display, and running/offline edit behavior.
- [ ] Implement the wizard using existing WPF controls/styles; show host free space and selected switch status.
- [ ] Add “应用资源” behavior that confirms actual Hyper-V state before saving local settings.
- [ ] Add clear Agent pairing and black-screen recovery actions.
- [ ] Run focused UI tests and verify GREEN.
- [ ] Commit: `feat: add Hyper-V creation wizard and resource controls`.

### Task 8: GPU capability detection and safe fallback

**Files:**
- Create: `src/FloatDesk.Windows/DesktopSessions/HyperVGpuManager.cs`
- Modify: `src/FloatDesk.Windows/DesktopSessions/HyperVResourceManager.cs`
- Modify: `src/FloatDesk.App/Views/SettingsWindow.HyperVManagement.cs`
- Test: `tests/FloatDesk.Windows.Tests/HyperVGpuManagerTests.cs`

**Consumes:** Tasks 2 and 7.

**Produces:** capability-only detection for virtual display, GPU-P and DDA; automatic mode chooses GPU-P only when verified, otherwise virtual display. DDA requires explicit confirmation and records isolation impact.

- [ ] Write RED tests for unsupported GPU-P/DDA, resource conflicts, host-display protection, and automatic fallback.
- [ ] Implement read-only capability probe first; apply only validated mode with reversible scripts.
- [ ] Add UI warnings and prevent silent DDA activation.
- [ ] Run focused tests and verify GREEN.
- [ ] Commit: `feat: add safe Hyper-V GPU mode detection`.

### Task 9: End-to-end evidence, packaging and documentation

**Files:**
- Modify: `docs/manual-desktop-sessions.md`
- Modify: `docs/user-guide.md`
- Create: `docs/superpowers/plans/2026-11-07-hyperv-hybrid-automation-progress.md`
- Modify: `scripts/publish.ps1`
- Test: `tests/FloatDesk.Ui.Tests/HyperVEndToEndEvidenceTests.cs`

**Consumes:** Tasks 1–8.

**Produces:** Evidence matrix, troubleshooting instructions, package payload validation and a test build ready for manual Windows 10/11 validation.

- [ ] Write RED tests for payload inclusion, manifest/hash validation, and diagnostic state completeness.
- [ ] Implement documentation and package validation; no claim of end-to-end completion without real guest evidence.
- [ ] Run full serial Release suite and Release build; record test totals, warnings, errors and manual gaps.
- [ ] Perform real Windows 10 evidence: ISO install, selected storage, network, resource changes, Agent, pairing, first frame, reconnect and cleanup.
- [ ] Perform Windows 11 evidence or explicitly record it as unverified.
- [ ] Commit: `docs: record Hyper-V hybrid automation evidence`.

## Verification Commands

```powershell
dotnet test FloatDesk.sln -c Release --no-restore -p:NuGetAudit=false -- xunit.parallelizeTestCollections=false xunit.maxParallelThreads=1
dotnet build FloatDesk.sln -c Release --no-restore -p:NuGetAudit=false
git diff --check
```

No task may claim the full workflow is complete without real guest evidence for Agent deployment, pairing, network access, first frame, reconnect, and cleanup.
