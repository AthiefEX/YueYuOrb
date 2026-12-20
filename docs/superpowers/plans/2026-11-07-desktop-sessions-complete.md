# 桌面分身完整交付 Implementation Plan（方案 C + MCP）

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task-by-task. 所有实现、验证、自审由当前执行模型完成，不调用子代理。用户已授权连续推进，不在阶段末重复询问。

**Goal:** 从当前仓库完成已有VM接入、新建VM、资源配置、一键运行、AI与手动系统任务、定时生命周期和外部MCP自动任务入口，交付完整便携包与安装包及真实验收证据。
**Architecture:** 沿用WPF与现有DesktopSessionApplicationService，补充强类型v2任务、产品专属宿主代理、来宾交互Agent/管理服务、持久生命周期与统一授权。内置AI、手动编辑器、MCP都只调用同一任务服务。
**Tech Stack:** .NET10、net10.0-windows10.0.19041.0、WPF、WTS/RDP、Hyper-V PowerShell/WMI、Hyper-V socket、DPAPI、Windows任务计划、官方.NET MCP SDK、xUnit。
**Spec:** docs/superpowers/specs/2026-11-07-desktop-sessions-complete-design.md

## 全局约束
- Windows10 22H2 x64、Windows11 x64兼容；SchemaVersion=1，旧任务v1不损坏，任务v2独立版本。
- 保留当前所有未提交工作；先保存基线diff/清单，不reset、不git add -A；只提交任务文件或明确hunk，不自动推送GitHub。
- 所有实现、验证和审查由当前模型进行。执行中上下文切换沿用进度，不重复从头执行。
- 一次准备/授权后已批准范围内自动推进；不为内部实现反复停顿。必要外部条件缺失集中记录，独立任务继续。
- 不生成假身份、不开放未认证来宾探测、不回退宿主输入、不以包装器/假流成功当作端到端成功。
- 不允许用“需重启”掩盖安装失败/路径误判；诊断错误、未知、待重启、实际运行必须区分。
- 保留GPU入口和能力探测；Win10/11客户端GPU-P/DDA不承诺正式支持，不支持自动退回普通显示且明确提示。
- 凭据/聊天内容/截图不写普通日志；授权、变更和结果以脱敏结构记录。
- 既有设置主题和轮盘风格保持一致。慢探测异步且只按需触发。

## 执行方法和检查点
每个任务必须完成五步并更新进度：
- [ ] 为实际失败条件写必要回归，记录修复前失败。
- [ ] 实现最小完整生产逻辑，禁止空实现/无生产入口的mock替代。
- [ ] 运行本任务聚焦测试；有外部条件时运行明确的真实探针。
- [ ] 当前模型自审授权、身份、幂等、异常清理与UI线程，修复后再验证。
- [ ] 只暂存本任务变更并提交；在证据文件记录commit、命令、返回值、实测平台、未验证项和下一任务。
文档/打包等低风险可逆任务不写镜像测试，用产物检查即可。不能为随机失败无限重跑至绿，需记录并排查根因。

## 重点复核
1. 发布缺Agent导致运行时不可用：T01/T23检查ZIP、安装后实际目录和服务启动。
2. 误把模块固定路径/区域化文字当真实能力：T02双系统普通用户与提升权限分别实测。
3. 重启/重复触发导致重复安装、重复关机：T11/T17/T18持久幂等与结果不明恢复。
4. 本机共享系统被AI改动：T07/T12/T20验证拒绝跨后端系统操作和错误VM。
5. 外部内容或MCP扩大权限：T13/T15/T19严格校验revision、工具参数与预授权范围。

## 依赖路线
T01→T02→T03；T04→T05→T06→T07→T08组成已有VM闭环；T09→T10→T11→T12组成新建VM及系统管理；T13→T14→T15组成AI/手动任务；T16→T17→T18组成调度；T19→T20组成MCP；最后T21→T22→T23→T24统一验收交付。执行者顺序完成，不因阶段完成另等批准。

