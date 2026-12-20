# Hyper-V Hybrid Automation Design

## Intent

让月语悬浮球可以从 Windows ISO 或已安装模板自动创建可用的 Hyper-V 桌面分身，并在虚拟机进入 Windows 桌面后自动完成网络初始化、SessionAgent 部署、配对和月语桌面视图连接。

## Current Findings

- 当前 ISO 流程只创建第二代 VM、动态 VHDX、CPU/内存、DVD 和交换机配置，不执行 Windows 安装、Agent 部署或配对。
- 当前 Hyper-V 后端使用未配对探针，因此 VM 启动后会返回 `HyperVGuestAgentNotPaired`，不会创建月语视图。
- `vmconnect.exe` 可用于故障排查，但存在进入系统后黑屏、画面不刷新、重新连接后恢复的问题，不能作为正常产品视图。
- 当前创建路径固定在 `%LOCALAPPDATA%\\YueYuOrb\\HyperV`，需要改为用户可选择的完整目录。
- 当前创建默认使用 `Default Switch`，无法覆盖主机网络不可用、交换机缺失、来宾 DHCP 失败等情况。

## Goals

- 首次使用支持 ISO 无人值守安装。
- 后续支持已安装基础 VHDX/模板复制，减少重复安装。
- 创建前可配置并预览 CPU、内存、磁盘、安装位置、网络、安全启动和 GPU 模式。
- 安装完成后自动检测 Windows、部署 Agent、建立受保护配对、打开月语桌面视图。
- 支持关机后在设置中修改资源；运行中只应用 Hyper-V 明确支持的热修改。
- 网络失败、ISO 启动失败、Agent 未上线和配对失败均提供可操作诊断，并清理未完成资源。
- 保持 Windows 10 22H2 x64 和 Windows 11 x64 兼容；不改变 SchemaVersion 1。

## Non-goals

- 不把 `vmconnect.exe` 伪装成月语玻璃窗口；它只作为备用控制台。
- 不默认启用 DDA 独占直通；DDA 可能占用宿主机 GPU 并导致宿主机显示异常。
- 不在没有明确授权和能力检测时修改宿主机网络、显卡驱动、WSL 或其他虚拟化组件。
- 不将 Windows 密码、配对密钥、ISO 内容或任务文本写入普通设置、日志或活动记录。

## Approaches

### A: ISO-first

每次都从 ISO 生成无人值守安装并部署 Agent。流程完整但安装慢、受 ISO 版本差异影响大，重复创建成本高。

### B: Template-first

用户先准备一台已安装 Windows 的基础 VM，月语复制 VHDX 并完成 Agent 配对。稳定快速，但首次准备仍需要人工操作。

### C: Hybrid (selected)

首次使用走 ISO 无人值守安装；安装成功后可登记为基础模板，后续优先从模板复制。模板不可用时回退到 ISO。该方案兼顾一键体验、稳定性和故障恢复，是当前项目最合适的路线。

## User Flow

### Create from ISO

1. 用户点击“从 ISO 创建”。
2. 选择 VM 名称、ISO、安装位置和虚拟磁盘位置。
3. 设置 CPU、启动/最大内存、磁盘容量、网络交换机、安全启动和 GPU 模式。
4. 设置 Windows 本地账户；密码使用 Windows DPAPI 或 Credential Manager 加密保存。
5. 选择自动安装、自动登录、Agent 自动部署和完成后打开视图。
6. 月语执行预检：ISO 可读、目标目录可写、磁盘空间充足、交换机存在、Hyper-V 管理模块可用、资源范围合法。
7. 创建 VM，挂载 ISO 和无人值守介质，首启进入 Windows 安装。
8. 轮询安装阶段，不阻塞设置窗口；显示阶段、预计状态和可取消操作。
9. Windows 首次进入桌面后，通过临时安装通道部署 Agent。
10. Agent 启动后通过 Hyper-V Socket 回报受保护身份，月语完成配对。
11. 关闭安装介质，切换到 VHDX 启动并打开月语桌面视图。
12. 成功后可将该 VHDX 登记为基础模板。

### Create from template

1. 用户选择已登记模板或导入基础 VHDX。
2. 选择目标目录和资源配置。
3. 月语复制/扩展 VHDX，创建差分盘或独立副本。
4. 配置交换机和 GPU 模式。
5. 启动 Windows，检测 Agent 身份和配对状态。
6. 必要时执行首次启动初始化；完成后打开月语桌面视图。

## Resource Configuration

- CPU：2–128，默认 4；运行中修改前提示是否需要关机。
- 内存：启动内存和最大内存，默认启动 4096 MiB；校验宿主机可用内存并保留安全余量。
- 磁盘：用户选择目录，默认不再强制使用系统盘；目录必须是绝对路径且可写。
- 磁盘大小：创建前设置动态 VHDX 容量；扩容需要确认，不自动缩容。
- 网络：Default Switch、外部交换机、内部交换机和无网络；创建前枚举并验证。
- 安全启动：默认开启；Windows ISO 不兼容时提供明确诊断，不自动静默关闭。

## GPU Modes

