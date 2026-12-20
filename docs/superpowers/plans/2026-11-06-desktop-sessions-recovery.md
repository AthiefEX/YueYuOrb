# 桌面分身双模式修复与交付实施计划

> 执行方式：用户手动切换模型后，使用 executing-plans 按 R1–R12 顺序执行。所有实现、验证、自审由切换后的当前模型完成；不调用子代理或其他模型。此文档是新的完整 R1–R12 定义，不声称恢复了历史上未提供的编号内容。

**Goal:** 修复桌面分身设置页滚动卡顿和本机启动失败，提供本机分身、Hyper-V 分身两个独立开关与轮盘入口，使支持的真实环境通过端到端验收。

**Architecture:** 复用现有契约、运行时、Broker、Agent、任务执行器；用按环境管理的生产宿主协调两个独立后端。视图连接、助手就绪和任务可执行分别判断，不用打包或模拟成功替代真实后端验收。

**Tech Stack:** 现有 .NET 10/WPF、WTS/RDP ActiveX、命名管道、Hyper-V socket、UI Automation、xUnit。

**Spec:** 本文第一至第五节为本轮设计规格；历史设计参考 D:/FloatDesk/docs/superpowers/specs/2026-11-06-desktop-sessions-design.md，历史实施及证据参考 D:/FloatDesk/docs/superpowers/plans/2026-11-06-desktop-sessions.md。冲突时遵循用户最新指令及本文修订，保留历史证据。

## 一、基线与证据边界

本轮已读取的仓库基线为 D:/FloatDesk，feat/settings-visual-redesign，HEAD d56e0af，工作区当时干净。本地上游记录领先 22 提交，未刷新远端。执行前重新检查，不假设基线不变。

已记录的真实证据：设置重复父元素和 GPU 跨线程异常已修复；真实设置窗口探针及发布包冒烟通过；Broker 安装、运行、卸载通过；WTS 只读探测显示子会话能力已启用且当时没有子会话。历史自动化为 1164 项通过、Release 0 警告/0 错误。本轮规划没有重跑这些测试。

当前用户报告：桌面分身页滚轮卡顿，本机分身无法启动。卡顿根因尚未证实；本机启动需重新捕获阶段性错误。Hyper-V 工厂当前明确抛出 HyperVProductionBackendUnavailable。

已知代码缺口：DesktopSessionProductionHost 只有一个 _active；同环境重复启动未检查真实运行状态；生产坐标提供器固定返回 0×0；部分清理异常被吞；RdpChildSessionHost 调用 Connect 后直接置连接标记，不能表示登录和助手就绪；本机 CanRunHidden 与 CanSuppressStartupBeforeLaunch 均为 false。

## 二、产品设计与运行语义

### 2.1 设置结构

桌面分身页顶部显示两个符合现有冰蓝玻璃风格的模式胶囊：本机分身、虚拟机分身。只创建当前模式的复杂编辑区，切换保留草稿、选中项和滚动位置。每个模式有独立启用开关；页面不再用一个可见总开关代替二者。

每个模式按顺序显示：启用/状态摘要、默认环境选择、启动/显示/停止或断开、环境准备与诊断、自启动应用、自动任务、最近活动。复杂步骤编辑器按选择创建，诊断明细折叠。环境、任务列表有有限可视高度和回收虚拟化，不把整个无限列表嵌进外层滚动容器。

启用只保存能力开关，不自动安装服务、启用 Windows 功能、创建会话、启动 VM 或运行任务。准备操作必须由明确按钮触发。正在运行时关闭该模式，显示本模式的影响说明；确认后取消任务并释放输入，再停止/断开，成功才保存关闭；取消或清理失败则保留开关与可重试状态。另一模式不受影响。

本机与虚拟机默认都关闭；每种模式首版最多运行一个环境，两种模式可以同时运行。超出上限返回明确提示，不接管其他会话或 VM。切换默认环境不会自动停止当前环境。

### 2.2 轮盘

追加两个动作：OpenLocalDesktopSession、OpenHyperVDesktopSession，保留旧枚举数值。每个动作解析相应模式默认环境，已就绪则显示原窗口、未启动则启动、启动中复用在途请求、故障则提示诊断与恢复动作。没有默认环境或未启用时跳到对应设置区域，不自动开关功能。