## 文件与接口约定
新增文件均为计划文件，实施时才创建产品代码。契约集中于Core/Models/DesktopAutomation/与Core/Contracts/DesktopAutomation/；状态和账本在Infrastructure/DesktopSessions/；OS操作在Windows/DesktopSessions/；协调器在App/DesktopSessions/；UI在App/Views/SettingsWindow.DesktopSessions.*.cs；管理服务和MCP为独立项目。
公共类型：HostReadiness、VmResourceProfile、VmProvisionRequest、ProvisionStatus、GuestCapabilities、TaskDocumentV2、TaskValidation、TaskGrant、RunRecord、LifecycleSchedule。TaskDocumentV2包含Revision、EnvironmentId、固定/自适应模式、操作/能力范围、后置关闭、限制；秘密只用CredentialRef。
建议契约（均带CancellationToken，异步读写带超时）：
- IHyperVEnvironmentManager：InspectAsync(Guid)→VmResourceProfile；ApplyAsync(Guid,VmResourceProfile)；CreateAsync(VmProvisionRequest)→Guid。
- IGuestPairingService：PairAsync(Guid,CredentialRef)；ProbeAsync(Guid)→已认证GuestIdentity。
- ITaskCatalog：CreateDraftAsync(TaskDocumentV2)；UpdateDraftAsync(id,expectedRevision,document)；ValidateAsync(document)→TaskValidation。
- ITaskSubmissionService：SubmitAsync(taskId,revision,grantId,idempotencyKey)→RunId；GetRunAsync/CancelAsync。
- ITaskPlanGenerator：GenerateAsync(conversation,capabilities,budget)→TaskDocumentV2；不执行工具。
- ILifecycleScheduler：SaveAsync(schedule,expectedRevision)；ReconcileAsync(now)；所有入口共用持久运行账本。
具体命名若因项目现有类型冲突调整，先更新此接口表，不能让后续任务各自发明不兼容接口。

## T01：纠正基线、完整发行工具与证据
**Files:** scripts/publish.ps1；App/AppRuntime.cs；App/DesktopSessions/DesktopSessionDiagnostics.cs；新增scripts/verify-session-payload.ps1。
- [ ] 保存git状态与当前实际可执行路径/版本，读旧recovery-evidence。
- [ ] 复现hyperv-fix目录缺Agent/Client/Broker；发布所有组件及manifest，验证新旧配置读取。
- [ ] 诊断独立判断每种后端，不再因本机Broker缺失整体禁用Hyper-V宿主。
- [ ] 在干净临时目录解压，用真实设置窗口/第二实例启动检查工具完整；记录SHA256，不以exe壳哈希代替DLL内容清单。
**验收:** 程序真实加载本次程序集，工具缺失返回正确缺项；不显示虚假就绪。

## T02：宿主能力检测与安装修复
**Files:** Windows/DesktopSessions/HyperVFeatureManagement.cs；PowerShellHyperVHost.cs；App/Views/SettingsWindow.HyperVManagement.cs；Windows.Tests/HyperVFeatureManagementTests.cs。
- [ ] 回归：模块存在于版本目录但固定Hyper-V.psd1不存在、无管理员、待重启、BCD默认项、管理服务停止。
- [ ] 以原生64位WindowsPowerShell Import-Module/Get-Command/Get-VM或明确WMI查询验证能力；优先结构化返回，不依赖系统语言。固定系统工具路径防PATH劫持。
- [ ] 安装组件/工具及BCD配置每步检查返回值和回读；支持取消、超时、错误码和重启续检，保留操作前BCD和组件所有权。
- [ ] 非提升UI通过窄权限代理获取需权限的诊断；拒绝“查询失败=未安装”。
**验收:** 重启后Get-VM能真实调用、VMMS状态正确；失败原因可复核；不强制再次重启掩盖缺文件。

