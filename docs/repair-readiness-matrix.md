# 诊断、修复与清理验收矩阵（1.4.63）

本表区分已实现的判断、自动化/隔离验证和真实硬件证据。不得据此承诺任意Windows或驱动环境零故障。

| 场景 | 当前处理 | 本轮证据 | 尚待验证 |
| --- | --- | --- | --- |
| 同一次扫描产生两个不同环境判断 | CompatibilityService附带统一Environment事实，统一动作计划及正向后验条件 | 规则/计划测试与真实WPF探针 | 大规模跨机器观察 |
| 无关Hyper-V查询未知阻断浏览器 | 按功能范围隔离门禁，未知不当作缺失 | RED→GREEN范围回归 | 精简/企业策略系统 |
| 本地Broker/Agent版本不匹配 | 有版本/载荷证据才安装产品服务，保留会话身份校验 | 既有本地诊断测试及新规则测试 | 本轮未创建真实子会话 |
| 环境通过但实际分身打不开 | 单独的实际连接验证入口，保留正常链路返回码/阶段 | 生产Host模拟后端测试、UI连接入口编译 | 新Win10/Win11真实握手矩阵 |
| 组件要求重启 | 保存待验证动作，启动后只读复查；不重放系统变更 | 持久化/重启标识/版本变化/损坏记录测试 | 本轮未重启主机或启用组件 |
| 来宾未配对/凭据或网络失败 | 分阶段说明及正常控制台入口，不以宿主重装代替来宾修复 | 故障目录测试、正常控制台保留 | 外部来宾系统/网络验证 |
| VM配置目录比系统盘深一层 | 用产品专属目录约定确定边界，Get-VMHardDiskDrive读取挂载盘 | 本机真实只读预览：1盘+3配置/状态文件，共41951552000字节 | 未删除真实VM |
| 检查点与父盘 | 子盘先删，子盘失败则保留父盘；共享或外部父盘保留 | 临时文件+模拟Hyper-V命令，经生产PowerShell执行器运行 | 各版本Hyper-V实际检查点删除 |
| VM删除中断/文件占用 | 先保存收据，逐项清理与复查，显式重试；变化文件保留 | 临时文件真实占用/释放重试测试 | 杀毒/备份占用的实机情况 |
| 长管理脚本传递 | 大脚本使用临时文件；写完重新以只读锁打开并校验内容，执行完清理 | 生产执行器原生测试、本机真实只读预览 | 受企业脚本策略限制的环境 |
| GPU共享/驱动/反作弊 | 保留明确限制及恢复入口，不改驱动/停反作弊或伪造保存成功 | 本轮仅复用既有策略并补充诊断说明 | GPU厂商/驱动组合、Win11、混合DPI |

自动动作固定为WebView2、产品Broker、TermService、子会话开关、Hyper-V组件和管理服务。规则不能下载或引入任意命令。Windows家庭版、固件未开放虚拟化、外层未开放嵌套虚拟化和缺失/损坏的系统源等情况可能需要用户或系统管理员处理。

来源：
- https://learn.microsoft.com/en-us/powershell/module/hyper-v/remove-vm
- https://learn.microsoft.com/en-us/windows-server/virtualization/hyper-v/get-started/install-hyper-v
- https://learn.microsoft.com/en-us/windows/win32/termserv/child-sessions
- https://learn.microsoft.com/en-us/windows-server/virtualization/hyper-v/manage/manage-windows-virtual-machines-with-powershell-direct

日志/本地删除收据分别存储，导出诊断包不携带磁盘路径清单、磁盘内容或来宾凭据。源文档、规则与测试代码随源码提供；便携包包含用户指南。
