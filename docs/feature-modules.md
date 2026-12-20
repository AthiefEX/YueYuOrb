# 月语功能模块

月语以单个 WPF 主程序发布。主程序提供悬浮球、轮盘、主题、通知、配置导入导出与设置导航。功能通过编译时注册接入。已有的 Broker、Agent、Client 和 MCP 继续按原有进程边界部署。

## 模块接入

- 在功能目录实现模块服务、界面和测试。使用已有 Core 接口、数据模型与 Windows 服务，避免让功能服务依赖 `AppRuntime`。
- 在 `src/FloatDesk.App/Modules/AppRuntime.Features.cs` 的 `RegisterFeatures` 中注册唯一 ID。模块按需提供窗口工厂、轮盘接入、快捷键、设置应用或生命周期回调。
- 设置使用 `SettingsWindow.AddFeaturePage` 接入一级导航，或使用现有设置分组。设置和配置文件继续使用原有数据模型。新增字段应有可读取旧配置的默认值。
- 应用退出时，模块注册的 `Stop` 回调按注册逆序执行。关闭功能窗口由窗口释放自身资源。仍需按顺序停止跨进程组件的组合逻辑放在对应功能代码内。
- 现有轮盘按钮与快捷键枚举继续作为公开的配置入口。新增按钮时复用模块的同一操作方法，旧枚举值应保持稳定。

## 现有功能的位置

| 功能 | 主要位置 |
| --- | --- |
| 桌面分身、自动任务 | `DesktopSessions/`、`AppRuntime.DesktopSessions.cs` |
| 翻译、截图 | `Translation/`、`Capture/`、`Coordination/AppRuntime.Capture.cs` |
| 浏览器、记事本 | `Browser/`、`Views/AiBrowserWindow.*`、`Views/NotesWindow.*` |
| AI 助手 | `Assistant/`、`AppRuntime.Assistant*.cs` |
| 网络加速 | `AppRuntime.Network.cs`、Windows 项目的 `Network/` |
| 诊断与修复 | `AppRuntime.Diagnostics.cs`、`AppRuntime.EnvironmentRepair.cs`、Windows 项目的 `Diagnostics/` |
| 音频、锁定英文、快捷键 | `Modules/AppRuntime.Audio.cs`、`Modules/AppRuntime.InputLock.cs`、`Modules/HotkeyModule.cs` |
| 亮度、资源占用 | `Brightness/`、`Views/OrbWindow.ResourceUsage.cs`、`Views/SettingsWindow.ResourceUsage.cs` |

设置窗口保留原有 XAML 布局和绑定。现有页面组装集中在 `Modules/SettingsWindow.FeaturePages.cs`，新模块可通过注册回调挂载自己的界面。

## 验证

模块测试覆盖自身逻辑。合并时验证注册冲突、轮盘与快捷键入口、设置显示、旧配置读取、重复开关后的资源释放，以及发布包中的独立进程和依赖。发布脚本保留自包含运行时，发布目录省略调试符号，Broker 保持单文件并启用压缩。

## 发布目录布局

主程序、Session Client 和 MCP 共用发布根目录中的同一套自包含运行时。Client 与 MCP 的原启动路径由 .NET apphost 保留，旧快捷方式和 MCP 配置无需迁移。合并时只接收字节相同的重复文件，发现同路径内容冲突会停止发布。

Agent 与 Broker 保持独立，Agent 采用压缩程序集。来宾和服务可分别复制自己的部署文件。普通 ZIP 直接解压，使用这套布局。只有安装程序会在 NTFS 上压缩本次安装写入的程序文件，其他文件系统照常安装。