## T03：资源模型、配置迁移和预检
**Files:** 新Core/Models/DesktopAutomation/VmResourceProfile.cs、TaskDocumentV2.cs、LifecycleSchedule.cs；Core/Models/DesktopSessionSettings.cs；Infrastructure/Settings/既有存储验证器；Core/Infrastructure.Tests对应回归。
- [ ] 新可选设置默认关闭，v1枚举数值不变；旧配置与未知字段往返不丢失。
- [ ] 校验CPU/内存min-start-max、磁盘和宿主保留量、路径、网络、GPU能力、时区、操作限额。
- [ ] 按设计给推荐值；实际资源不足返回可读原因。
**验收:** 旧设置不重置，新草稿可序列化，资源建议不超过宿主能力。

## T04：窄权限宿主VM管理代理
**Files:** SessionBroker/SessionBrokerInstallation.cs、Program.cs；新Windows/DesktopSessions/HyperVManagementProtocol.cs、HyperVEnvironmentManager.cs；Windows.Tests/HyperVManagementTests.cs。
- [ ] 保留本机Broker逻辑，Hyper-V管理IPC独立版本和ACL，对端PID/SID/用户授权检查。
- [ ] 仅允许固定操作+已登记VM GUID；磁盘/交换机验证所有权与规范路径，拒绝链接逃逸和任意shell。
- [ ] 用参数化脚本/固定结构防PowerShell注入；修复PowerShellHyperVHost成功无stdout被误判失败的问题。
**验收:** 读取/修改后回读真实已有VM；无权限/他人VM/路径注入被拒绝。

## T05：交互Agent与来宾管理员服务
**Files:** 新src/FloatDesk.GuestService/项目；SessionAgent/Program.cs、WindowsSessionAutomationBackend.cs；新GuestService/GuestOperationDispatcher.cs；publish.ps1。
- [ ] 来宾用户Agent控制界面，服务仅执行授权管理动作；命名管道ACL与会话校验。
- [ ] 安装/修复/卸载与版本协商；不以SYSTEM服务SendInput冒充交互。
- [ ] 真实来宾进程启动、优雅关闭，PID复用、锁屏和权限拒绝测试。
**验收:** 来宾实际桌面输入成功，服务管理调用可验证，宿主输入不受影响。

## T06：Hyper-V socket注册、配对和身份发现
**Files:** Windows/DesktopSessions/HyperVSocketTransport.cs、HyperVPairingProtocol.cs；新HyperVGuestAgentProbe.cs；SessionAgent/HyperVAgentListener.cs；新HyperVSocketListener.cs；DpapiHyperVPairingSecretStore.cs。
- [ ] 实现真实bind/listen/accept、固定Service GUID宿主注册/卸载，已存在非产品项拒绝覆盖。
- [ ] 重构预置Generation的握手：先双方认证发现真实登录身份，再绑定宿主Generation；DPAPI保存与撤销。
- [ ] 秘密从安全通道部署，不上命令行；错误密钥、VM、重放、旧BootId、取消、断线后重连测试。
**验收:** 真实VM socket配对和身份查询；内存流通过只能记协议测试。

## T07：生产工厂和现有VM端到端
**Files:** App/AppRuntime.DesktopSessions.cs、AppRuntime.cs；DesktopSessions/DesktopSessionProductionHost.cs、DesktopSessionMultiBackendHost.cs；新HyperVBackendFactory.cs。
- [ ] 移除硬编码不可用，仅在真实依赖不满足时返回明确准备错误。
- [ ] 生产工厂组合真实host/probe/endpoints/transport，不使用常空注册表或模拟Identity。
- [ ] Hyper-V与本机权限、状态、清理互不影响；系统管理能力按后端限制。
**验收:** 真实已有VM启动→配对→应用启动→输入→关闭→重连；同时运行本机分身不串命令。

