# 月语悬浮球 1.4.53：一键准备虚拟机网络

## 当前能力

- 网络列表旁直接显示管理模块缺失、vmms/hns 服务问题、交换机不存在、读取超时／失败等原因，不再只显示空白。日志记录代码、类型和 HRESULT，不记录网卡地址或命令原文。
- 一键准备网络优先复用系统 Default Switch／唯一可用外部交换机；无可用网络时按活动物理网卡及默认路由选择，并创建允许宿主管理共享的外部交换机，读回成功后自动选中。
- 多网卡无法判断时选择；多个可用外部交换机时提供现有列表。固定 IP 不自动重绑；没有网卡、组件缺失或待重启时按说明处理。
- 普通权限进程通过固定 helper 请求 UAC，限制本地账户／管理员管道访问，验证父子身份并握手后执行；不保存管理员密码、不修改 DNS／防火墙／代理配置。
- 创建可能短暂中断宿主网络，按钮前已有说明。开发期间没有实际创建外部交换机、重绑网卡、关闭 VM 或开放嵌套虚拟化。

## 真实调查结果

- 当前实体宿主存在 Default Switch，新诊断读取 Ready／1。
- 当前测试 VM 是 Windows 10 Education 22H2（19045）。PowerShell Direct 查询没有 Hyper-V 管理模块、vmms、hns、vmcompute；宿主 ExposeVirtualizationExtensions=false。其缺失不能通过“重启软件／勾选管理员”替代安装组件、支持的嵌套配置及所需电脑重启。
- 另一台实体电脑的具体根因未实测，需使用新版本刷新交换机并导出诊断日志。

## 验证与未完成实测

- 发布门禁 1672/1672（218 + 216 + 414 + 824），Release 0 错误、51 项既有警告。
- 聚焦选择／复用／失败回退及身份验证测试通过；实际 WPF 单次点击与模拟结果自动选中通过；Windows PowerShell 解析脚本及真实 cmdlet 参数核对通过；宿主复用已有网络通过，创建分支在探针中被禁止。
- 实际外部交换机创建、非提升 UI 的真正 UAC／命名管道完整链路、创建后的宿主静态／动态网络连续性、来宾 DHCP／互联网、Windows 11 未自动实测。不得将模拟测试或打包通过表述为这些后端验证完成。
- 不自动安装 Hyper-V、不自动重启电脑；环境前置条件不满足时仍需完成系统准备。

## 文件与证据

- EXE：D:\FloatDesk\artifacts\release-1.4.53\publish\win-x64\YueYuOrb.exe
- ZIP：D:\FloatDesk\artifacts\release-1.4.53\YueYuOrb-1.4.53-win-x64-portable.zip
- ZIP SHA256：6b1ccfe2a6b38f51c0843f283dd240831679cf24624be460d6da23d4bc3c3ab0
- 计划：docs/superpowers/plans/2026-11-11-hyperv-oneclick-network.md
- 日志：artifacts/hyperv-network-setup-publish.log、hyperv-network-setup-ui.log、hyperv-network-setup-native.log。
- 核心：Windows/DesktopSessions/HyperVNetworkSetup.cs、HyperVNetworkSetupElevation.cs；UI：Views/SettingsWindow.HyperVNetworkSetup.cs。

工作树保留历史未提交变更；本次没有提交或推送 GitHub。中间版 1.4.52 已由 1.4.53 覆盖功能，请使用 1.4.53 测试。
