# R1–R12 执行证据

## 当前状态

本轮基线 d56e0af，feat/settings-visual-redesign，开始时工作区干净。工具已恢复。所有实现、验证和审阅由当前模型完成；不推送 GitHub。

| 工作 | 状态 | 实际证据/剩余项 |
|---|---|---|
| R1 | 进行中 | 真实 WPF 设置窗口、空配置/单步骤/200 步任务、RDP 控件配置已执行；尚缺持续滚动卡顿根因、完整启动链路 |
| R2 | 用户要求暂缓 | 普通列表滚轮事件可传给外层；持续卡顿未修复，暂不阻塞后续后端工作 |
| R3 | 部分实现 | 两个独立开关、配置兼容迁移、草稿保存及启动/任务入口拦截已实现；默认环境选择 UI、运行中关闭的清理流程尚缺 |
| R4 | 部分实现 | 生产宿主已拆分为各后端独立运行上下文；跨模式启动/独立停止自动回归通过，清理失败保留资源、关闭模式清理等仍需补齐 |
| R5 | 局部修复 | 真实 RDP 控件初始化故障 RED→GREEN；尚未连接/登录子会话 |
| R6–R12 | 未开始 | 沿用计划中的真实验收门槛 |

## 真实窗口探针

命令：dotnet run --project tools/SettingsWindowProbe/SettingsWindowProbe.csproj -c Release -p:UseArtifactsOutput=true -p:ArtifactsPath=D:/FloatDesk/artifacts/build -p:NuGetAudit=false。

使用真实 App 资源、SettingsWindow 与 ActiveX；设置和翻译服务为隔离替身，没有读取或覆盖用户配置。不是已发布应用完整交互验证。三组设置均执行打开、布局、120 次滚动偏移请求、列表 MouseWheel 路由及 4 次隐藏/显示。

修复后一次结果：空配置 p95=0.50ms/max=730.39ms，单步骤 p95=1.07ms/max=32.53ms，200 步任务 p95=0.90ms/max=29.60ms。所有被测列表外层滚动均移动。上述时间是 Dispatcher 空闲前的布局耗时，不是物理滚轮到屏幕呈现延迟；程序触发滚轮不能替代真实鼠标/触控板。首次冷布局长停顿尚未定位，不能由该数据判定卡顿修复或 p95 用户体验达标。

## 本机启动前置故障

1. sc.exe query YueYuOrbSessionBroker 返回 1060，当前服务未安装。仅只读检测，未安装服务或改变系统设置。
2. 创建真实 RDP ActiveX，挂载真实 DesktopSessionWindow，然后 ConfigureAsync(1280,720)。旧实现通过反射读取 ExtendedSettings，返回 COM 0x80020006（未知名称），位于 RdpChildSessionHost.cs。之后对从未连接的控件 Disconnect 又抛出包装后的 E_FAIL，探针退出码 1。
3. 修复以 COM QueryInterface 获取 IMsRdpExtendedSettings，按官方 IUnknown 接口和 put/get 顺序定义 ABI；VARIANT 通过 ref object 传入。Disconnected 状态不调用 Disconnect。
4. 同一真实探针修复后输出 Real RDP ActiveX configuration PASS，生命周期 PASS，退出码 0。没有调用 Connect，因此不证明子会话创建、RDP 登录、Agent 握手或键鼠隔离通过。

官方依据：
- https://learn.microsoft.com/en-us/windows/win32/termserv/imsrdpextendedsettings
- https://learn.microsoft.com/en-us/windows/win32/termserv/imsrdpextendedsettings-property

## 执行裁定

Ruling：R1 探针已定位到阻断启动且可独立验证的 COM 初始化错误，因此在 R2 前先修复该 R5 局部问题；不把它当作完成 R5，也不跳过 R2 滚动根因调查。

尚未生成本轮修复包、完整回归或发行版本；现有 1.4.2 不是包含本轮修改的新包。

## 后续验证记录

- 用户确认：停留页面后滚动依然持续卡顿，因此冷启动布局停顿不能解释用户问题。
- 新增 --scroll-watch 独立探针：真实设置窗口保持 25 秒，排除前 2 秒，测 CompositionTarget.Rendering 回调间隔。一次采集为 1512 个回调，p95=27.66ms、max=43.52ms，但物理滚轮事件为 0；这仅是空闲渲染采集，不能视作滚动性能证据。
- 沙箱内聚焦测试：7 通过/1 窗口超时；相同命令以桌面权限复跑：8/8 通过。保留两次结果，不把环境超时隐去。
- dotnet build FloatDesk.sln -c Release --no-restore -p:UseArtifactsOutput=true -p:ArtifactsPath=D:/FloatDesk/artifacts/build -p:NuGetAudit=false：退出码 0，0 警告/0 错误。
- 探针中的真实 RDP 配置失败现在会重新抛出异常，避免只打印 FAIL 后进程仍成功。
- 完整桌面权限串行 Release 测试退出码 0：Core 179、Infrastructure 141、Windows 145、UI 699，共 1164/1164。该结果只证明回归，不证明实际会话或 Hyper-V 已完成。

