# 月语悬浮球 1.4.55 测试版交接

日期：2026-11-11（Asia/Hong_Kong）。继续处理用户提供的 18:07、18:27 诊断包、本地分身 BrokerChildSessionMismatch、虚拟机来宾连接失败和缺少重启确认。当前模型自行实现、验证、自审；未提交、未推送。

## 最终产物

- 程序：`D:\FloatDesk\artifacts\release-1.4.55\publish\win-x64\YueYuOrb.exe`
- 便携包：`D:\FloatDesk\artifacts\release-1.4.55\YueYuOrb-1.4.55-win-x64-portable.zip`
- EXE SHA256：`d31b38cc263e9111b3debe62558d4b1f98c48cdd976230b6696654853e845baf`
- ZIP SHA256：`b0faf04e24162345ba5f3f1cdc8d202e7e1d67e855d51a2344be10d4ace8a4e1`
- Agent ZIP SHA256：`63df91cefb84b4359d1c651d880a80a6981b184bb34bf4e34b74e12bc56e57ec`

升级后需在新包的“关于 → 环境修复”安装/修复本地分身服务，同步本次变更的 Broker／Agent。程序仅检测差异和提供修复入口，没有自动修改当前宿主服务。不能用旧版修复操作代替新包的组件同步。

## 发现与修正

1. 本地探针原先使用 WTSQueryUserToken 得到会话基础令牌，与提权主程序可能不同；查询失败只返回 uint.MaxValue，被错误归为编号不一致。现改为从认证管道调用者进程复制其原有主令牌，检查 PID 启动时间、SID、TokenSessionId；不增加令牌权限。目标子会话 Agent 仍使用其目标会话令牌，未改为在主桌面运行。
2. 父会话探针使用固定 20 字节版本帧，包含父会话、是否存在、实际子会话和原生错误。缺失最多等 2 秒，真实访问错误立即返回。PID/SID/会话校验和真正编号不一致的拒绝保持。数字诊断字段通过 Broker → Client → 启动结果 → 日志传递，不记录 SID、凭据或进程参数。
3. 启动前对比受保护安装目录与随包 Broker／Agent 的六项核心载荷哈希；不一致时在创建子会话前拒绝并提示修复，环境页也不再因服务存在就显示完全一致。
4. Hyper-V 模块检测漏掉 `Hyper-V/1.1/Hyper-V.psd1`、`Hyper-V/2.0.0.0/Hyper-V.psd1` 等正常布局，导致宿主角色已正常仍循环提示重装。现支持版本化目录；真正管理操作仍使用既有命令／宿主运行状态检查。
5. 18:27 包已证实宿主组件、模块、hypervisor 均正常，交换机 Ready。界面报错是来宾 PowerShell Direct RemoteException HRESULT0x8004100e；此码表示无效 WMI 命名空间，但故障电脑的具体来宾组件尚未实查。新版本在来宾认证 RDP 预检 TerminalServices 提供程序，失败时不先修改其防火墙；认证准备的 GuestOperationFailed 可以回退原生控制台并提示手动登录。取消、证书错误、外部自动登录配置冲突不被该回退吞掉。没有重建 WMI、重装来宾或绕过 Windows 证书校验。
6. Windows 明确返回 3010／待重启时，安装页、单项／批量环境修复和组件更改提示统一玻璃圆角确认窗。“稍后”或关闭不重启；只有明确确认后调用 `shutdown.exe /r /t 0`，不带 `/f`，不设置会隐含强制关闭的延迟。用户未看清所说蓝屏内容，不能将它判为正常重启或声称已修复内核崩溃。

## 验证

- 最终发布脚本全套：Core 218、Infrastructure 216、Windows 430、UI 828，共 1692/1692。
- Release 构建 0 错误，51 项既有警告；没有新增警告归零的虚假声明。
- 真实当前进程令牌复制：SID 与 AuthenticationId 一致；PID 启动时间和会话不符被拒绝。
- 真实跨进程 Agent 版本帧读取成功，只做子会话查询，未创建会话。
- 本机受限工具上下文查询返回 Win32 5；管理员上下文能看到既有子会话 2。仅只读观察，未创建／接管／注销会话。此对照支持上下文相关缺陷，但不能代替故障电脑的端到端成功证据。
- Broker 管道错误技术信息往返、真实不同子会话拒绝、旧／无效帧拒绝、载荷漂移、版本化模块、来宾错误不触发宿主重装、受限回退策略通过测试。
- 真实 WPF 重启确认窗截图和按钮决策通过；使用注入执行器验证确认与取消，未真实重启电脑。安装页组件／网络衔接及重启阻断仍通过模拟 UI 验证，未在宿主重新安装角色或新建交换机。
- ZIP 1429 项，主程序／App 与 Windows DLL／Agent DLL／Broker／用户指南与发布目录逐项一致，SHA256 清单通过。未发现运行时配置、聊天／笔记数据库、日志、浏览器登录数据库或 PFX 私钥。
- `git diff --check` 通过。未终止用户软件、未修改宿主证书或网络、未对故障电脑／来宾执行自动修复。配置 SchemaVersion 保持 1，既有未提交工作保留。

## 尚待真实验证

- 用户故障电脑上安装本版 Broker 后的本地分身启动，以及不换包重启后的再次启动。
- 用户新装虚拟机原生控制台回退、来宾具体 Windows 版本／WMI 提供程序和认证 RDP 恢复。
- 蓝屏是否带停止代码及其原因；目前诊断包不包含足以定位内核崩溃的证据。
- Windows 11、混合 DPI 和新机器首次 Hyper-V 角色安装。

实现过程：`docs/superpowers/plans/2026-11-11-broker-reboot-analysis.md`。证据：`artifacts/broker-context-green.log`、`broker-restart-ui.log`、`broker-hyperv-preparation-ui.log`、`broker-hyperv-restart-final-tests.log`、`broker-hyperv-restart-publish.log` 及发布目录 `test-results`。

官方错误码参考：https://learn.microsoft.com/en-au/troubleshoot/sql/tools/error-message-when-you-open-configuration-manager ；WTS API：https://learn.microsoft.com/en-us/windows/win32/api/wtsapi32/nf-wtsapi32-wtsgetchildsessionid 。SQL 文章仅用于核对错误码含义，不将其修复命令应用到本项目或来宾。
