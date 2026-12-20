# 月语悬浮球 1.4.63 交接

日期：2026-11-13（Asia/Hong_Kong）。仓库D:\FloatDesk，分支feat/settings-visual-redesign。保留全部既有未提交工作，没有提交或推送，没有修改真实VM/服务/证书/网络。

## 本轮变化

- CompatibilityService一次采集产生包含Environment的快照；设置修复和MCP准备操作共用UnifiedRepairPlan和正向验证。
- 自动动作去重，失败跳过依赖而继续独立项目，取消/待重启停止；扫描失败不使用旧结果，重复点击不会生成并行修复。
- 按功能范围隔离未知项。未启用Hyper-V时的管理查询未知不阻止浏览器修复；已确认提醒不伪造健康状态。
- 增加RepairContinuationStore，单项/批量/MCP的待重启动作保存后启动只读复查；版本/范围变化重新生成计划，不自动重放系统变更。
- 六条内置自动动作规则及分阶段故障说明；保留已知来宾错误机器码，记录实际启动结果，新增显式“验证实际连接”入口。
- 主列表删除产品VM也进入完整删除预览；外部导入的VM仅移除配置。Delete预览获取真实挂载和检查点盘链、共享引用、GUID状态文件及文件大小；精确删除，子盘优先，失败保留父盘与收据，支持重试。
- 修复New-VM配置目录嵌套导致系统盘在上级目录被漏掉；保留外部模板、ISO、共享盘、未知文件和链接，不递归清空用户目录。
- 大管理脚本用临时文件传递，重新只读打开并核对内容，持锁执行后清理，规避长命令行执行失败。

## 验证证据

- 初次完整Release测试：1791通过，1项既有DocumentedGeneratorProducesImportableTaskWithValidUnicodeHash在WindowsPowerShell5.1退出等待超时。Core218、Infrastructure234、Windows500通过/1失败、UI839。未修改该测试或其生成器。
- 检查点父盘先删导致子盘残留已观察到RED；修复后四项真实临时文件/生产执行器测试通过，包括共享保护、文件变化、占用和重试。
- 隔离WPF兼容性/统一修复探针通过；深色/浅色删除预览截图已检查：artifacts/compatibility-evidence/vm-delete-Dark.png及Light.png。
- 当前真实VM仅做只读预览：1个磁盘、3个配置/状态文件，共41951552000字节。没有执行真实删除。
- 发布验证在全新artifacts/release-1.4.63-repair-cleanup-final中进行；只排除上述已复现的旧超时测试。最终结果和包哈希见该目录的测试结果/SHA256SUMS.txt。

## 主要文件

- Windows/Diagnostics/UnifiedRepairPlan.cs、RepairRuleCatalog.cs、RepairSnapshotCollector.cs、FunctionFailureCatalog.cs。
- App/CompatibilityService.cs、Views/SettingsWindow.UnifiedRepair.cs、ConnectionVerification.cs、ProductOperations.cs。
- Infrastructure/Diagnostics/RepairContinuationStore.cs、AppRuntime.EnvironmentRepair.cs。
- Windows/DesktopSessions/HyperVVmDeletion*.cs、HyperVDeletionReceiptStore.cs、HyperVVirtualMachineManager.Deletion.cs、TemporaryPowerShellScript.cs。
- App/Views/SettingsWindow.HyperVDeletion.cs、HyperVManagement.cs、DesktopSessions.cs。

## 限制

未在本轮实际安装/重启Hyper-V、创建本地子会话、删除真实VM或在新Win11/不同GPU/混合DPI上验证。不承诺任意Windows系统均可用或排除内核/驱动蓝屏。没有旧删除收据的遗留磁盘不自动猜测清理。文件长度不等同稀疏文件实际物理占用；不会为了释放空间压缩/整理用户磁盘。

删除收据包含本机精确文件清单，仅保存在用户数据desktop-sessions/deletions，排除于普通备份和诊断导出。规则不引入任意可执行代码，系统身份校验和安全设置保持约束。