## R3 独立开关的本轮增量

- 用户要求暂不处理滚动卡顿，后续按后端依赖推进；R2 保留未解决状态，不伪装完成。
- DesktopSessionSettings 新增可空 LocalChild/HyperV 配置，保留原构造和 Enabled 字段；缺字段的旧配置根据已有环境迁移。显式配置以两个模式为准，旧 Enabled 为兼容镜像。
- 新增 DesktopSessionModePolicy：处理旧配置、默认环境归属、模式启用策略；三个契约测试先因缺实现失败，再通过。
- 设置页显示“本机分身（无需虚拟机）”和“虚拟机分身（Hyper-V）”独立开关。草稿保存支持独立变化，保留已有默认环境 ID；尚未提供默认环境选择 UI。
- ApplicationService 的启动、就绪检测、共享任务执行入口均验证所属模式；定时、环境就绪和客户端任务最终经过同一任务入口，关闭的模式不能调用执行宿主。停止/取消入口保留，便于关闭后的清理。
- 新增 UI 行为回归：一模式开关不改变另一模式；VM 开启但本机关闭时，本机启动/任务/Ready 均拒绝，执行宿主调用数为 0。
- 本轮完整 Release 回归：Core 182、Infrastructure 141、Windows 145、UI 701，共 1169/1169，退出码 0；Release 构建退出码 0；git diff --check 无错误。
- 运行中关闭的确认与取消/释放输入/断开流程、按环境生产宿主、两个轮盘入口、真实 RDP 登录与 Hyper-V 仍未实现或验收，不能标 R3/R4 完成。

## R4 双后端宿主增量

- 新增 DesktopSessionMultiBackendHost.cs 中的公开 DesktopSessionProductionHost，按后端各持有一个 SingleBackendDesktopSessionHost，后者复用原已测试的运行时/任务/自启动实现。每模式仍限制一个环境，两种模式可独立启动及停止。
- 以 LocalAndVmCanRunTogetherAndStopIndependently 观察原实现拒绝第二模式（FAIL），修改后通过；这使用替身后端，只证明生产宿主协调逻辑，不证明真实后端可用。
- 重复启动同一环境只有 Ready/Running 才报告已运行，并调用后端显示原视图；故障状态不再误报成功。后端工厂异常转换为启动失败结果，另一模式仍保持 Ready。
- 完整桌面权限 Release 回归：Core 182、Infrastructure 141、Windows 145、UI 703，1171/1171，退出码 0。
- 实际系统：Windows 10 专业版 10.0.19045；只读特性探测返回 Microsoft-Hyper-V-All=Disabled，VmmsPresent=false，GetVmPresent=false。没有自动启用 Hyper-V、重启系统或创建 VM。
- 已通过异步问题请求用户提供现有 VM 准备情况。真实 Hyper-V 验收目前缺环境；软件仍缺生产来宾身份探测/监听入口/视图接线，不能把环境缺失当作软件已完成。
- 本机服务上轮确认未安装，真实 RDP 登录与助手任务仍未验收。当前未生成新包或推送 GitHub。

下一步：完成 R4 清理状态与模式关闭流程；补本机服务准备和真实登录，再实现 Hyper-V 来宾监听、配对与生产工厂；按用户提供的 VM 条件执行实机验收。

## 本机真实连接探针与清理结果

