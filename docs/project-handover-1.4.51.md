# 月语悬浮球 1.4.51 本地测试版交接

## 本次实现

1. 首次检测依赖；缺失时显示一次玻璃风格说明弹窗，选择后立即记录。后续启动不重复提示；检测全部通过时安静记录。
2. 后续只对用户主动打开网页、分身、OCR 或语音时出现的已识别环境错误提示，不因后台任务或自动启动浏览器失败反复弹窗。
3. 关于 → 环境修复支持手动检测、一键修复及分项修复。使用既有 Microsoft 安装器和受控系统动作，修复后重新检测；取消授权停止，需要重启时不自动重启。批量操作按启用的功能选择依赖，不开启闲置分身、助手或系统动画。
4. 常规及环境修复提供同步的“默认以管理员权限启动”开关，自动保存，默认关闭，下次启动生效。Windows runas/UAC 负责授权，取消则退出。保留 --startup，防止自动打开设置；不安装提权计划任务、不保存管理员密码。
5. 检查包含 WebView2、OCR/语音、RDP、随包组件、Broker、子会话、TermService、Hyper-V 管理组件、当前控制台条件。已安装／检测到不等于真实业务已验证；界面保留实际限制说明。

## 配置与代码

- SchemaVersion 仍为 1；General.RunAsAdministrator 默认为 false。
- 首次记录：当前用户数据目录 environment-check-v1.done，仅内容 1，不记录硬件身份、密钥或日志内容，不包含在便携包。
- AppRuntime.EnvironmentRepair.cs：首次／按需提示入口。
- Views/EnvironmentNoticeWindow.cs、SettingsWindow.EnvironmentBatch.cs：统一弹窗及修复流程。
- Windows/Diagnostics/EnvironmentRepairPlan.cs、WindowsEnvironmentHealth.cs：按功能选择、失败解释和只读检测。
- Bootstrap/AdministratorStartup.cs、App.xaml.cs：管理员启动；辅助命令与已有单实例／跨会话检查仍先执行。
- ViewModels/SettingsViewModel.cs 与 SettingsWindow.Administrator.cs：偏好合并与双开关持久化。

## 验证与限制

- 最终 1661/1661 测试通过；Release 0 错误、51 项既有警告。
- 真实 WPF 探针通过深浅色、修复按钮、复查、手动只读、首次记录、取消授权处理和管理员开关同步；使用隔离配置和模拟修复动作。
- 本机实际提权／安装、开机登录启动、Windows 11／精简系统没有自动验证。没有修改用户服务、证书、虚拟机或终止用户进程。不能保证任意 Windows、硬件或企业策略下全部功能可用。
- 本地分身物理控制台主会话限制不被提权绕过；这里只增加解释，不修改安全边界。
- 证据及实施记录：docs/superpowers/plans/2026-11-11-environment-onboarding.md。

## 最终文件

- EXE：D:\FloatDesk\artifacts\release-1.4.51\publish\win-x64\YueYuOrb.exe
- ZIP：D:\FloatDesk\artifacts\release-1.4.51\YueYuOrb-1.4.51-win-x64-portable.zip
- ZIP SHA256：8f7f788234ba5a9563a5891a3dd32637a3df79f2dae9535665fe409f543522d2
- 随包 Agent/Broker/Client/MCP 验证通过；各文件校验见同目录 SHA256SUMS.txt。

当前工作树仍包含历史未提交工作，本次没有提交或推送 GitHub。既有 Steam 服务保持原状；如新应用版本遇到后台服务身份不匹配，请使用原安装／修复入口。