旧 DesktopSessions 继续打开分身设置；RunDesktopTask 保留任务绑定并检查所属模式开关。按钮尺寸、字重、图标、指示条和动画全部复用其他轮盘功能，不增加单独的按钮风格。轮盘配置可分别添加/移除两个入口。

### 2.3 状态与错误

至少区分：未启用、待准备、准备中、启动中、等待登录、验证助手、就绪、运行任务、已暂停、断开、清理失败、失败。不得把 RDP 控件 Connect 返回或 VM 电源 Running 当作任务就绪。

显示中文阶段说明与可复制的脱敏诊断：后端、阶段、时间、错误码、Windows/COM 错误码、关联 ID。默认日志不含命令文本、密码、配对密钥、截图或用户消息。取消与超时分开呈现；超时后仍检查并清理已创建的自有资源。

### 2.4 自启动、任务与能力限制

保留环境自启动应用清单、参数数组、工作目录、顺序、延迟及任务编辑。每个登录实例只执行一次；重连不重放，执行结果未知时不自动重试点击/输入/脚本。

“禁止环境原有自启动，只运行指定应用”仅在后端能在登录前证明控制范围时启用。当前本机不支持，界面禁用并说明，不通过杀进程或修改宿主共享启动项伪造支持。VM 若首版也不能证明该能力，同样明确禁用，记录为未交付能力。

隐藏、最小化和锁屏后的执行能力分别实测。不可执行时暂停并释放按键，绝不退回主桌面。截图步骤仅按用户明确配置的输出使用，不进入常规日志或诊断包。

## 三、约束与技术决策

- Windows 10 22H2 x64 / Windows 11 x64，现有 TFM 与 SchemaVersion=1 不变；不宣称所有系统版本都能运行 Hyper-V 或本机子会话。
- 复用现有实现；不复制 D:/DesktopClone 代码，不修改系统 RDP 二进制，不引入未经说明的并发登录补丁。
- 执行时查阅 Microsoft 官方 WTS、RDP ActiveX、Hyper-V socket 文档，记录实际系统版本、权限和能力探测结果；无法满足平台要求时返回明确不可用，不承诺绕过。
- 首版 Hyper-V 使用用户已有的 Windows VM，不自动创建系统、下载镜像或自动启用宿主组件；需要重启、安装来宾助手等操作时说明实际影响。
- 本机共享操作系统资源，不等于 VM 的安全边界；隔离目标是会话内桌面与键鼠，不能承诺文件、注册表和全局单实例应用完全隔离。
- 不持久化 RDP 密码；优先使用系统凭据交互。VM 自动任务助手必须在目标交互登录会话内执行，不能直接在 Session 0 注入输入。
- 保留命令身份、Generation、LoginInstanceId、截止时间、输入租约、对端校验和未知结果语义。
- 不使用 git add -A，不覆盖用户更改，不自动推送 GitHub。每项精确暂存并提交；文档与证据单独标识。

选择渐进补齐现有后端，而非整体重写或只做虚拟机：已有身份、任务和生命周期实现可复用，且用户明确要求双模式。两条路线独立验收，不让虚拟机进度阻塞滚动与本机修复包交付。

## 四、冻结接口与文件职责

以下为拟新增字段/接口，不代表当前已经存在。R3 冻结契约后供后续任务使用；所有既有调用方同步更新，禁止同名不同行为。

