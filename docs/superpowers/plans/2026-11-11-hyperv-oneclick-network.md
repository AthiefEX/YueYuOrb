# Hyper-V 一键准备网络

用户要求：尽可能一次点击完成创建交换机，减少人工选择；不依赖第三方软件。

## 设计

- 一键按钮提前说明外部交换机创建可能短暂影响宿主网络。点击即授权该次固定用途网络准备；必要的 Windows UAC 不能绕过。
- 优先复用系统 Default Switch，其次明确可用的外部交换机；没有时自动选择唯一活动物理网卡或默认路由最优且无并列的物理网卡。
- 多网卡无法明确判断时只弹一次网卡选择面板，不随机绑定、不选择隧道／VPN 网卡。无活动网卡、缺失 Hyper-V、待重启等明确失败，不伪报可联网。
- 创建外部交换机强制 AllowManagementOS=true。完成后在提升权限的执行端核对 ID、网卡及管理操作系统连接，再将真实结果返回并选中。
- 提权执行固定 App helper 命令，父子使用随机本地命名管道，限制账户／管理员访问并校验 PID、父进程开始时间及映像路径，双方握手后才修改网络。不给任意 Shell、文件或脚本入口。
- 仅清理本次明确创建且没有来宾使用的失败交换机；不删除／重置既有交换机、不关闭 VM、不更改 DNS、防火墙或代理设置。
- 开发验证不自动创建外部交换机或改动当前联网网卡；真实创建留给用户在合适时机点击测试。配置存在不等于来宾网络已验证。

## 步骤

1. 测试网卡自动选择、复用、歧义和失败回读；实现固定用途核心。
2. 提权 helper 与身份验证、有限消息协议及取消处理。
3. 一键按钮、进度、自动选中及必要的网卡选择面板，复用当前玻璃风格。
4. 隔离真实窗口与模拟后端、完整测试、发布新版本地包；更新证据和限制。

## 实现与验证

- HyperVNetworkSetup：复用优先、默认路由选择、歧义返回、手动 IP 保留、外部交换机读回和限于自身 ID 的失败回退。
- HyperVNetworkSetupElevation：普通进程使用同一 EXE 的固定 helper，随机管道 ACL、禁止远程访问、父子 PID／父进程时间与映像检查、握手后才执行；已提权进程直接执行。
- SettingsWindow.HyperVNetworkSetup：一键按钮和提示，必要时网卡选择，成功后自动选中，不与系统组件变更并行。
- 聚焦 11 项通过；实际 WPF 点击一次、模拟创建后自动选中通过。两个 PowerShell 脚本由 Windows PowerShell 语法分析器检查通过。系统实际 cmdlet 参数和 NetAdapterInterfaceGuid 属性只读核对通过。
- 真实宿主验证复用现有交换机，探针明确禁止进入创建分支／启动服务；当前联网网卡没有被修改。真实创建、实际 UAC 提升通道、来宾获取地址与联网没有在本机自动验证。模拟通过不是这些后端实测的替代。
- 最终发布门禁 1672/1672：Core 218、Infrastructure 216、Windows 414、UI 824；Release 0 错误、51 项既有警告。
- 日志：artifacts/hyperv-network-setup-green.log、hyperv-network-setup-ui.log、hyperv-network-setup-native.log、hyperv-network-setup-publish.log。
- 最终包：artifacts/release-1.4.53，ZIP SHA256 6b1ccfe2a6b38f51c0843f283dd240831679cf24624be460d6da23d4bc3c3ab0。未提交／推送 GitHub。