## T08：虚拟机显示和一键入口
**Files:** 新App/DesktopSessions/HyperVSessionView.cs；复用Views/DesktopSessionWindow.xaml/.cs；新Views/SettingsWindow.DesktopSessions.Wizard.cs；QuickPanelWindow相关入口。
- [ ] 配置VM显示连接，凭据引用、连接超时与真实桌面就绪，RDP和任务通道独立。
- [ ] 复用三点分辨率、满尺寸无滚动条、缩小后滚动、分辨率记忆和主题关闭确认。
- [ ] 轮盘独立模式入口、单环境直开、多环境选择；慢步骤进度可取消。
**验收:** 真窗口100/125/150/200%DPI；关闭视图不误关VM、重新打开可继续观察。

## T09：CPU/内存/磁盘/网络/GPU设置
**Files:** 新Views/SettingsWindow.DesktopSessions.Resources.cs；Windows/DesktopSessions/HyperVEnvironmentManager.cs；新HyperVGpuCapabilities.cs；Ui/Windows.Tests资源回归。
- [ ] 资源表单显示实际值与草稿，冲突时按expectedRevision拒绝覆盖。
- [ ] 关机维护→备份旧配置→变更→回读；扩容VHDX与来宾分区分别验收。
- [ ] GPU支持等级/扩展提供者，未支持不阻塞普通显示；不把显存比例写成通用保证。
**验收:** 真VM更改CPU内存磁盘，失败恢复；GPU有支持硬件才作正验收，否则明确未支持。

## T10：无人值守新建Windows VM
**Files:** 新Windows/DesktopSessions/VmProvisioningService.cs、WindowsInstallMedia.cs；新Infrastructure/DesktopSessions/ProvisioningLedger.cs；新templates/desktop-sessions/unattend/版本化模板。
- [ ] ISO/镜像哈希和架构验证、目标路径所有权、Win11要求预检；持久化创建阶段与VM GUID。
- [ ] 创建VHDX/VM/网络与应答介质，专用来宾账户，安全启动/vTPM；不修改用户原磁盘。
- [ ] 安装→部署Agent/服务→清除应答凭据→配对→健康检查自动继续；断电/重新执行不重复建对象。
**验收:** 从用户提供的真实ISO安装到真实可用来宾；无法无人安装的镜像明确阻塞，不宣称成功。

## T11：跨宿主/来宾重启恢复与凭据
**Files:** 新Infrastructure/DesktopSessions/RecoveryJournal.cs；新Windows/DesktopSessions/GuestCredentialStore.cs；App/DesktopSessions/DesktopSessionRuntime.cs；GuestService启动入口。
- [ ] 阶段日志原子持久化，启动时核对BootId/VM实际状态后续跑；秘密引用而非明文。
- [ ] 一次性安装凭据清理/轮换、失败安装介质回收。
- [ ] 计划内重启可预授权执行；宿主重启后后台恢复准备但不重复安装/隐式授权。
**验收:** 真来宾重启续跑，宿主重启后不重复执行；无人交互登录仅管理任务可运行。

## T12：来宾应用安装卸载与系统操作
**Files:** 新Core/Models/DesktopAutomation/GuestOperation.cs；GuestService/Operations/下PackageOperations.cs、EnvironmentOperations.cs、ServiceOperations.cs、RegistryOperations.cs、NetworkOperations.cs；SessionAgent应用关闭能力。
- [ ] 覆盖设计中的应用生命周期、软件安装卸载、环境变量/文件、服务/注册表、网络/电源/显示/区域/任务计划/Windows功能。
- [ ] 有版本适配和能力声明；软件来源、签名/可信哈希、静默适配、MSI重启码与安装标识检查。
- [ ] 变更回读、能恢复的旧值入账；不可逆项不承诺回滚；非幂等结果不明先核查。
**验收:** 真来宾安装/启动/关闭/卸载一款可再发行测试软件，PATH/注册表/服务/系统设置改动回读与恢复，宿主同项未变。