1. Core/Models/DesktopSessionSettings.cs：保留旧 Enabled 用于兼容；新增可空 BackendModeSettings? LocalChild、HyperV，以 null 区别旧配置缺字段；BackendModeSettings(bool Enabled, Guid? DefaultEnvironmentId)。
2. Core/Models/DesktopSessionModePolicy.cs（新增）：Normalize(DesktopSessionSettings settings) 与 IsEnabled(settings, kind)。旧 Enabled=false 映射双关闭；旧 true 仅启用已有环境对应模式；默认环境取该模式配置顺序第一项；无环境则关闭。保存后写两个非空模式，旧 Enabled 写二者 OR，仅作兼容镜像。新运行逻辑统一读 ModePolicy，不继续以旧总开关授权。
3. DesktopSessionProductionHost：保留现有执行宿主接口，将 _active 改按 EnvironmentId 索引；生命周期锁按环境，容量占位按后端原子管理。新增 ShowEnvironmentAsync(Guid,CancellationToken)；设置动作及 ApplicationService 对应增加 ShowEnvironmentAsync。
4. DesktopSessionSettingsActions.cs：DesktopSessionActionStatus 保留 Success/Message，新增可选 ErrorCode、Stage、CorrelationId 属性，避免破坏旧构造调用。
5. DesktopTaskRunContracts.cs：保留 IDesktopTaskResolutionProvider.GetResolutionAsync(SessionHandle,CancellationToken)。新增 SessionMetadataResolutionProvider，经受认证助手读取目标会话物理像素分辨率；不得借用宿主显示器尺寸或猜测 1280×720。
6. 会话元数据协议：独立于八种用户任务步骤，增加受认证查询操作；返回目标身份、登录实例、分辨率、锁定与交互就绪状态。兼容协商明确能力，不兼容助手明确拒绝并要求更新，不将查询伪装为任意脚本。
7. Windows/DesktopSessions/HyperVGuestAgentProbe.cs（新增）：实现现有 IHyperVGuestAgentProbe.ProbeAsync(Guid,CancellationToken)，身份来自已配对的真实来宾，验证 VM、ServiceId、启动与登录实例，禁止 mock 身份进入生产工厂。
8. App/DesktopSessions/GuestRdpViewHost.cs（新增）：只负责 VM RDP 视图、连接事件与窗口生命周期，不决定任务通道就绪。RDP 端点为用户明确配置和验证的来宾地址，不将本机 localhost 当作来宾。
9. Views/SettingsWindow.DesktopSessions.cs 拆分模式展示与编辑器职责，可新增 Views/DesktopSessions/ 下控件；不全项目重构。保持现有主题资源和设置草稿合并机制。

## 五、审查重点

1. 关闭开关、退出应用与任务同时发生：仅清理所属环境，不丢失失败资源句柄（R4/R11）。
2. RDP 已连接但未登录、助手退出、会话编号复用：不能误报 Ready 或错误注入输入（R5/R6/R10）。
3. 旧 JSON 缺字段、默认环境被删、旧轮盘值：不意外启用或改变既有动作（R3/R8）。
4. 滚动经过列表/下拉框与动态编辑器：不吞滚轮、不意外改选项、不持续重建页面（R2）。
5. VM 原已运行、配对过期、主机重启：不误关 VM、不接受旧身份、不重放任务（R9/R10/R11）。

## 六、执行规则与命令

每项依次：记录当前现象 → 添加有意义的行为回归 → 运行并观察预期失败 → 最小修改 → 聚焦通过 → 当前模型自审差异 → 记录证据 → 精确提交。测试基础设施或 restore 失败不算有效 RED。实机失败单独记录，不篡改测试掩盖。

仓库根 D:/FloatDesk。先读适用 AGENTS.md，检查 git status --short、git log -5 --oneline。遇所有权限制使用命令级 -c safe.directory=D:/FloatDesk；不静默改全局配置。

聚焦（将 NAME 替换为对应测试类）：
```powershell
dotnet test FloatDesk.sln -c Release --no-restore -p:UseArtifactsOutput=true -p:ArtifactsPath=D:/FloatDesk/artifacts/build -p:NuGetAudit=false --filter FullyQualifiedName~NAME
```
完整验证：
```powershell
dotnet test FloatDesk.sln -c Release --no-restore -p:UseArtifactsOutput=true -p:ArtifactsPath=D:/FloatDesk/artifacts/build -p:NuGetAudit=false -- xunit.parallelizeTestCollections=false xunit.maxParallelThreads=1
dotnet build FloatDesk.sln -c Release --no-restore -p:UseArtifactsOutput=true -p:ArtifactsPath=D:/FloatDesk/artifacts/build -p:NuGetAudit=false
git diff --check
```
新依赖先审查锁文件并完成 restore；构建要求 0 警告/0 错误。发布前阅读现有 scripts/publish.ps1、scripts/smoke.ps1、installer/FloatDesk.iss 的参数，不猜命令。测试数量以当次输出为准。

## 七、R1–R12 工作包

