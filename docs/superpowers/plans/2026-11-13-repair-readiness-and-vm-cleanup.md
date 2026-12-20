# 诊断闭环与虚拟机完整删除实施计划

> 当前模型使用 executing-plans 连续实现、验证和自审，不自动提交或推送。

**Goal:** 让修复由统一事实驱动，保留重启与失败证据，并让产品虚拟机删除经过核对且真正回收专属文件。
**Architecture:** CompatibilityService 提供统一快照；Windows 层生成固定修复计划，Infrastructure 保存续检与执行记录。VM删除分为只读预览、确认后重新核验、注销和精确文件清理，保留失败收据。
**Tech Stack:** C#/.NET10/WPF、Windows PowerShell、JSON。
**Spec:** ../specs/2026-11-13-repair-readiness-and-vm-cleanup-design.md

## 约束

- 保留全部既有未提交工作；不修改真实VM/驱动/服务/网络作为测试。
- Win10 22H2/Win11 x64，配置schema1；日志不包含密钥、正文或来宾凭据。
- 关键未知不授权系统变更；白名单不伪造健康状态。
- 删除只使用精确路径，不递归删除公共目录或未知文件；测试只使用临时资源。

## Task 1：统一快照和修复计划

Files: CompatibilityService.cs、Diagnostics/RepairSnapshotCollector.cs、EnvironmentRepairPlan.cs、Views/SettingsWindow.DiagnosticsNavigation.cs / EnvironmentBatch.cs。
- [x] RED：缺失/未知/矛盾、当前快照复用、动作去重/依赖失败/独立继续/取消/重启。
- [x] 实现只读快照、固定动作计划、统一后验验证和逐项结果，接通设置修复入口。
- [x] GREEN：Windows/Infrastructure/UI聚焦测试及隔离WPF调用链。

## Task 2：重启续检与故障规则

Files: 新增Infrastructure/Diagnostics/RepairContinuationStore.cs、Windows/Diagnostics/FunctionFailureCatalog.cs；AppRuntime.EnvironmentRepair.cs、EnvironmentRepairPlan.cs、诊断UI和导出。
- [x] RED：重启前不重放、重启后复查、版本/范围变化、未知状态、损坏记录、错误分类。
- [x] 原子保存待复查动作；启动只读复查并提示继续。增加宿主/来宾/网络/GPU/本地会话的诊断说明和恢复入口。
- [x] GREEN：续检、故障规则及导出脱敏测试；记录实测边界。

## Task 3：虚拟机删除预览与精确清理

Files: 新增Windows/DesktopSessions/HyperVVmDeletion.cs；HyperVVirtualMachineManager.cs；SettingsWindow.HyperVManagement.cs；删除测试。
- [x] RED：现有注销后磁盘残留、检查点链、共享父盘、ISO和未知文件、路径链接、计划变化、删除失败及重试。
- [x] 使用Get-VMHardDiskDrive和Get-VMSnapshot收集磁盘，核对Get-VHD链及其他VM引用；预览与执行共享同一策略。
- [x] UI使用现有玻璃确认窗，显示实际预计文件大小和保留原因；精确清理并复查，记录收据和剩余文件。
- [x] GREEN：临时文件+模拟管理命令的真实PowerShell流程；不删除真实VM。

## Task 4：集成与复核

- [x] 核对正常启动实际功能阶段与控制台回退，补齐安全可实施的恢复入口；未知原因只归档。
- [x] 更新用户指南、兼容矩阵和实施证据，说明未能在本机实测的环境。
- [x] 当前模型自审全部本轮修改，修正Critical/Important问题，保留既有功能/配置。

## Task 5：完整验证与成品包

- [x] 完整Release测试及构建；记录原有超时/警告，不能虚报全通过。
- [x] 隔离UI探针；新artifact目录发布自包含便携包，验证ZIP载荷、版本、SHA256。
- [x] 报告实际交付与未验证范围，不自动安装系统组件、不推送GitHub。



## 决策与证据（2026-11-13）

- Ruling: 继续现有大量未提交工作的功能分支，不创建会遗漏既有修复的空白分支；本轮没有提交/推送或改动真实VM/服务。
- Ruling: 重启后自动做只读复查，需要新的系统变更仍由用户点击当前修复计划；不把旧授权或白名单当作环境已健康。
- Ruling: 只清理可证明属于本产品VM的精确文件；旧版没有收据的孤立目录不猜测删除。保留未知文件是明确的安全边界，不虚报已释放全部空间。
- 本轮观察到的RED：无关Hyper-V未知挡住浏览器、停止服务挡住自身恢复、磁盘按文件名排序导致先删父盘/子盘残留。均有对应GREEN。
- 原生删除测试使用真实临时文件和生产PowerShell执行器，但Hyper-V命令均被显式模拟；真实VM只读预览识别1盘+3状态文件，共41951552000字节。
- 深/浅色删除预览已渲染检查。完整测试初轮1791通过、1项旧PowerShell生成器超时；发布只排除此单项，最终结果以发布TRX为准。
- 跨机器/Win11/GPU组合/真正重启与本地子会话创建未在本轮完成，详见docs/repair-readiness-matrix.md，不宣称这些后端已在所有电脑验收。


## 最终交付证据

- 最终发布门禁：Core218、Infrastructure234、Windows501、UI839，合计1792通过；显式排除已在完整首轮复现的旧PowerShell文档生成器超时一项。没有修改或删除该测试。
- Release构建0错误，保留既有分析警告，不宣称0警告。
- 最终目录：D:\FloatDesk\artifacts\release-1.4.63-repair-cleanup-final。
- ZIP：YueYuOrb-1.4.63-win-x64-portable.zip，298318823字节，1432条目；App/Windows/Infrastructure DLL与发布目录哈希一致，Broker/Agent和验收矩阵均包含。
- ZIP SHA256：c11333734cb640d70e0ba4b866e8c0d02a207c1db3c28d32f2faa93c6f0c9e5b。
- EXE SHA256：a227c22d099296033ae50733dce84604176255ff6b3cae0974989dbde13886d2。
- 自审修正：检查点子盘优先且失败保留父盘；无关功能未知的范围隔离；已知停止服务可以先恢复；扫描失败拒绝旧快照；并发重复请求；MCP前置依赖；删除后主列表仍可访问残留清理。
- 未执行真实VM删除/系统重启/Win11新机验收，未自动提交或推送GitHub。
