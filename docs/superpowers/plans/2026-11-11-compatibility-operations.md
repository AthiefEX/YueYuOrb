# Compatibility, progress and product automation implementation plan

> 当前模型按 executing-plans 自行实施、验证、自审。用户已明确授权按前述风险检查方案开发，不再重复征求设计批准。不提交或推送，不覆盖既有未提交工作。

**Goal:** 安装前自动检查兼容性，提供受限自动修复和真实进度；补齐外部 MCP／内部助手的产品诊断操作，减少控制台切换闪窗，正确显示实际权限并复查修复持久性。

**Architecture:** 沿用 WPF/.NET/SQLite 与既有环境修复、授权和任务框架。独立的只读事实采集→纯风险规则→报告→显式固定修复动作→重新采集验证。查询失败为未知而不是缺失，服务按需停止不是卸载。修复记录描述过去成功事实，不能代替当前实测。

**Constraints:** Windows 10 22H2/11 x64，配置 SchemaVersion=1；不扫描用户文档，不导出密钥／转储／原始系统消息；不自动停用安全组件、反作弊、驱动、网卡绑定或注销未知会话；不运行 Driver Verifier。不得宣称能保证不会蓝屏。系统变更须通过现有 Windows 授权和明确操作路径，重启仅显式确认。

## Tasks

- [ ] T1 权限与状态：权限徽标显示实际令牌，普通权限查询失败与组件未启用分开；测试两种徽标及拒绝查询。涉及 SettingsWindow、HyperVFeatureManagement/PreparationPolicy 及回归。
- [ ] T2 风险采集与规则：OS/权限/重启、Hyper-V/嵌套、组件／服务／模块／载荷、设备错误／驱动元数据、系统 bugcheck/异常重启/服务失败等有界技术证据。已装反作弊仅提示待确认，不能认定冲突。区分 blocker/warning/info/unknown，含依据、解决方式和支持的固定修复动作。
- [ ] T3 UI 与安装门禁：关于→兼容性与风险检查；手动检查、导出脱敏报告、可修复项一键处理并复查。自动安装和手动创建前执行，只阻止明确不满足条件和当前安装范围的未知关键状态；未解决的崩溃证据需用户确认。存储修复前后快照／启动边界，重启后只读复查；不因状态读取失败重复重装。
- [ ] T4 真实进度：一键准备环境／网络显示分阶段状态，DISM 等可测过程回传真实百分比，无法量化不编造百分比。统一全局 ProgressBar 玻璃圆角水管轨道／液体填充；无量化时显示明确阶段和等待态，失败／需重启不显示完成 100%。
- [ ] T5 产品控制：核对既有 MCP 和助手工具清单；通过共用结构化产品操作接口补诊断／能力查询／固定修复／受支持设置与窗口／分身管理。外部调用继承信任连接；内部调用继承助手权限和预览确认；耗时操作返回作业 ID 与真实状态。拒绝任意命令和静默重启，不绕过 UAC，不把工具返回空值视为成功。
- [ ] T6 控制台闪窗：核对 NativeConsoleStartupGuard、VmConnectSurface 及关闭／重连顺序；连接／断开／重启期间只显示月语占位层，原生顶层 HWND 在创建、重新建窗和分离时均保持隐藏，嵌入后再显示画面。失败可恢复并保留错误，不能藏掉 Windows 凭据／证书／UAC 确认。
- [ ] T7 验证与交付：逐项 RED→GREEN，真实只读系统证据和隔离 WPF 截图、MCP 进程协议／助手同源工具测试、控制台真实场景可行时验证。全 Release 测试／构建，新目录便携包与交接文档。未实测的设备／内核／嵌套安装／外部模型条件明确记录。

## Current evidence

### 实施进度与证据（2026-11-11，1.4.56 候选）

最终交付：`artifacts/release-1.4.56/publish/win-x64/YueYuOrb.exe`，版本 1.4.56.0；便携 ZIP 308197055 字节、1430 个条目，SHA256 `e3b340765369b4d9af416bced01720bd8f5068e4d2ba55b2defa1298cb860302`。六个关键程序／文档条目与磁盘哈希一致；未发现用户配置、密钥、笔记／聊天数据库、浏览器或日志目录。最后 MCP 常量修正后重新发布该组件并重打包，真实 MCP stdio 2/2 及包内独立工具清单验证通过。最终非增量构建 51 警告、0 错误。未安装服务、未重启、未提交或推送。

