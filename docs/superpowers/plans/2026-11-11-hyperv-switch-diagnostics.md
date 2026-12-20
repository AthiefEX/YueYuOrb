# Hyper-V 首装交换机为空：诊断与提示修复

## 已确认的真实证据

- 当前实体宿主管理员查询存在 Default Switch；受限工具上下文读取被拒绝。这不能证明另一台电脑的失败是权限造成。
- 当前测试 VM（8f10b015-1df9-4682-8a18-a32d76d9f119）宿主处理器 ExposeVirtualizationExtensions=false。
- 通过已有凭据 PowerShell Direct 只读查询来宾：Hyper-V 管理模块不存在；vmms、hns、vmcompute 不存在；只有 SharedAccess，状态 Stopped/Manual。Get-VMSwitch 为 CommandNotFoundException。CPU 虚拟化扩展、SLAT 查询为 false。
- 因此当前测试来宾没有准备好 Hyper-V 宿主环境，且未开放嵌套虚拟化。没有安装、关机、重启或修改网络／CPU 设置。
- 另一台实体电脑没有实测数据，不能推断同样根因。

## 软件缺陷与修复范围

1. 交换机查询失败、真的没有交换机、服务未运行应分别呈现结果，不能只显示空框。
2. 一键安装区下拉框旁显示正在读取／缺失原因／处理入口及重新读取；日志仅记录代码与数量，不记录网卡地址、凭据或 PowerShell 原文。
3. 明确“打开环境修复”和 Hyper-V 管理器入口；不伪造交换机，不自动重置或改造宿主网络。
4. 读取有超时，晚到结果不覆盖最新刷新。创建前没有选中实际交换机时给出明确原因。
5. 真实窗口模拟不同结果；正常宿主只读验证；全套测试和新便携包。

诊断修复在 1.4.52 完成：1666 项测试通过，宿主只读结果 Ready／1 个交换机，真实窗口错误提示及晚到结果保护通过。随后用户要求增加一键创建，最终交付 1.4.53，详见 2026-11-11-hyperv-oneclick-network.md。未向当前测试 VM 开放嵌套虚拟化，也没有在其中安装 Hyper-V；来宾实查是 Windows 10 Education 22H2（19045），不能将缺失归因于 Windows 版本不支持。

参考：Microsoft 嵌套虚拟化文档 https://learn.microsoft.com/en-us/windows-server/virtualization/hyper-v/enable-nested-virtualization 。要求在外层虚拟机关闭时由宿主开放虚拟化扩展；本次未执行该变更。
