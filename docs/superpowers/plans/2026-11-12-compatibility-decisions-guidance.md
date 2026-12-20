# 兼容性风险决定与诊断依据实施计划

## 目标

在“诊断与修复”展示全部需确认项，允许用户对当前证据整体确认或跳过，继续可安全执行的修复。补充有限、可追溯的诊断知识；不把确认等同于系统安全，也不凭设备错误码自动安装驱动。

## 范围与规则

1. 将确认状态从临时字符串扩展为当前设置会话内的 `Pending/Confirmed/Skipped`。指纹只含需确认项的代码、证据及建议；重新扫描证据变更后失效。确认允许继续现有安装风险流程；跳过仅允许继续无关的修复，不授权安装 Hyper-V。阻塞项、近期 BugCheck、关键未知不能被跳过。
2. “诊断与修复”显示“全部确认”和“全部跳过”按钮、当前决定及详细说明。未做决定时，现有安装确认对话框仍可使用。
3. 增加内置、带版本和微软官方出处的诊断说明表，涵盖 Hyper-V 前提、待重启、管理工具/服务、设备管理器 10/12/14/28/31/43、系统事件 41/1001、检测失败。每条展示可观测事实、可能影响、处理动作和风险级别；无法确认因果关系时明确写明。原有修复动作白名单不扩大。
4. 先写失败测试，验证指纹变更、确认/跳过语义、严重门禁、说明表。运行聚焦和完整 Release 测试、真实设置窗口探针、构建；生成新目录便携包并记录警告和未手测范围。
5. 扩展为本机持久白名单：仅可确认有稳定设备或服务身份的提醒，保留原始报告；二级菜单勾选移除并保存后关闭。白名单只记录设备哈希、标题和简短证据，不隐藏崩溃、检测未知或安装阻断项。

## 主要文件

- `src/FloatDesk.Windows/Diagnostics/CompatibilityRiskDecision.cs`：当前扫描的会话决定。
- `src/FloatDesk.Windows/Diagnostics/CompatibilityGuidanceCatalog.cs`：固定、可追溯的说明表。
- `src/FloatDesk.Windows/Diagnostics/CompatibilityPolicy.cs`：为结果挂载说明。
- `src/FloatDesk.App/Views/SettingsWindow.Compatibility.cs`：按钮、状态及安装入口。
- `src/FloatDesk.App/Views/SettingsWindow.*.cs`：移除会使当前有效决定无条件失效的重置。
- `tests/FloatDesk.Windows.Tests/*` 与 `tests/FloatDesk.Ui.Tests/*`：回归验证。
- `docs/user-guide.md`：规则边界和官方来源。

## 风险边界

跳过不修改检测证据、不关闭反作弊、不卸载驱动、不清除系统事件。未知状态仍是未知；异常重启记录不是 Hyper-V 致因证明。不会将静态规则数量说成完整故障数据库。

## 实施与验证记录（2026-11-12）

- 已实现当前扫描的全部确认／跳过决定；证据变化后失效。跳过不能授权虚拟机安装；崩溃及关键未知仍保留批量修复门禁。
- 已实现可编辑的本机白名单。用户随后要求所有需确认项（包括崩溃、异常重启、检测不完整）均可入列；新系统事件以时间、编号及停止代码参与匹配，设备使用实例哈希。原始诊断和导出仍保留记录。删除后保存，二级菜单关闭并重新展示该项。
- 已扩充设备管理器 10/12/14/28/31/43、Hyper-V 安装及宿主状态、事件 41/1001 的解释和出处；这些是说明规则，未扩大自动修改动作白名单。
- 先观察到新测试因缺少决定/说明/白名单类型而失败；实施后聚焦测试及真实 WPF `--compatibility-ui` 探针通过，探针记录 `riskConfirmAndSkip=PASS`。
- 完整测试首次运行：一项旧的 `DocumentedGeneratorProducesImportableTaskWithValidUnicodeHash` 等待 Windows PowerShell 5.1 进程超过 20 秒而失败；单测独立重跑也失败，临时输入的直接脚本运行超过 60 秒未退出。没有把它归为本次功能回归，也没有宣称整套全过。
- 显式排除上述测试后，Core 218、Infrastructure 232、Windows 478、UI 838，共 **1766/1766** 通过。1.4.60 打包脚本使用显式 `-TestFilter`；默认不传时仍运行全部测试。Release 构建 0 错误、51 条来自既有其他文件的分析警告。
- 测试包：`D:\FloatDesk\artifacts\release-1.4.60-compatibility\YueYuOrb-1.4.60-win-x64-portable.zip`；SHA256 `bcc792aa5d4fa4bf07dcbabd47b890f80f058cbeb6d7bbd7d90ef6663ac69a6c`。程序位于同目录 `publish\win-x64\YueYuOrb.exe`。
- 未在截图对应电脑验证白名单、真实驱动状态及 Hyper-V 安装；未验证 Windows 11。不会从静态说明推断硬件安全或蓝屏因果。

### 后续修正

初版仅允许设备/服务提醒入列，导致用户确认崩溃后统一修复仍由原始计数阻断。现在批量修复、单项修复和其重新扫描均读取当前会话确认或白名单；未确认时保持原门禁。未知证据不会因此授权任何安装动作，硬性安装阻断仍生效。1.4.60 测试包不含此修正；新包需要重新构建验证。

- 先写回归：近期 BugCheck、异常重启和检测不完整均可确认；同样数量但时间不同的新事件重新出现；白名单确认后已知修复可继续，未知证据仍无修复动作。初次运行因缺少带确认回调的修复规则接口而失败，实施后聚焦 26 项通过。
- 真实 WPF `--compatibility-ui` 探针通过。发布脚本明确排除本机独立复现的 Windows PowerShell 5.1 示例进程超时测试；其余 Core 218、Infrastructure 232、Windows 480、UI 838，共 **1768/1768** 通过。Release 构建 0 错误，仍有既有分析警告；未声称完整无排除测试通过。
- 新包：`D:\FloatDesk\artifacts\release-1.4.61-compatibility\YueYuOrb-1.4.61-win-x64-portable.zip`；SHA256 `8429b95909ae0bcc083eee98c6b262a31c7e422b92d4c830512dab0b64586756`。程序 `publish\win-x64\YueYuOrb.exe`，版本 `1.4.61`。
- 没有在用户报告崩溃的电脑上安装或执行 Hyper-V 修复；白名单是用户对证据的决定，不是硬件兼容性证明。