- 用户确认尚未准备 VM；Hyper-V 软件未完成与实际无 VM 两项分别保留，不能宣称可用。
- 获批安装 Broker 服务，Program Files 中为固定路径，LocalSystem、demand 启动；服务安装后 RUNNING。服务本轮仍安装，未自动卸载。
- 新增 SettingsWindowProbe --local-session：真实 RDP 创建及 Broker 请求；只有取得后端拥有的完整句柄时才调用 LogoffOwnedSession；不取得句柄时只报告剩余 WTS 关联，不随意注销。
- 首次实际运行准备成功，随后 Broker 返回无响应，服务 STOPPED/退出码 1；父会话 API 返回子会话 2。没有获得 Agent 握手成功证据，也没有证明交互登录已完成。
- 代码核查发现 WTSGetActiveConsoleSessionId 错误导入 wtsapi32.dll，现改为 kernel32.dll；该错误足以导致 EntryPointNotFoundException，尚未单独捕获服务崩溃堆栈证明唯一根因。另提前启用 WTSQueryUserToken 所需权限，Broker 对 Win32Exception 返回 BrokerWin32Error:<code>，避免无响应；权限问题属于预防修复，不称为已实测根因。
- Win32LaunchFailureReturnsCodeAndServerAcceptsNextRequest 回归证明错误后仍可处理下一请求；Broker 聚焦 3/3 通过。
- 更新服务后重试被已有子会话保护拒绝，尚未重新进入 Agent 启动步骤。
- 用户明确批准仅清理测试子会话 2。命令先确认执行父会话为 1，再 logoff 2，返回 Session ID 2 not found；没有清理其他会话。之后探针仍报告父 WTS 关联 childPresent=true/id=2，与会话枚举/注销结果不一致，原因未定，不强行绕过保护。
- 新 Broker 再发布、解决方案 Release 构建通过，0 警告/0 错误；修复 DLL 导入后的 Broker 已更新至同一服务并重新启动。
- 后续安全审查发现：Broker 在服务会话 0 中调用仅针对当前会话的 WTSGetChildSessionId 校验父子关系，不能直接视为父会话 1 的关联证明。需要来自父会话的受信探测流程，不能删除关系检查；此项尚未实现。

下一步优先定位 WTS 残留关联与服务父子身份校验，再重做真实助手握手。当前禁止将 --local-session 失败探针、子会话 ID 出现或 Broker RUNNING 当作本机功能已完成。

## 用户新增：设置内可选管理 Hyper-V 系统组件

- 新增 SettingsWindow.HyperVManagement.cs 管理卡片，提供“安装/启用 Hyper-V”“关闭 Hyper-V”“打开 Windows 功能”。每次系统变更先确认影响，再请求 UAC；固定调用 System32/dism.exe，只针对 Microsoft-Hyper-V-All，始终 /NoRestart。没有在本机实际启用/关闭组件，也没有重启。
- 系统返回 3010 时显示待手动重启，不误报 VM 或助手就绪；开关只管理组件，不自动下载镜像、创建 VM、安装来宾系统或移除磁盘。
- 为避免扩大兼容性影响，不改 WSL、VirtualMachinePlatform、Credential Guard、内存完整性、BCD。界面说明这些组件仍可能使用虚拟化，关闭 Hyper-V 不能保证第三方应用立即恢复兼容。
- 当前删除环境仍为既有“移除月语配置/任务”语义，保留 VM 和虚拟磁盘；实际 VM 创建/注销/删除流程尚未补齐，不宣称完成用户的全部环境管理需求。
- HyperVFeatureManagementTests 5/5；覆盖不重启、系统组件范围、3010/失败退出语义。真实组件安装/卸载未执行，避免影响用户机器；文档依据为 Microsoft Hyper-V 安装与 DISM/虚拟化兼容性文档。
- 新增 --broker-check 探针直接验证现有父会话关联的 Broker 引导响应；真实返回 BrokerChildSessionMismatch。证明修复后的服务能拒绝并响应，不证明握手成功。服务会话 0 与父会话 1 的关系验证方案仍需补齐，不能删除检查强行启动。
- Release 构建 0 警告/0 错误。完整回归中 Windows 151/151、Core 182/182；UI 702/703，SubtitleTranslationControllerTests.PausingDiscardsQueuedOcrWorkBeforeResume 失败（expected 192/actual 224），单独重跑 1/1 通过；未改动字幕生产代码，不隐去不稳定结果。完整 UI 复跑结果后续补充。
- 完整 UI 复跑退出码 0、703/703；保留首次失败，不称单次完整套件全绿。git diff --check 无错误。

## 本地真实链路突破及剩余输入故障

- 用户明确兼容性范围：移除后消除 Hyper-V 本身带来的影响，不承担其他虚拟化组件的影响。系统组件管理仍不得自动改动其他组件。
- Broker 改为从受保护的固定 Agent 路径启动父会话探测助手；先校验 manifest，用父会话 token 启动且禁止继承句柄。独立随机命名管道限制 SYSTEM/目标用户，服务核对连接 PID 与本次启动 PID、用户 SID、父会话 ID；只接收 4 字节 WTS 子会话 ID。探测后终止自有助手。不再从服务会话 0 查询父会话关系。
- 真实 WTSQuerySessionInformation 检查先前 ID 2 返回错误 2（不存在）；ChildSessionNative 对错误 2/7022 认定关联目标不存在，允许正常新建；权限或其他错误继续抛出，不当作不存在。原已存在外部会话保护保留。
- 真实 --local-session 探针第一次通过：创建 session=2，握手 Succeeded=True，随后 LogoffOwnedSession 成功，退出码 0。此结果为真实链路，非 mock。
- 扩展实际任务后两次探针分别创建 session=3/session=2，Agent 握手成功，LaunchApplication（测试记事本）成功、WaitForWindow 成功；TypeText 返回 TextInputFailed，探针退出码 1。两次 finally 都释放租约并注销了自有子会话。
- 文本失败没有经过异常 catch，而是 SendUnicodeText 返回失败；暂未获得 native 错误码或 UIA 元素失败证据，不推测为兼容性或权限问题。保留未完成状态，不能宣称输入隔离及本地任务全面可用。
- 测试服务已更新父会话探测版 Broker 与 Agent，仍安装并运行。当前 Agent 只在捕获输入异常时返回异常类型/HResult，不记录输入内容。