完成度：T1–T5 的实现与可在隔离环境完成的验证已交付；T6 生命周期修正已交付、实机断线／首帧竞态验收仍待；T7 本地构建／回归／包核对／交接文档已完成，跨电脑、Windows 11 和真实安装验收按下方边界保留，不能标为全部环境通过。交接入口 `docs/project-handover-1.4.56.md`。

T1–T5 已接入并通过下列回归；T6 已完成生命周期修正与真实临时 HWND 复现验证，真实 VM 关机／重连仍待用户场景验收；T7 正在打包。上方任务复选框保留为完整验收清单，不以构建成功宣称所有物理电脑通过。

- `compatibility-progress-green.log`：进度解析、固定准备命令、风险策略和持久化 43 项通过（后续增加首装门禁用例）。
- `compatibility-history-red.log`：拒绝未知修复动作／损坏记录的两项原始失败；修复后通过。重建 history 对象、更新 BootEpoch 后保持历史证据，但新未知状态仍阻止安装。
- `first-setup-gate-red.log`：首装管理模块已知缺失时，不应额外生成不可修复的 Get-VM 失败门禁。已修正为仅管理命令实际存在时评估读取失败。
- `compatibility-ui.log`：真实 WPF 风险页显示未知且阻止安装；圆角进度条的 0/50/100% 实际几何和等待态通过。截图 `compatibility-evidence/progress-pipe.png` 已查看。
- `console-guard-red.log` 复现首次 Reveal 后重建原生窗露出；`console-guard-final.log` 验证持续钩子和 Suspend 阶段继续隐藏。只使用本进程临时 Form，不操作用户 VM。关闭时不恢复即将销毁的原生边框；保留按 PID 及窗口类别限制和有 owner 的系统交互窗。
- `compatibility-final-tests.log`：Core 218、Infrastructure 216、Windows 444、UI 835，共 1713 项通过。含真实 MCP stdio＋受保护 pipe 对产品作业的信任连接测试、助手权限撤销、队列撤销、范围拒绝、失败结果保留。产品执行器在这些协议测试中为替身，不能据此认定真实环境已修复。
- `compatibility-final-native.log`：本机实际已提权，Hyper-V 角色／管理模块／hypervisor 均存在，事件／驱动读取成功；有近期异常与设备证据，要求核对，未认定因果，不执行修复。
- 增加 `product_execute/product_status` 共用串行有界作业；宿主动作显式 Global，分身电源显式已有环境。固定修复需要当前报告支持；不执行任意宿主 Shell、自动重启或绕过凭据／证书。设置仅允许主题、浏览器置顶、黑夜模式；完整 ISO 创建／来宾凭据仍是现有界面流程，不谎报全自动。
- 新的兼容性／进度／产品代码分析警告已处理；仓库仍有之前未提交代码的分析警告，未为此改写无关功能。实际数量以最终独立构建日志为准。

自审修正：首装模块门禁、排队期间授权再次校验、未知事件／驱动需确认、暂停时已有 owned 控制台隐藏、失败／重启不得填成完成。修复证据只表示某次读回，下一启动真实检测优先；没有添加隐式开机服务来强制覆盖系统或组策略。

未完成的环境验收：本轮未安装组件／重启、未实测 DISM 安装端到端百分比、未动用户真实 VM，未在 Windows 11／其他驱动电脑做蓝屏与控制台全流程验收；启动 guard 安装前的极短原生进程首帧仍不能据替身测试保证不存在。检查不能消除全部内核／固件风险。

### 权限徽标验证（2026-11-11）

设置页右上角由当前进程 WindowsIdentity/WindowsPrincipal 实际令牌决定“本地保存 · 普通权限”或“本地保存 · 管理员权限”，不读取下次启动提权偏好。真实设置窗口探针在四种设置配置中逐次核对控件文本与当前令牌一致；`dotnet run --project tools/SettingsWindowProbe/SettingsWindowProbe.csproj -c Release --no-restore -p:NuGetAudit=false` 退出 0，Settings window lifecycle PASS。证据：`artifacts/permission-badge-probe.log`。未据此声称整个兼容性计划完成，也未生成新发行包。

测试来宾 d6432f89-c175-420e-8b04-4b390aa9294c：嵌套开启，Education 19045，Hyper-V 全部 Enabled，vmms/hns/vmcompute Running，Default Switch 可读。日志却 featureEnabled=false、hypervisorLaunchEnabled=false，且应用 isElevated=false；单独提升的安装命令成功，不代表主进程的受限查询也成功。现有权限徽标在 XAML 中硬编码“普通权限”。MCP 已有任务／桌面动作，内部助手已有受控应用、桌面、任务操作；尚需补产品环境诊断和固定修复操作。