### R1：建立真实复现与基线证据
依赖：无。
文件：现有设置窗口探针与 scripts/smoke.ps1；新增 docs/manual-desktop-sessions-recovery.md、docs/superpowers/plans/2026-11-06-desktop-sessions-recovery-evidence.md。
- [ ] 检查实际启动的 exe 路径、版本、配置位置、运行实例，排除旧包；保护原配置，探针用隔离副本。
- [ ] 真实打开默认、已有环境、含 200 步任务三种设置；连续滚动 20 秒、切换 20 次；记录 Dispatcher 停顿与布局/渲染耗时，不收集任务内容。
- [ ] 对本机启动记录：准备、Broker、COM 初始化、连接、登录、WTS 会话、助手启动、认证；记录失败码与时间，不反复盲试。
- [ ] 核对 Windows 能力、Broker 是否安装/运行、发布 manifest 和 Agent 版本；保持读检测不改变系统。
- [ ] 输出实测基线，卡顿根因与启动根因未定位时明确列候选，不宣称已修复。提交证据文档。
验收：真实窗口可复现，至少获得一次有阶段标识的启动失败；现有设置闪退不回归。禁止先把整个页面重写来代替定位。

### R2：修复滚动与页面布局
依赖：R1；不依赖后端可用。
文件：Views/SettingsWindow.xaml、SettingsWindow.DesktopSessions.cs、新增 Views/DesktopSessions/ 模式视图/任务编辑器；tests/FloatDesk.Ui.Tests/DesktopSessionSettingsWindowTests.cs（新增）。
- [ ] 回归覆盖重复进入不增长控件/事件订阅、列表边界滚轮转交页面、编辑器重建不丢草稿、模式滚动位置恢复。
- [ ] 根据 R1 证据处理实际瓶颈：限制列表高度并开启回收虚拟化、只渲染当前编辑器、减少无变化 ItemsSource 重设、耗时检测离开 UI 线程。
- [ ] 页面采用统一滚动策略；不为每个控件启动独立滚动动画，不在 ScrollChanged 中检测后端或刷新整页。
- [ ] 用 R1 相同数据/机器对比；60Hz 下目标输入至可见响应 p95≤50ms，无应用导致的单次≥100ms冻结；记录测量方式，机器限制另列，不伪造达标。
- [ ] 测试键盘导航、滚轮、触控板、125/150/200% DPI；能实测的记录，未测的保留。提交滚动修复。
交付 A：独立的设置稳定性/滚动修复测试包，注明后端仍未验收。

### R3：双模式配置与兼容迁移
依赖：R2。
文件：Core/Models/DesktopSessionSettings.cs、新增 DesktopSessionModePolicy.cs、Infrastructure/Settings/SettingsValidator.DesktopSessions.cs、ViewModels/SettingsViewModel.DesktopSessions.cs、设置模式视图；Core/Infrastructure/UI 对应设置测试。
- [ ] 测试 OldDisabledRemainsDisabled、OldEnabledMigratesOnlyConfiguredKinds、IndependentModeRoundTrip、DefaultEnvironmentCannotCrossBackend、DeletingDefaultRequiresReplacementOrClearsDefault。
- [ ] 按第四节实现规范化；模式开关覆盖设置按钮、脚本客户端、定时触发、轮盘、启动清单所有入口，不能只禁用 UI。
- [ ] 双模式分别保存默认环境；Apply 前草稿不影响运行；关闭正在运行的模式按第二节流程执行。
- [ ] 确认其他页面配置不丢失、SchemaVersion=1、旧文件不会自动启动会话。聚焦通过后提交。

### R4：按环境管理生产宿主与可靠清理
依赖：R3。
文件：DesktopSessionProductionHost.cs、DesktopSessionApplicationService.cs、DesktopSessionSettingsActions.cs、DesktopSessionRuntime.cs、对应 ProductionHost/ApplicationService/RuntimeTests。
- [ ] 测试 LocalAndVmCanCoexist、SecondLocalRejected、ConcurrentSameEnvironmentStartsOnce、FaultedEnvironmentNotReportedReady、StoppingOneLeavesOtherAlive、CleanupFailureRetainsOwnershipForRetry。
- [ ] 用按环境上下文、锁、取消令牌、任务 ID 替代单 _active；模式容量检查与占位原子化，启动失败归还名额但保留未清理资源记录。
- [ ] backendFactory 异常也转成明确结果；故障/断线不返回“已运行”；增加 ShowEnvironmentAsync，已就绪显示原视图。
- [ ] 退出等待有界清理，取消任务、释放输入、停止后端；失败进入可诊断可重试状态，不空 catch 后报告成功。
- [ ] 暂不开放未经验收的后端，双环境自动测试通过不算真实隔离完成。自审锁顺序/死锁/取消后提交。