后续优先：获取 SendInput 的原生错误及子会话 UIA 就绪状态，验证文本确实落入目标子桌面，再补坐标元数据、任务取消和主桌面并行输入验证。未发布新安装包或便携包。

- 后续输入诊断实测：session=4 创建、认证、记事本启动/窗口查找均通过；SendInput 返回 Win32 5（拒绝访问）。输入异常 catch 未触发。自有 session=4 已注销。下一步检查目标输入桌面可访问性、进程完整性和 UIA 目标就绪，不能通过宿主注入、放宽会话校验或自动降低系统安全设置绕过。

## 输入桌面就绪修复与真实回归

- 新增 DesktopInputDiagnostics，仅返回窗口站/桌面名称和原生错误，不记录文本、窗口标题或截图。失败时实测 station=WinSta0、desktop=Default、OpenInputDesktop=拒绝访问5。
- 原 WaitForWindow 只检查窗口句柄，可能在输入桌面尚不能访问时提前成功。现在同时检查当前线程桌面与可访问输入桌面一致；TypeText/SendKeys 未就绪则明确返回 InputDesktopNotReady，避免继续无目标注入。没有修改桌面 ACL、系统安全策略或主桌面输入。
- 探针等待就绪期间持续续租；20 秒窗口等待范围内不重放输入步骤。首次修复实测 session=3、再次最终版实测 session=2：准备、RDP 创建、认证、记事本启动、窗口/桌面就绪、TypeText 均成功，ReleaseInputLease 和自有会话注销成功；两次退出码0。此前失败保留在记录中。
- 成功依据为目标 Agent API 结果；尚未自动回读记事本文本或进行主桌面同步打字人工验收，不能扩展宣称所有键鼠隔离、后台、锁屏能力均已通过。
- 最终完整回归：Core182、Infrastructure141、Windows151、UI703，共1177/1177；Release构建0警告/0错误。原诊断 StringBuilder 分析器警告已改为 char[]，最终构建无警告。
- 发布本地测试目录 artifacts/local-session-probe，包含当前主程序、Broker、Agent/manifest、SessionClient；程序绝对路径 D:/FloatDesk/artifacts/local-session-probe/YueYuOrb.exe。没有覆盖旧发行包或发布 GitHub。服务仍安装且已更新。
- R6 仍部分完成：待坐标分辨率元数据、取消与按键释放实机、窗口关闭/重连、主桌面并行输入、混合DPI、Windows11；R3/R4运行中关闭清理及轮盘入口仍未补齐。
- 本地测试目录 scripts/smoke.ps1：退出码0，startup.complete、设置窗口打开、首实例持续存活、第二实例退出码0，Smoke PASS。

## 用户截图：已有子会话 4 导致启动失败

- 用户截图错误 Child session 4 already exists and is not owned by this application；本轮 --local-session --repeat 实机同样在第一轮被该保护拒绝，未执行注销或接管。这是当前存在的会话，不能仅靠失效ID过滤解决。
- 代码确认运行时此前停止/启动取消均为 Disconnect，随后丢弃句柄，会让自有本机会话成为后续无法接管的遗留会话。改为仅 LocalChild 使用 LogoffOwnedSession，Hyper-V 仍 Disconnect。设置停止本机时明确确认注销与未保存内容风险。
- 后端先验证归属、执行注销，再断开并清除所有权；注销失败时保留活动句柄供重试。WTSLogoffSession 使用等待完成，避免未退出就立即重启。
- Launcher 在已取得自有新建窗口的子会话ID后，如果 Broker 引导失败，会在父子ID再校验后清理该新建会话；未确认自有ID时仍不自动注销，清理失败显式报错。
- 新增设置诊断中的“清理遗留本机会话”：用户必须明确确认可能属于其他程序、会丢失未保存工作；执行前再次核对父子关联和非父会话。不会自动清理截图中的会话4；已向用户请求清理4的授权，待答复。
- 回归 StartCancellationCleansOnlyOwnedResources 先以期望 LogoffOwnedSession 失败，再修复通过；聚焦20/20，完整Release回归1177/1177。两轮真实重启验证因现有会话4尚未获批清理而未完成，不能记录通过。
- 新测试目录：D:/FloatDesk/artifacts/local-session-recovery/YueYuOrb.exe；包含清理恢复入口与本轮停止语义修复，Broker/Agent/Client 沿用已验证的相同版本。没有自动停止用户正在使用的月语或注销主桌面。

