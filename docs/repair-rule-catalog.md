# 月语诊断规则依据与边界

日期：2026-11-13。此表记录当前内置诊断的依据和验证级别，不代表已经在每台电脑上完成真实修复。

| 规则/错误码 | 依据 | 处理级别 | 验证状态 |
| --- | --- | --- | --- |
| `browser.webview.runtime-missing` | WebView2 官方版本检测 API 在找不到运行时时返回文件不存在；其他初始化失败还可能涉及用户数据目录或子进程权限 | 确认运行时缺失才建议官方安装；普通初始化异常只诊断 | 规则单测；未在缺失运行时的实机验证安装 |
| `local.broker.missing-or-outdated` / `local.terminal.disabled` / `local.child.disabled` | 同一快照中的产品载荷、服务和WTS状态 | 载荷完整、事实明确、功能已启用时才计划固定修复；前置失败跳过依赖项 | 规则单测和隔离WPF调用链；不证明现场启动已通过 |
| `hyperv.components.missing` / `hyperv.service.stopped` | 组件、管理命令、服务的统一快照 | 不支持的版本、关键未知及待重启不重复安装；无关Hyper-V未知不阻断浏览器 | 范围门禁RED→GREEN及计划测试 |
| `0x800f081f` / `0x800f0906` | Windows更新与组件源错误说明 | 诊断组件源和系统版本匹配，不自动下载未知DLL或更换镜像 | 本地说明单测，未复现目标电脑组件源故障 |
| 待重启修复续检 | 本机启动标识、程序版本、动作和当前功能范围 | 启动时只读复查，变化后要求新计划；不后台重放安装 | 持久化/版本变化/未知/损坏记录测试；未实际重启主机验证 |
| 虚拟机删除残留 | Remove-VM只删除注册配置，不删除虚拟磁盘 | 预览挂载盘/检查点/父盘与共享引用，精确清理，保留失败收据；不清空公共目录 | 生产PowerShell执行器+临时文件测试；现有VM只读预览，未删除真实VM |
| `BrokerChildSessionMismatch` | 本项目 Broker/Agent 的父子会话、调用者与进程身份校验 | 身份不匹配需保留证据；仅明确已安装产品载荷不一致时修复载荷 | 本地模拟；其他电脑现场仍待 |
| `ChildSessionQueryFailed` | 本项目 WTS 返回码及子会话查询阶段 | 查询失败归为未知，不按未安装处理，不接管未知会话 | 规则单测；未重现目标电脑错误 |
| `HyperVFeatureDisabled` / `HyperVManagementMissing` | Windows Hyper-V 角色与 PowerShell 管理模块分别检查 | 仅查询成功且状态明确时建议安装；需管理员授权与重启复查 | 兼容性规则测试；当前轮未做真实安装 |
| `HyperVSwitchRequired` | Hyper-V 虚拟交换机是虚拟机联网所需连接；创建 VM 可暂不接入交换机 | 先查实际交换机列表和模块，再引导准备网络；不删其他交换机 | 诊断规则测试；未做真实网络变更 |
| `HyperVGuestAgentNotPaired` / `GuestOperationFailed` | 本项目宿主、来宾和 Agent 分阶段握手 | 从来宾控制台、配对和凭据查起；不因来宾故障重装宿主组件 | 诊断规则测试；未做真实来宾安装 |
| `RecentBugcheck` / `UnexpectedRestart` | 有界系统事件只证明异常或崩溃记录；时间接近不证明具体因果 | 未确认时阻止自动批量系统修复；逐项确认后可继续有明确证据的动作，事件时间变化使旧确认失效 | 规则单测；不能据此保证避免蓝屏 |
| 设备错误码 `10/12/14/28/31/43` | Microsoft 设备管理器问题代码定义；类名和设备身份哈希来自当前 CIM 读取 | 给出错误含义、可能影响、厂商驱动核对路径；不自动安装未知驱动 | 说明单测；具体硬件需设备管理器复查 |
| 人工风险决定 | 本次扫描的需确认项代码与证据生成临时指纹 | 全部确认仅授权当前扫描；全部跳过只允许其他修复，不授权虚拟机安装；证据变化后失效 | 决定单测与实际 WPF 探针 |
| 已确认无影响白名单 | 用户确认后保存当前证据；系统事件使用时间、编号及停止代码，设备使用实例哈希 | 后续 UI 收起该项；原始报告仍保留。所有需确认项可手动入列；新的事件或设备证据重新显示。未知状态不被当作可安装组件的证据 | 本地持久化单测；其他电脑待验证 |

官方参考：

- [Windows 客户端与服务器安装 Hyper-V](https://learn.microsoft.com/en-us/windows-server/virtualization/hyper-v/get-started/Install-Hyper-V?pivots=windows&tabs=powershell)
- [创建 Hyper-V 虚拟机与交换机要求](https://learn.microsoft.com/en-us/windows-server/virtualization/hyper-v/get-started/Create-a-virtual-machine-in-Hyper-V)
- [创建并配置虚拟交换机](https://learn.microsoft.com/en-us/windows-server/virtualization/hyper-v/get-started/create-a-virtual-switch-for-hyper-v-virtual-machines)
- [WebView2 运行时版本查询 API](https://learn.microsoft.com/en-us/microsoft-edge/webview2/reference/win32/webview2-idl)
- [WebView2 用户数据目录与安全工具影响](https://learn.microsoft.com/en-us/microsoft-edge/webview2/concepts/measures)
- [设备管理器问题代码](https://learn.microsoft.com/en-us/windows-hardware/drivers/debugger/device-manager-problem-codes)
- [Hyper-V 宿主要求](https://learn.microsoft.com/en-us/windows-server/virtualization/hyper-v/system-requirements-for-hyper-v-on-windows)
- [事件 41 的排查与局限](https://learn.microsoft.com/en-us/troubleshoot/windows-client/performance/event-id-41-restart)

规则只引用程序内固定执行器，不携带网络下载命令或可执行脚本。新增系统修改能力需要程序升级、针对性测试和真实环境验收。故障档案保存有界技术元数据；默认不存密码、聊天、完整路径、截图或内存转储。