### R5：本机 RDP 启动与诊断闭环
依赖：R4。
文件：RdpChildSessionLauncher.cs、RdpChildSessionHost.cs、ChildSessionBackend.cs、Windows/DesktopSessions/ChildSessionNative.cs、SessionBrokerProtocol.cs、AppRuntime.DesktopSessions.cs、DesktopSessionDiagnostics.cs；对应 ChildSessionBackendTests 与新增 RdpConnectionLifecycleTests。
- [ ] 测试 ConnectReturnIsNotLoginSuccess、ComAccessStaysOnOwningSta、LoginFailureReportsStage、BrokerMissingHasRepairAction、TimeoutAfterSessionCreationCleansOwnedResources、ForeignChildNeverTakenOver。
- [ ] 对照 R1 真实原因修复；ActiveX 创建/配置/连接/断开/释放统一在所属 STA Dispatcher，审查 ConfigureAwait(false) 后 COM 调用。
- [ ] 订阅真实连接、登录、断开、错误事件；等待登录就绪有取消和超时，不只轮询 sessionId；启动阶段默认 30 秒，交互登录等待单独最多 120 秒且可取消。
- [ ] 诊断检查安装服务与运行态、受保护 Agent 和 manifest，不只检查随包 exe；准备按钮不静默提权或启用系统功能。
- [ ] 实机完成创建→RDP 登录→显示子桌面→关闭/重连→清理；记录前后会话 ID、进程所属会话和主桌面响应。仅在用户授权范围内创建会话；高影响前置操作说明影响。
- [ ] 若系统不支持，输出官方依据及探测结果，停止该路线的可用宣称；继续独立的 VM 工作，不退回主桌面。提交代码与真实证据。

### R6：真实助手认证、元数据与输入隔离
依赖：R5。
文件：NamedPipeSessionTransport.cs、SessionAgentServer.cs、SessionCommandDispatcher.cs、WindowsSessionAutomationBackend.cs、DesktopTaskRunContracts.cs、新增 SessionMetadataResolutionProvider.cs、Core 会话协议；SessionProtocolTests、DesktopTaskRunnerTests。
- [ ] 测试 ParentHostAuthenticatesChildAgent、OldLoginOrGenerationRejected、MetadataUsesTargetResolution、UnknownMetadataBlocksCoordinateInput、DisconnectReleasesHeldKeys。
- [ ] 实现第四节元数据查询，先协商协议能力；返回登录身份、分辨率、锁定/输入桌面就绪；去除生产固定 0×0 提供器。
- [ ] 从真实 Broker 启动 Agent，验证父宿主到子 Agent 的双向身份和一次性秘密；所有输入仍在子会话执行。
- [ ] 实机在分身记事本运行文字输入/点击，主桌面同时输入并移动鼠标；验证无窜入。测试按键按下后取消/断线释放，不使用敏感文本。
- [ ] 验证缩放/分辨率变化拒绝旧坐标；隐藏、锁屏不可执行时暂停，不将模拟结果写为实机通过。提交。
交付 B：本机模式真实启动与基本任务闭环测试包；附明确的隐藏/锁屏能力限制。

### R7：自启动与任务恢复语义
依赖：R6。
文件：SessionStartupCoordinator.cs、DesktopTaskRunner.cs、DesktopTaskScheduler.cs、SessionExecutionLedger.cs、DesktopTaskExecutionLedger.cs、StartupApplicationRunner.cs、对应测试与设置编辑器。
- [ ] 测试 ReconnectDoesNotRerunStartup、UnknownClickOutcomeNeverReplayed、ModeDisabledBlocksScheduledAndClientRuns、UnsupportedManagedOnlyCannotApply、CancelAOnlyReleasesA。
- [ ] 将模式策略贯穿调度和客户端授权；使用真实登录实例去重，不以窗口显示次数作登录次数。
- [ ] 验证八种步骤的真实可执行范围、超时和取消；脚本仅清理本次进程树，路径/参数不经不安全字符串拼接。
- [ ] UI 明确 ManagedOnly 支持范围；本机保持禁用直到登录前控制能力有真实证据。
- [ ] 真实验证应用启动一次、任务取消、重连、故障后不重放。提交。