### 用户批准清理 4 后的实际结果

- 用户明确批准清理子会话4并复测。先确认命令进程所在父会话为1，logoff 4退出码0；未注销其他会话。
- --local-session --repeat 退出码0，两轮真实流程全部成功：第一轮 session2，第二轮 session3；各自认证成功、记事本启动成功、窗口/输入桌面就绪、TypeText成功、自有会话注销成功。第二轮未被第一轮遗留会话拦截。
- 本轮探针直接调用后端 LogoffOwnedSession，证明等待注销及再启动；正常运行时选择该停止模式由自动化回归覆盖，不把探针误写为设置页按钮已经人工逐步验收。
- 发布目录生成完成、Release构建0警告/0错误；新程序位于 artifacts/local-session-recovery/YueYuOrb.exe。用户需退出旧实例后从新目录启动，避免单实例机制仍唤起旧程序。

## 窗口视觉、分辨率与关闭确认

- 用户新增要求：关闭窗口先以一致风格确认，确认后停止任务、释放输入、注销并清理；取消继续使用。DesktopSessionWindow 已接入生产 ApplicationService.StopEnvironmentAsync，通过既有运行时执行清理，不再只是 Hide。
- 分身窗口使用 SettingsWindowResources 的 ToolWindowShell/TitleBar/CaptionButton 与动态主题色，自定义最小化/最大化/还原/关闭；新增独立同主题 SessionCloseConfirmation 对话框，避开 WindowsFormsHost 的空域覆盖限制。
- TryStopAndCloseAsync 防止并发关闭；取消不触发 Stop，Stop 失败保留窗口/原因，成功后关闭；现有真实WPF回归中增加三条断言，聚焦4/4通过。
- 系统共享 Broker 仍运行，当前关闭流程结束的是会话内 Agent/任务及视图，并未完成用户要求的 Broker 系统服务随窗口关闭停止；后续需同时补下次启动服务机制，不能只停止导致无法重开。
- 新增1024×768、1280×720、1600×900、1920×1080、2560×1440预设，使用 UpdateSessionDisplaySettings；SmartSizing=true 且 ActiveX Dock=Fill。预设分辨率可改变桌面像素，拖窗口使用客户端缩放，不声称拖拽已持续改变来宾实际像素。
- 真实分辨率测试首次在认证后立刻调用返回E_UNEXPECTED，注销清理成功；改为输入桌面就绪后调用1600×900通过，同时将窗口改为1050×700，随后文本输入和注销成功。没有自动回读来宾实际显示尺寸或逐像素截图证明无边缘空白，混合DPI/任意比例仍待手工验收。
- 月语 --startup 在检测到相同数据被另一会话占用时静默退出，避免再次弹出跨会话已启动提示；手动启动错误仍显示。现有注册表启动路径若指向旧程序，旧程序行为不会被本目录修改自动替换。
- Clash等第三方登录启动尚未抑制。没有修改共享Run键、启动文件夹、计划任务或结束主桌面进程；当前 CanSuppressStartupBeforeLaunch=false 继续保持。用户要求的完整防重复自启动仍未交付，不以隐藏月语提示冒充完成。
- 新测试程序目录 D:/FloatDesk/artifacts/local-session-window/YueYuOrb.exe，包含已验证Broker/Agent/Client；Release0警告/0错误。没有自动关闭用户现有月语或修改系统启动项。最终完整回归另记结果。

### 追加：关闭窗口停止共享 Broker，再启动时恢复服务

- 新增 LocalSessionBrokerLifecycle：固定调用系统 sc.exe 查询已安装服务状态；需要启停时请求 UAC，只管理 YueYuOrbSessionBroker，不卸载组件、不删除文件。操作后轮询15秒确认 RUNNING/STOPPED。
- 关闭确认内容增加管理员授权说明。生产窗口确认关闭时先停 Broker，再调用 ApplicationService 清理任务/输入/自有会话。UAC取消或停服务失败时不调用会话停止，窗口保留并提示；进程内资源的清理由后续运行时执行。
- ServiceStartingSessionBroker 在引导 Agent 前确保服务运行，避免停服务后无法再次打开。首次仍需要安装服务，不会把启动服务冒充服务安装。
- 首次实机 sc stop 返回1061，但后续查询已STOPPED；按期望终态轮询处理该竞态。失败探针自身创建的session2经核对父会话1后清理，后续探针finally确保服务停止报错也会注销自有会话。
- 最终 --local-session --repeat 退出码0：session6/session7各自完成服务启动、创建、认证、应用启动、就绪、1600×900更新请求、1050×700窗口调整、输入、服务停止和自有会话注销。此为服务生命周期/底层后端实测，不等同用户逐一点击真实确认框的人工验收。
- 新发布目录已更新最终主程序，Release0警告/0错误。追加服务修复前完整1177项通过；追加后完整回归出现窗口探针超时（UI702/703），并发真实RDP探针可能干扰，不能将推测当作根因；串行UI复跑结果随后记录。
- 最后串行UI复跑703/703通过；查询 Broker 为STOPPED，未枚举到 SessionAgent 进程。diff --check无错误。保留前次超时记录，不称单次完整回归全绿。

