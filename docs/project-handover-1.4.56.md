# 月语悬浮球 1.4.56 交接

日期：2026-11-11。分支 feat/settings-visual-redesign。未提交、未推送；工作区含大量之前版本的未提交改动，请勿 reset/clean 或覆盖。

## 本轮交付

- 设置右上角按当前进程令牌显示普通／管理员权限；提权启动偏好不是当前权限。
- 关于 → 兼容性与风险：只读事实、未知／缺失区分、已知固定修复和报告导出。虚拟机创建和准备前执行门禁；首装管理模块缺失不会多生成不可修复的读取失败。
- 一键准备环境／网络分阶段进度。已提权直接管道读取实际 DISM 百分比，无法量化显示等待态；全局圆角液体轨道。
- 修复证据本地原子保存，重启后重新查询。历史成功不能覆盖新未知状态；服务按需停止不判为卸载。不添加强制覆盖组策略的开机任务。
- 外部 MCP 和助手共用 ProductOperationService 串行作业；诊断、固定修复、有限设置、窗口、分身电源、准备网络。外部保持信任校验，助手保持电脑权限和确认，排队执行前重新校验。MCP 新工具 product_execute/product_status，说明见 desktop-automation-guide.md。
- 原生控制台钩子不再首次 Reveal 就撤掉；关机／保存先隐藏，关闭时不恢复原生 chrome 再退出；临时 HWND 重建与 Suspend 测试已通过。

## 验证

- 完整 Release：Core 218、Infrastructure 216、Windows 444、UI 835，合计 1713 通过。日志 artifacts/compatibility-publish-1.4.56.log。
- 最终非增量构建：0 错误，51 条仓库已有警告。日志 artifacts/compatibility-verified-build.log。本轮新增模块警告已处理，最后 MCP 常量调整后真实 stdio 2/2 通过。
- 真实 WPF 风险页与 0/50/100/等待态几何通过；进度截图已查看。
- 真实宿主只读扫描成功，检测到近期异常／设备证据，要求核对；不归因于 Hyper-V。
- 控制台闪窗 RED→GREEN 使用本进程临时 Form，不是实际 VM 重启实测。
- 包内 MCP 独立启动、随机隔离 pipe、tools/list 包含 product_execute/settings.set，PASS；不会连接用户实例。

## 关键代码

Windows/Diagnostics/CompatibilityPolicy、CompatibilityInspector、CompatibilityHistory、SetupProgress；App/CompatibilityService、ProductOperationService、AppRuntime.ProductOperations；Views/SettingsWindow.Compatibility、SettingsWindow.ProductOperations、SettingsWindow.HyperVPreparation；Resources/SettingsWindowResources；McpServer/Program；Assistant/AssistantTaskBridge；Views/NativeConsoleStartupGuard、VmConnectSurface、HyperVConsoleWindow。

## 边界与后续实测

未执行真实组件安装／重启／网卡变更，未关闭用户 VM，未验证其他电脑或 Windows 11 驱动兼容性。未实测 DISM 端到端进度，也不能保证消除蓝屏；检查是证据与已知规则，不是内核安全认证。原生进程启动到安装隐藏 hook 前的首帧仍可能存在极短竞态；真实关机、重连和凭据／证书交互须现场验收。

ISO、密码、证书、重启仍保留必要的 Windows／界面确认，不宣称 MCP 能无条件自动创建完整来宾。产品工具不接受任意宿主命令或任意设置字段。黑夜模式由现有控制器处理，字幕暂停／系统限制仍适用。

本轮不安装或升级本机服务／证书。更换包后本地 Broker 的版本一致性仍可能需要用户在环境修复主动安装／修复；网络后台服务沿用此前的包身份验证流程。不得把包正常构建当作后端实机验收。

## 本地包

artifacts/release-1.4.56/publish/win-x64/YueYuOrb.exe

artifacts/release-1.4.56/YueYuOrb-1.4.56-win-x64-portable.zip

SHA256 以同目录 SHA256SUMS.txt 为准。