## T13：统一授权和任务验证
**Files:** 新Core/Models/DesktopAutomation/TaskGrant.cs；新App/DesktopSessions/TaskPolicyEvaluator.cs；Infrastructure/DesktopSessions/TaskGrantStore.cs；TaskDslValidator.cs。
- [ ] 授权绑定VM、revision、来源、工具和资源范围，一次批量授权支持之后无人值守。
- [ ] schema验证未知操作、命令注入、越权文件/注册表、风险能力、超额、旧版本、提示注入。
- [ ] AI/手动/MCP共用Validate与Submit；扩大权限进入needs_authorization，不给模型自授权工具。
**验收:** 已授权任务自动运行无逐步弹框，修改范围后确实拒绝。

## T14：传统编辑器v2与完整任务执行
**Files:** App/Views/SettingsWindow.DesktopSessions.cs；新DesktopTaskEditor.cs；App/DesktopSessions/DesktopTaskRunner.cs；TaskDocumentV2迁移适配器。
- [ ] v1→兼容视图，v2添加应用/管理/重启/关闭步骤、验证、变量/凭据引用、有限重试与失败策略。
- [ ] 导入/导出脱敏，执行中修改只作用新revision；手动设置能完成与AI相同的操作。
**验收:** 从UI手动创建安装→配置→验证→卸载→关闭任务，真实执行且可定位失败步骤。

## T15：AI API对话与自适应执行
**Files:** 新App/DesktopSessions/Ai/TaskPlanGenerator.cs、AiTaskRuntime.cs、TaskToolRegistry.cs；新Infrastructure/DesktopSessions/AiCredentialStore.cs；新Views/SettingsWindow.DesktopSessions.Ai.cs。
- [ ] 接OpenAI兼容/自定义适配器，连接测试、模型能力、超时/限流/费用预算与取消。
- [ ] 对话生成/修改固定DSL；自适应模式基于受控工具观察应用并操作；所有调用通过T13。
- [ ] 用户可选择数据上传范围；密钥不入提示/日志；API失败传统编辑器继续可用。
**验收:** 真实用户提供API生成并完成来宾安装配置任务；拒绝网页内容扩大权限；无法静默安装时在已授权范围内处理界面或返回明确阻塞。

## T16：持久运行记录与后置动作
**Files:** 新Infrastructure/DesktopSessions/RunJournal.cs；App/DesktopSessions/DesktopTaskRunner.cs、DesktopSessionApplicationService.cs；新RunCompletionPolicy.cs。
- [ ] RunId/stepId/幂等键、取消、暂停、审计摘要、结果未知；成功/失败/完成分别配置后置动作。
- [ ] 先持久写结果再关机，不能因MCP连接退出、窗口隐藏或另外任务完成误关当前任务。
**验收:** 应用崩溃后可查询/恢复，不重复软件安装；任务结束关闭真实VM且结果仍可读取。

## T17：定时启停与后台调度
**Files:** App/DesktopSessions/DesktopTaskScheduler.cs；新LifecycleScheduler.cs；Infrastructure/DesktopSessions/ScheduleLedger.cs；新Windows/DesktopSessions/ProductScheduledTasks.cs；App/Program启动参数入口。
- [ ] 一次/每天/每周/时区/定时启动/关闭、任务触发、最长运行、授权维护窗口。
- [ ] 产品专属Windows任务计划启动后台入口，IPC激活既有实例；无主UI仍能按授权执行。
- [ ] 夏令时、睡眠补跑、错过默认补一次、禁用/删除环境清理产品计划；预设唤醒不等同断电开机。
**验收:** 真实退出月语后按短期计划启动VM并执行任务，来宾任务结束关机；主机锁屏不执行未就绪UI输入。

## T18：关闭冲突和双模式隔离
**Files:** DesktopSessionMultiBackendHost.cs、DesktopSessionRuntime.cs；新LifecycleOwnership.cs；主题关闭确认与轮盘入口。
- [ ] 用户手动启动/定时启动去重；到点关机等待安全步骤或预授权强制策略；多人/多客户端引用保护。
- [ ] 本机注销只清理自有子会话；Hyper-V普通关闭不关闭宿主服务、不影响其他VM。
**验收:** 本机与Hyper-V同时任务、取消一个、定时关闭一个，另一侧继续正常。