## 分辨率三点菜单、原始画面滚动与轮盘选择

- 用户明确：允许拖边放大/缩小，但不能超过当前分辨率。已去掉临时的只允许缩小钩子，仅保留DPI换算后的 MaxWidth/MaxHeight；最低尺寸也受分辨率限制。选择新分辨率后窗口恢复到相应上限，仍可缩小。
- 删除旧的分辨率下拉/应用工具栏，在最小化左侧增加竖排三点按钮。菜单复用主题背景、边框、按钮，显示当前勾选预设，点击后更新分辨率。点击菜单外自动关闭。
- SmartSizing=false；用WinForms AutoScroll Panel承载固定像素尺寸ActiveX，缩小视口只裁剪，不缩放桌面；横竖滚动由原生面板管理，避免WindowsFormsHost直接嵌WPF ScrollViewer的空域/裁切问题。
- 真实探针session6：1600×900更新请求成功，窗口1050×700；HorizontalScroll.Visible=True、VerticalScroll.Visible=True，AutoScrollPosition实测(-250,-150)。之后输入成功、Broker STOPPED、自有会话注销，退出码0。未做混合DPI和逐像素图像比对。
- 轮盘DesktopSessions从原来的直接设置入口改为根据已启用模式环境列表：0个打开设置、1个直接Start/Show、多个在悬浮球旁弹出同主题简洁列表。点击外部关闭；长列表可滚动。复用生产ApplicationService校验，不绕过后端可用性；Hyper-V生产后端未接通的限制仍然存在。
- 新增DesktopSessionLaunchSelection及行为回归：只有一个启用模式时单项、多项、全关闭筛选；先观察缺实现失败，再1/1通过。WPF测试新增1024×768上限、缩小后放大仍受上限约束，连同关闭流程聚焦4/4。
- 发布目录 D:/FloatDesk/artifacts/local-session-menu/YueYuOrb.exe，包含Broker/Agent/Client；Release0警告/0错误。需先退出旧程序再运行，未覆盖旧目录或发布GitHub。
- 菜单实际鼠标点击、轮盘多个真实环境选择和高DPI视觉仍待用户手动验收；真实探针验证的是RDP视口与生产分辨率接口，不冒充全部UI流程实测。
- 最终完整回归 Core183/183、Infrastructure141/141、Windows151/151；UI702/703，AudioControlWindowTests.DeviceVolumeAndMuteControlsUseDisplayedEndpoint 在63行失败。本轮未修改音量代码；单独重跑1/1通过，完整UI再跑结果后续补充。不把一次单独通过当作已排除不稳定因素。
- 最后串行UI复跑703/703通过；本轮各项目最后结果合计1178项通过，前次音量失败保留，不称单次全绿。Release0警告/0错误、diff检查无错误。

## 完整画面尺寸与干净启动验证

- 用户最新尺寸语义：所选分辨率指画面区，外框需加标题栏/边框。ApplyResolutionBounds使用实测ActualWidth-RdpHost.ActualWidth、ActualHeight-RdpHost.ActualHeight加回装饰开销；Loaded和DPI变化更新上限，选择分辨率后恢复完整视口。不是将整个外框严格限制在画面像素以内。
- 真实探针新增完整视口不得有滚动条断言，修复前horizontal=True/vertical=True失败；修复后两次独立子会话实测完整视口False/False，缩小后True/True，滚动250/150、输入、服务停止与注销均成功。探针退出码0。
- 调查中发现旧探针使用new App会执行生产OnStartup，可能因已有主实例而Shutdown、唤起生产运行时，之前声称探针完全隔离不够准确。现改独立WPF Application，从项目App.xaml读取真实ResourceDictionary，不调用生产OnStartup、不会初始化AppRuntime或修改用户设置。首次修复尝试继承App因XAML资源类不匹配失败，已改为独立Application并真实通过。早期探针数据保留，但其运行时隔离结论按本节修正。
- 干净启动技术实验：使用SecuredSettings2.StartProgram，仅在 --clean-shell-probe 模式指定固定notepad.exe；不修改任何Run键、计划任务、全局Shell或结束主桌面进程。实际session9仍有explorer=1；Clash=0、YueYuOrb=0只证明该次观察，不能证明阻止了所有自启动。
- 因此不能将该实验当作“仅允许设置中的应用启动”能力，也没有将生产CanSuppressStartupBeforeLaunch改为true。当前同账户本机子会话的严格干净启动仍未解决；需要进一步验证可在登录前限定且不影响父桌面的机制，否则只能将严格隔离需求转交具有独立系统/账户的VM后端。
- 官方依据：IMsTscSecuredSettings.StartProgram（Microsoft Learn）描述替代默认shell，但不承诺忽略所有登录任务；真实子会话结果优先，不因设置API成功而宣称功能完成。