1. **自动**：优先尝试 GPU-P，失败时回退到虚拟显示适配器。
2. **虚拟显示适配器**：默认兼容模式，保证宿主机显示正常。
3. **GPU-P 实验性共享**：先检测 Windows 版本、驱动、GPU 分区能力和现有分区资源；失败时不启动 VM，并提供回退按钮。
4. **DDA 独占直通**：明确标记为实验性和独占；启用前要求确认宿主机可能失去该 GPU，不能在主桌面 GPU 上默认执行。

GPU 配置必须可回滚。月语不能把 GPU-P/DDA 失败伪装成普通网络或 Agent 错误。

## Network Reliability

- 创建前验证交换机存在并显示类型、绑定物理网卡和可用状态。
- 为 VM 网卡设置稳定名称和连接状态，避免只依赖 `Default Switch`。
- Agent 首次上线前执行来宾网络状态探测：网卡、DHCP、默认网关、DNS 和 Hyper-V Socket。
- 主机网络不可用时仍允许 Hyper-V Socket 本地配对；网络修复后再启用外部网络功能。
- 失败状态区分：交换机不存在、网卡未连接、DHCP 未获得地址、DNS 失败、来宾防火墙阻止和 Agent 未运行。

## Agent and Pairing

- Agent 包随月语发布，使用 SHA-256 manifest 校验，禁止从不受信任路径直接执行。
- 配对密钥只通过 DPAPI 保护存储，并通过一次性引导通道传输。
- Agent 回报 VM ID、服务 ID、登录实例、Windows 会话、用户 SID、Boot ID 和登录时间。
- 宿主机验证所有身份字段与当前 VM 绑定，不接受只凭名称或网络地址的配对。
- `HyperVGuestAgentNotPaired` 改为结构化状态，界面直接提供“安装 Agent”“重试配对”“打开控制台”三个动作。

## Desktop View and Black-Screen Recovery

- 正常视图使用月语承载的 RDP/桌面视图，不依赖原生控制台画面。
- 保留 `vmconnect.exe` 作为安装和故障排查入口。
- 视图连接增加自动重连、连接状态、首帧超时和画面无更新检测。
- 黑屏或首帧超时不直接宣称 VM 启动失败；显示“虚拟机已运行，正在重新连接显示通道”。
- 连接失败时允许重新连接、打开控制台、重启 Agent和停止环境。

## Runtime Resource Changes

- 设置页面显示当前资源、目标资源和应用状态。
- CPU、内存、网络和 GPU 修改按照 Hyper-V 能力判断是否需要关机。
- 磁盘扩容必须先确认并检查宿主机空间；不支持安全缩容。
- 所有修改使用单一事务脚本，失败时保持原配置并显示 PowerShell 错误分类。
- 运行中修改后刷新 VM 状态，禁止仅更新本地设置而不确认 Hyper-V 实际值。

## Failure and Rollback

- 创建阶段记录明确状态：预检、创建磁盘、创建 VM、挂载介质、首启、安装、Agent、配对、视图。
- 任一阶段失败时按阶段清理；已存在的外部 VM、用户选择的模板和共享网络不删除。
- 新建 VM 只允许在带有 `YueYuOrb:managed` 标记且路径符合月语创建根目录时自动删除。
- 取消安装不会强制删除用户明确保留的 VM，界面提供“保留以便排查”或“清理全部”选择。
- 日志只记录阶段、错误类型、VM ID 和状态，不记录密码、配对密钥或来宾内容。

## UI Direction

- Hyper-V 管理卡片继续使用当前冰蓝玻璃、深色背景、圆角按钮和统一状态文本。
- 创建流程使用分步面板：安装来源 → 位置 → 资源 → 网络/GPU → Windows/Agent → 预检 → 执行。
- 资源设置使用滑块和数值输入双向同步，显示宿主机可用余量。
- 控制台按钮改为“安装/排障控制台”，避免用户误以为它是正常桌面视图。
- 状态显示阶段、进度、可执行下一步和回滚操作，不只显示原始 PowerShell 异常。

## Verification Evidence Required

- 单元测试：路径、资源、网络、GPU 能力、脚本注入、回滚和权限边界。
- 集成测试：空 VM、单 VM JSON、ISO 失败、交换机缺失、网络不可用、Agent 未配对和重连。
- Windows 10 22H2 x64：真实 ISO 安装、网络、Agent、配对、首帧和资源修改。
- Windows 11 x64：真实 ISO 安装、Secure Boot、网络、Agent、配对和显示。
- 真实证据必须分别记录：虚拟机状态、Hyper-V 配置、来宾桌面、Agent 身份、配对、月语视图首帧和清理结果。

## Open Implementation Decisions

- 无人值守安装首先支持官方 Windows 10/11 x64 ISO；不承诺第三方定制 ISO。
- 首版 Agent 部署优先使用虚拟软盘/第二 ISO 或已安装后通过网络部署；具体通道需在实现计划中验证。
- GPU-P 与 DDA 先完成能力探测和安全 UI，不在未验证硬件上自动启用。
- 用户凭据必须在进入创建流程前明确确认保存方式；不允许明文落盘。