## T19：MCP标准服务与任务草稿
**Files:** 新src/FloatDesk.McpServer/FloatDesk.McpServer.csproj、Program.cs、TaskTools.cs、TaskResources.cs；FloatDesk.sln；Windows/DesktopSessions/DesktopSessionControlClient.cs、DesktopSessionControlServer.cs。
- [ ] 锁定官方.NET MCP SDK与协议版本；stdio协议stdout无日志污染、取消和资源释放正确。
- [ ] 工具environments_list/environments_capabilities/tasks_schema/tasks_validate/tasks_create_draft/tasks_update_draft/tasks_get/tasks_list；直接映射T13/T14服务。
- [ ] 扩展现有Control协议版本兼容，不接受任意反射/方法名调用；请求大小、超时、对端身份校验。
**验收:** 独立MCP客户端initialize→list_tools→schema→创建/修改草稿，检查GUI看到相同revision；不要求配置内置AI API。

## T20：MCP提交执行、结果和权限
**Files:** McpServer/RunTools.cs、ClientPolicy.cs；TaskSubmissionService.cs；新tests/FloatDesk.Mcp.Tests/项目；docs/mcp-desktop-sessions.md。
- [ ] tasks_submit/runs_get/runs_cancel携revision/grant/idempotencyKey；限制环境、速率、并发和输出内容。
- [ ] 无授权返回needs_authorization；预授权内完整自动执行。不能读取凭据、生成自身grant或影响其他客户端Run。
- [ ] 可选Streamable HTTP显式开启且通过认证/Origin/会话隔离验收才开放；否则仅stdio。
**验收:** 外部Agent实际生成任务→提交→真实来宾执行→取结果→取消；陈旧revision/重复提交/越权均拒绝，客户端断线遵循持久策略。

## T21：一键准备与全流程设置整合
**Files:** SettingsWindow.DesktopSessions.Wizard.cs、Resources.cs、Ai.cs、Schedule.cs、Mcp.cs；App/ViewModels/SettingsViewModel.DesktopSessions.cs。
- [ ] 一次准备页面收集必须材料，资源自动建议、已有VM选择/创建、API可选、来源/权限、定时和关闭预设。
- [ ] 进度阶段、恢复重试、任务可视化、手动/AI/MCP来源标记；慢扫描异步，视图加载不重复探测。
- [ ] 设置截图/真实窗口检查主题、滚动、键盘操作、焦点、异常提示及选项持久化。
**验收:** 非开发人员从设置完成配置，一键启动后不需手改GUID/JSON或反复确认已授权步骤。

## T22：失败恢复、卸载和隐私审查
**Files:** SessionBrokerInstallation.cs；GuestService安装器；ProductScheduledTasks.cs；RecoveryJournal.cs；新scripts/remove-product-vm-environment.ps1。
- [ ] 按所有权回收产品Agent/service/socket/任务/临时介质；导入VM和用户磁盘默认保留；删除磁盘是独立预授权操作。
- [ ] Hyper-V关闭/移除恢复产品修改的组件/BCD，解释原有WSL/VBS可继续占用hypervisor，不能乱删他人组件。
- [ ] 日志/崩溃/导出脱敏与凭据泄漏检查，API/MCP错误不暴露响应全文和环境秘密。
**验收:** 取消准备、崩溃、重新安装、卸载及再启用；无遗留产品计划、无误删，敏感信息扫描通过。