- 完整回归曾有3个DesktopSessionControlTests失败：测试直接使用生产固定控制管道，与正在运行的月语争用。新增可选管道名供隔离测试使用，生产默认管道和身份校验保持原样；每测试实例随机命名，聚焦3/3通过，没有关闭用户主程序。
- 本轮新测试目录 D:/FloatDesk/artifacts/local-session-fit/YueYuOrb.exe，包含完整视口尺寸修复，未将干净启动实验改为生产默认；旧包没有被覆盖。
- 最后完整回归Core183、Infrastructure141、Windows151全部通过；UI702/703，WheelScrollEasesThroughIntermediateFrames因未观察到中间帧失败。单独连同分身设置/生命周期复跑6/6通过。未修改轮盘动画代码，不把该复跑称作单次全量全绿。Release0警告/0错误，diff检查无错误。

## 跨会话提示与按环境记住分辨率

- 用户截图再次显示DataLockedOtherSession。App对该明确跨会话锁结果统一静默退出，不再依赖--startup参数，也不发送唤起主桌面消息；不会创建第二套AppRuntime。原实现仅--startup静默，其他启动入口仍弹窗。本轮修复限当前新二进制，不会修改已有旧版程序或第三方启动入口。
- EnvironmentProfile新增DesktopWidth/DesktopHeight，旧JSON默认1280×720，验证800×600至3840×2160。设置每环境可选启动分辨率；Launcher和Window初始参数都使用profile值，不再硬编码1280×720。
- 菜单切换成功后通过ApplicationService外的SettingsCoordinator.UpdateAsync原子更新该环境分辨率，不改其他环境/任务；保存失败显示已切换但未保存，删除环境不被重新创建。设置页未编辑分辨率时保留运行中记忆值；用户明确改分辨率时草稿优先。
- DesktopSessionResolutionPreferenceTests先缺实现失败，后通过JSON往返、默认值、非法尺寸/已删除环境拒绝；新增草稿与最新分辨率合并回归通过。
- 真实探针使用1024×768 profile启动，实际视口canvas显示1024×768；切换1600×900调用保存回调，完整尺寸无滚动条、缩小双向滚动通过，后续输入及清理按探针输出记录。此探针使用隔离内存保存回调；生产落盘依赖SettingsCoordinator与JSON契约测试，不冒充已手工重启用户程序验收。
- 最终完整Release回归Core184、Infrastructure141、Windows151、UI704，共1180/1180通过。用户要求的阻止其他已运行第三方应用重复登录启动仍未实现；不以静默月语提示冒充完成。
- 新本地测试目录D:/FloatDesk/artifacts/local-session-preferences/YueYuOrb.exe；需退出旧实例再运行，避免单实例机制继续使用旧二进制。没有自动修改/结束主桌面的第三方应用。

## 2026-11-07 本机 Clash 计划任务自启去重修复