### R8：两个轮盘入口与独立开关交互
依赖：R3/R4/R7；VM 可先显示未准备。
文件：Core/Models/LauncherModels.cs、轮盘动作选项所在 ViewModel、Views/QuickPanelWindow.xaml(.cs)、AppRuntime.DesktopSessions.cs、DesktopSessionApplicationService.cs；新增 DesktopSessionWheelTests.cs。
- [ ] 追加动作不修改旧枚举；测试 LegacyActionValuesUnchanged、EachActionUsesOwnDefault、DisabledActionOpensCorrectSettings、RepeatedClickReusesPendingStart、RunningActionShowsExistingView。
- [ ] 两种模式入口可分别加入/移除；模式切换不开 VM，轮盘不隐式安装组件；无默认环境定位正确页面。
- [ ] 复用现有图标容器/指示条/扇形动画；运行中显示原窗口，不误触停止。
- [ ] 实测快速连点、屏幕边缘轮盘、暗浅主题、模式关闭与轮盘请求竞态。提交。

### R9：Hyper-V 生产准备、配对与身份探测
依赖：R4；可在本机路线被外部条件阻塞时独立推进。
文件：PowerShellHyperVHost.cs、HyperVSessionBackend.cs、HyperVPairingProtocol.cs、DpapiHyperVPairingSecretStore.cs、HyperVAgentListener.cs、新增 HyperVGuestAgentProbe.cs、SessionAgent/Program.cs、设置 VM 准备视图；HyperVTransportTests/HyperVSessionBackendTests。
- [ ] 实机检测可用功能、权限、已有 VM；用户选择 VM GUID，所有后续操作只针对该 ID。宿主不满足条件时展示准备说明，不自动重启。
- [ ] 测试 WrongVmIdentityRejected、OldBootOrLoginRejected、UnpairedGuestUnavailable、PairingSecretNeverLogged、UnsupportedGuestFailsClearly。
- [ ] 完成固定 ServiceId 的 Hyper-V socket 注册及来宾监听安装/卸载；配对由用户在可信来宾内显式传递一次性秘密，双向挑战认证后以 DPAPI 保护持久凭据，支持撤销/重新配对；不得提供未认证探测或 TCP 回退。
- [ ] 来宾助手启动于指定交互用户会话，验证用户/登录/输入桌面；开机未登录时返回等待登录，不向 Session 0 输入。
- [ ] 实现真实 IHyperVGuestAgentProbe，与任务 transport 共享已验证 endpoint 信息，避免身份探测依赖尚未存在的握手信息造成循环依赖。
- [ ] 在真实 VM 中证明 socket 通信、正确配对、错误秘密拒绝、重启后旧登录拒绝；无真实 VM 则标阻塞，不勾验收。提交。

### R10：Hyper-V 工厂接线与 RDP 视图
依赖：R6/R9。
文件：AppRuntime.DesktopSessions.cs、DesktopSessionProductionHost.cs、新增 GuestRdpViewHost.cs、HyperVSessionBackend.cs、DesktopSessionDiagnostics.cs、环境配置 VM 连接字段；新增 HyperVProductionHostTests.cs。
- [ ] 接入真实 Host/GuestProbe/Transport 工厂，移除生产固定 unavailable 仅在真实依赖齐备时的阻断，仍保留能力错误分支。
- [ ] 测试 VmPoweredOnDoesNotMeanAgentReady、ViewDisconnectedDoesNotForgeTaskReadiness、ExistingVmNotPoweredOff、WrongRdpEndpointDoesNotAuthorizeAgent、VmFailureDoesNotStopLocal。
- [ ] 为 VM 配置独立 RDP 地址和显示参数；凭据交互由系统处理。视图连接失败与任务通道失败分别显示，不能仅凭 RDP 画面确定 Agent 身份。
- [ ] 实机验证 VM 启动/连接/登录/助手认证/八类任务/断线/重连；窗口隐藏后能力单独测量。
- [ ] 默认停止为取消本产品任务并断开；来宾关机为显式动作，不强制断电，不误停原已运行 VM。提交。