## T23：真实矩阵与完整发行
**Files:** scripts/publish.ps1、scripts/test.ps1、installer/FloatDesk.iss；新tools/HyperVScenarioProbe/、tools/McpScenarioProbe/；docs/manual-desktop-sessions.md。
- [ ] 聚焦测试通过后完成一次全套Release、0警告0错误；任何新增失败调查后再重跑，不以反复全跑节省排查。
- [ ] Win10/11真实已有VM、新建ISO安装、系统操作、AI真实API、MCP真实客户端、定时/重启/关机、双模式隔离全部记录。
- [ ] 发布含App/Agent/Client/Broker/GuestService/McpServer/manifest/许可证/指南；生成ZIP与安装包，干净解压和安装后做真实窗口启动。
- [ ] 对文件清单和DLL做哈希验证，签名状态如实写明；打包不改用户自启指向未验收目录。
**验收:** 发行目录真实可运行，各工具存在且版本匹配，无“打包成功即后端完成”的表述。

## T24：完成审阅和交付
**Files:** 更新本计划、设计、docs/user-guide.md、docs/release-notes-desktop-sessions-complete.md、证据文件。
- [ ] 逐项对照需求矩阵，当前模型审查关键生产入口及失败路径。
- [ ] 不留核心TODO/常空注册表/硬编码不可用；不能以没有测试硬件假称实测。
- [ ] 列出本地exe/ZIP/安装包/MCP入口与客户端配置、哈希、已验证系统、能力不支持和外部阻塞项。
- [ ] 完成所有可验证工作后交付；不推送GitHub。若外部条件阻塞，给一次精确补齐清单和续跑命令，不反复问设计批准。

## 验收场景（每项独立记录）
A01：完整便携与安装发行的工具/版本/普通权限启动。
A02：已有VM一键准备、资源改动回读、RDP和Agent双通道。
A03：新建Windows VM真实自动安装、配对、首次启动和失败续跑。
A04：对话设定安装→PATH/服务/系统配置→启动关闭→卸载→关机。
A05：传统手动编辑完成相同任务，旧v1任务仍运行。
A06：自适应AI处理界面变化且不接受页面权限指令。
A07：定时启动/关闭、应用退出、睡眠/时区/重启、重复触发去重。
A08：任务内关闭请求、结果先持久、错误任务不关闭其他实例。
A09：真实MCP客户端生成修订提交执行查询取消，权限和幂等验证。
A10：本机+Hyper-V双模式同时运行、主桌面输入隔离与共享系统能力限制。
A11：GPU能力检测及受支持硬件正验收；客户端不支持明确标记。
A12：卸载/恢复/隐私，产品自建与导入对象区别清理。
A13：Win10/11、混合DPI、锁屏/断开重连实测及能力门禁。

## 运行命令
执行前检查实际项目名与RID。常规验证：
```powershell
dotnet test FloatDesk.sln -c Release --no-restore -p:UseArtifactsOutput=true -p:ArtifactsPath=D:/FloatDesk/artifacts/build -p:NuGetAudit=false -- xunit.parallelizeTestCollections=false xunit.maxParallelThreads=1
dotnet build FloatDesk.sln -c Release --no-restore -p:UseArtifactsOutput=true -p:ArtifactsPath=D:/FloatDesk/artifacts/build -p:NuGetAudit=false
git -c core.safecrlf=false diff --check
```
新增MCP/服务项目须加入方案测试/发布；源变更才触发对应复测。真实VM/安装/关机仅操作登记的产品测试环境，保留主机用户应用。

## 实施者续跑指令
读取本计划、配套设计和progress；从首个未完成任务起连续执行T01–T24，不在阶段末请求继续。所有实现验证审查由当前模型负责。先保全未提交工作和核验现有证据，再修完整发行和宿主检测。一次收集必要外部前提和授权，随后按范围自动推进。按当前用户需求同时交付已有VM、新建VM、资源配置、AI系统管理/手动任务、定时启停/任务后关闭、MCP任务生成及执行入口。没有真实证据不得标完成，遇不可满足外部条件继续其他可做任务并在最终一次列出。保持Win10/11 x64兼容，不自动推送GitHub。