- 真实入口：Clash Verge (Admin)计划任务，单ExecAction指向D:/Clash Verge/clash-verge.exe、参数为空，触发器MSFT_TaskLogonTrigger，Interactive+Highest。主桌面原Clash PID8916，服务PID21788，核心PID20044。此前仅把问题笼统归为Explorer自启不够具体，本节替代该归因用于Clash。
- 准备并只读Preview修复脚本；原计划禁止修改共享自启动，因此向用户说明具体变更后获得明确授权：备份并修复这一任务，保留触发器、用户、参数、最高权限、工作目录及条件。用户授权不是对所有第三方启动项的批量修改许可。
- 实现StartupApplicationGuard：非当前控制台执行时跳过；主桌面已有相同完整路径程序时跳过；否则带原参数启动。每路径互斥防守卫并发；无法读取候选进程时失败关闭，不盲目执行。核心行为测试先观察缺实现失败，后2/2通过。此守卫按用户上下文执行，不通过Broker提供任意提权程序启动接口。
- 原任务指纹D87FE97E0D5CE9BCBE8DF8346E66775CA2B443DD33918F13EA599E71CAFB072E；已备份到C:/Program Files/YueYuOrb/desktop-sessions/startup-guards/Clash-Verge-Admin.D87FE97E0D5CE9BCBE8DF8346E66775CA2B443DD33918F13EA599E71CAFB072E.xml。修改后指纹CE861D814F8EFDA99A0A5B43D7AD320E837A1E154E0EBC4532D457C8FCF3757C，恢复元数据与脚本同目录保存。
- 修改后的任务命令为受保护Agent的--guard-startup-app模式；只改变执行入口，查询对比确认Triggers/Principals/Settings/WorkingDirectory全部原样。没有结束Clash或改订阅、代理配置、服务设置。Guard Agent改为WinExe，真实PE子系统=2，避免启动控制台黑框；真实子会话认证/输入仍通过。
- 临时Win32_ProcessStartTrace监测下两轮真实分身session6/session10：ProbeExit0，OriginalClashPreserved=true，NewClashProcesses=0，TaskRanDuringProbe=true，TaskLastResult0。监测外壳首次因空事件清理最终退出码1，内部断言均通过；修正清理后再跑session11，外壳退出码0，同样守卫确实运行、新增Clash0、原PID不变。事件订阅已删除，没有安装永久监控。
- WinExe最终版真实session12完成创建/认证/启动测试应用/分辨率/滚动/输入/停止服务/注销，退出码0；Clash任务结果0，原Clash/服务/核心仍分别8916/21788/20044，Broker为STOPPED。
- 服务卸载增加active标记保护：任务仍引用Agent时拒绝直接删除Agent，避免破坏Clash开机启动；先按manual-startup-guard.md恢复原任务后再卸载。旧版本安装/卸载器不认识此依赖，不能用其覆盖或删除守卫。
- 此为已经实际应用的本机配置修复；不是宣称同账户子会话严格只允许指定应用启动。其他来源（Run/启动文件夹/其他任务）未批量修改，需要逐项核查。Clash若重建任务，可能需要重做适配；没有重启实测首次主桌面登录自启。
- 新测试目录D:/FloatDesk/artifacts/local-session-startup-guard/YueYuOrb.exe，包含最新Guard Agent/Broker/Client与恢复说明；没有将本机原任务备份复制进发行目录，未发布GitHub。Release0警告/0错误，最终回归结果随后补充。
- 最终无并发真实探针的完整回归Core184、Infrastructure141、Windows153、UI704，共1182/1182通过，退出码0。diff检查无错误。

## 2026-11-07 月语自身跨会话提示再次反馈

- 用户截图仍为月语跨会话数据锁提示。检查时该窗口及主程序已退出，未取得弹窗所属进程路径，不能断言旧版本导致。实际 Run 入口为 `artifacts/local-session-startup-guard/YueYuOrb.exe --startup`。
- 修改前当前发布程序在真实子会话中带/不带 --startup 均正常退出；未重现截图。保留此结论，不把“未重现”写成已定位弹窗来源。
- 新增 OrbStartupRegistration，安装守卫时把月语自己已知的标准 Run 命令转为守卫命令；验证 Agent DLL SHA256 能力标记后才注册。新版卸载恢复原命令，遇未知依赖命令拒绝删除。其他 Run 项不修改。
- 新增回归首先失败（BuildStartupCommand缺少双参数重载），实现后StartupService5项、注册/守卫6项通过。完整Release Core184、Infrastructure141、Windows157、UI705，1187/1187通过。Release构建0警告0错误。
- 已安装新版守卫，能力标记匹配；读取真实HKCU Run确认 Agent -> 当前月语发布路径 -> --startup。两次真实子会话session12/session11完成RDP、认证、记事本、输入、分辨率、滚动和注销；直接启动月语及通过守卫启动均等待正常退出，未被模态提示阻塞。
- 两次新进程事件采集均未捕获作为正对照的主动月语进程，计数为0；第二次加预热和投递等待仍不可靠。两个采集包装器因此退出1，不能用该采集证明“没有重复进程”。实际会话探针均退出0。Clash已有PID未变；此次不增加进程事件证明。
- 结束检查Broker为STOPPED，没有月语主程序或会话Agent残留。当前主程序SHA256为5C43303C87454EECBC52F0E0C9287746C85D9A475FF97DC14343F97BAE7DA7D5。目录 `D:/FloatDesk/artifacts/local-session-startup-guard/YueYuOrb.exe` 已更新，未自动启动用户主程序，未提交/推送GitHub。
- 仍待用户在原操作路径回归及重启首次登录验证；无法替换未知旧版入口的行为，不宣称所有第三方启动已阻止。