### R11：双模式隔离与异常恢复验收
依赖：R7/R8/R10。
文件：运行时/宿主必要修复、对应回归测试、docs/manual-desktop-sessions-recovery.md、证据矩阵。
- [ ] 同时运行一个本机分身和一个 VM 分身，各自启动不同测试窗口与任务，主桌面持续输入；记录三者 PID/会话/VM 标识。
- [ ] 停止/取消/禁用其中一方，另一方不中断；两边同名任务、并发启动、相同 RunId 拒绝或按既有契约处理，不能串环境。
- [ ] 测 Agent 崩溃、宿主退出、服务停止、断网（RDP）、来宾重启、锁屏、显示器 DPI/分辨率变化、旧句柄重用、清理失败重试。
- [ ] 检查任务不重放、按键释放、无自有孤儿进程、无误注销主桌面、无误关外部 VM；用资源账本与真实进程/会话清单比对。
- [ ] Windows 10/11 分开记录；缺测试机的项明确未验证，不通过修改断言“解决”。提交回归修复及证据。

### R12：最终审查、文档与交付
依赖：各路线按真实通过状态分别交付；未通过项不能写完成。
文件：旧计划完成度矩阵、本文执行副本、用户指南、手工测试说明、scripts/publish.ps1、installer/FloatDesk.iss、版本与更新日志、ReleaseConfigurationTests。
- [ ] 当前模型从用户需求反查实现；检查所有开关入口、旧配置、线程/COM、授权、资源归属、日志泄密、生命周期。记录逐项结论与修复。
- [ ] 完整串行测试、Release 构建、diff check；真实设置打开/快速切换/滚动、旧配置升级、功能默认关闭、不自动打开分身。
- [ ] 生成新版本便携包、安装包、来宾 Agent 包，版本号按仓库当前版本递增，不覆盖旧包；核验 Agent/Broker manifest、SHA256、包内容、发布 exe 冒烟。
- [ ] 在干净环境验证安装/升级/卸载与可选 Broker/来宾准备；未签名如实注明。安装程序不得自动启用 Hyper-V、重启或启动 VM。
- [ ] 更新每项代码/自动测试/实机验收/兼容性四列状态，旧计划已勾选但未实测部分纠正，历史证据保留。
- [ ] 给出本地程序与两种发行包绝对路径、已验证平台、未通过项；本请求不授权 GitHub 发布，不自动推送。

## 八、证据与完成判定

每项用如下记录，不用完成百分比掩盖未验证后端：

| 字段 | 内容 |
|---|---|
| 编号/提交 | Rn，开始与结束 commit，相关文件 |
| 现象/修复 | 真实复现、根因、修改行为 |
| 自动测试 | 命令、退出码、通过/失败数量、日志位置 |
| 实机证据 | exe 版本/哈希，OS，前置条件，步骤，观测值，资源清理结果 |
| 状态 | 未开始 / 实现中 / 自动测试通过 / 实机通过 / 外部条件阻塞 |
| 剩余项 | 明确缺失能力、复现条件与下一步 |

本机可用：真实 WTS 创建、RDP 登录、Agent 认证、目标分辨率、至少启动/点击/输入/取消、主桌面输入隔离与清理均通过。Hyper-V 可用：真实 VM/配对/socket/登录身份/任务/断开清理均通过。双模式可用：两条路线各通过且 R11 隔离通过。未测的后台隐藏或锁屏能力继续禁用；不能因可见交互通过而开放。

滚动修复包可独立交付；缺 VM/缺测试系统不阻塞已完成独立部分，但整体不得标记完成。不得以替换为假实现、关闭失败测试、扩大权限或输入回退主桌面消除阻塞。

## 九、交接与自审

覆盖关系：卡顿 R1/R2；独立开关 R3；双运行 R4/R11；本机启动 R5/R6；任务/自启动 R7；轮盘 R8；VM R9/R10；证据和交付 R12。历史已实现的部件只核验/补齐，不重新从零实现。

本次仅制定方案，没有修改产品代码或再次验证后端。执行模型首先把本文放入仓库 docs/superpowers/plans/2026-11-06-desktop-sessions-recovery.md，建立证据文件，检查新基线后从 R1 开始。若本轮已完成某项，引用可核验的新证据而非重复操作。

可直接发送给切换后的模型：

> 按 desktop-sessions-recovery-plan-2026-11-06.md 的 R1–R12 执行。先读仓库规则并核对实际基线，从真实设置滚动及本机启动失败复现开始。所有实现、验证、自审由当前模型自行完成，不调用其他模型。先交付滚动修复包，再本机闭环，随后 Hyper-V 与双模式隔离。保持原功能、用户配置、Windows 10/11 x64 兼容性；逐项记录真实证据并更新完成度，不能以打包或模拟通过代替后端完成，不自动发布 GitHub。
