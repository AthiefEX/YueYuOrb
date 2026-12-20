# 月语悬浮球前端交接

**交接日期** 2026-11-27 · **本地发布基线** 1.4.81（Windows x64）

这份文档交给 Gemini，用于评审现有前端并确定下一轮修改方案。请结合现行源码和用户提供的截图，先明确目标界面、影响范围和验收条件，再给出修改建议。项目兼有原生 WPF 界面与内嵌网页界面，方案需要指出每处改动属于哪一层。

## 运行与版本基线

- 项目中文名是「月语悬浮球」，仓库名为 FloatDesk，发布程序为 YueYuOrb。仓库根目录在本机为 `D:/FloatDesk`，下文代码路径均相对仓库根目录。
- 当前分支为 `feat/settings-visual-redesign`，交接时 Git HEAD 为 `1af2453`。当前工作区含已有的未提交和未跟踪改动，**HEAD 单独检出的内容早于 1.4.81**。评审应使用当前工作区源码。此前导出的 1.4.79 源码包也早于最新亮度面板修复。
- 可运行基线位于 `artifacts/release-1.4.81-brightness/publish/win-x64/YueYuOrb.exe`，便携包为同一发布目录下的 `YueYuOrb-1.4.81-win-x64-portable.zip`。
- 1.4.81 针对轮盘打开亮度面板时在默认位置闪现的问题做了修复。窗口先定位，再显示，亮度读数随后加载。专项回归用例在修复前失败、修复后通过（1/1）。本次发布未做全量审查、全量测试、混合 DPI 视觉验收或 AI 服务联调。

## 前端分层

| 界面 | 技术与入口 |
| --- | --- |
| 悬浮球、轮盘与设置 | C#、.NET 10、WPF/XAML。主程序 `src/FloatDesk.App/FloatDesk.App.csproj`，设置页由 XAML、C# 局部类及 MVVM 绑定共同组成。 |
| 亮度、音频、记事本和分身窗口 | 原生 WPF 窗口。共用资源和部分窗口交互实现，功能生命周期由各模块管理。 |
| 悬浮浏览器 | WPF 窗口内嵌 WebView2，入口为 `src/FloatDesk.App/Views/AiBrowserWindow.xaml` 及同名局部类。 |
| AI 助手聊天 | React 18、TypeScript、Zustand、CSS Modules。前端位于 `src/FloatDesk.Assistant.Web`，由 WebView2 CompositionControl 托管。C# 负责模型接口、工具审批和系统操作。 |
| 功能挂载 | `src/FloatDesk.App/Modules/AppRuntime.Features.cs` 注册功能及轮盘、快捷键、设置应用等入口，`src/FloatDesk.App/Modules/SettingsWindow.FeaturePages.cs` 负责设置页接入。 |

设置页和 AI 聊天页面分别使用 XAML 和 React，日常的样式修改可分别落在资源字典与 CSS。悬浮球、轮盘、快捷键及动作处理已有各自入口，可以逐个界面调整。

## 主题与视觉风格

在「设置 → 常规 → 启动与外观」里，有两项独立设置：

- **应用主题**决定明暗，提供跟随系统、浅色、深色，对应 `General.Theme`。
- **界面视觉风格**决定组件外观，提供「云月柔雾玻璃（默认）」与「终末地工业（和谐版）」，对应 `General.UiStyle`。两种风格各有浅色和深色组合。

WPF 的主题实现集中在 `src/FloatDesk.App/Bootstrap/ThemeService.cs`。该文件持有两套调色板、终末地纹理和高对比度处理，将语义画刷写入应用资源。`src/FloatDesk.App/App.xaml` 提供默认资源，`src/FloatDesk.App/Resources/SettingsWindowResources.xaml` 提供导航、输入框、按钮、弹窗与设置卡片等模板。主题应用还会处理自定义背景及对比度。新增样式应检查运行时的 `DynamicResource`、默认资源与高对比度状态，确保切换后已打开的窗口得到正确更新。

AI 助手由 `src/FloatDesk.App/Views/AssistantWindow.Web.cs` 把有效明暗主题、视觉风格和调色板传给网页。`src/FloatDesk.Assistant.Web/src/services/settings.ts` 接收配色，`src/FloatDesk.Assistant.Web/src/app/theme.css` 通过 `--yueyu-*` 变量映射到聊天组件语义令牌。助手标题栏文字已隐藏，标题栏和正文共用外壳底色。更改聊天风格时，同时检查正文、侧栏、输入区、悬浮菜单和前端收到的实时主题状态。

## 文件索引

| 要改的部分 | 优先阅读 |
| --- | --- |
| 设置布局、导航、主题入口 | `src/FloatDesk.App/Views/SettingsWindow.xaml`、`src/FloatDesk.App/Views/SettingsWindow.xaml.cs`、`src/FloatDesk.App/Resources/SettingsWindowResources.xaml` |
| 轮盘外观、条目和动画 | `src/FloatDesk.App/Views/QuickPanelWindow.xaml`、`src/FloatDesk.App/Views/QuickPanelWindow.xaml.cs`、`src/FloatDesk.App/Views/QuickPanelWindow.WheelMotion.cs`、`src/FloatDesk.App/Views/WheelIconDisc.cs` |
| 原生窗口外壳 | `src/FloatDesk.App/Views/GlassWindowFrame.cs` |
| 亮度浮窗定位与首帧 | `src/FloatDesk.App/Views/BrightnessControlWindow.cs`、`src/FloatDesk.App/Views/PopupWindowInteraction.cs`、`src/FloatDesk.App/Brightness/AppRuntime.Brightness.cs` |
| AI 助手主界面和布局 | `src/FloatDesk.Assistant.Web/src/app/App.tsx`、`src/FloatDesk.Assistant.Web/src/components/sider/Sider.tsx`、`src/FloatDesk.Assistant.Web/src/components/chatInput/ChatInput.tsx` |
| AI 助手宿主联动 | `src/FloatDesk.App/Views/AssistantWindow.Web.cs`、`src/FloatDesk.Assistant.Web/src/services/desktop.ts`、`src/FloatDesk.App/AppRuntime.Assistant.cs` |

## 前端改动需要保留的行为

- **设置页**保留已有绑定、配置默认值和自动化名称。用户应仍能从原位置找到设置，主题变化应反映到已打开的界面。
- **轮盘与原生浮窗**保留命中测试、点击外部关闭、跨显示器工作区限制及位置恢复。亮度面板在后台读取数据时也应从正确位置显示，避免把首次定位放到异步读取之后。
- **AI 助手**保留输入、拖放附件、智能搜索及模型配置，网页只接收界面所需状态。模型密钥继续由 Windows DPAPI 保护，系统操作继续使用 C# 权限确认。
- **视觉覆盖**至少考虑两种风格的浅色和深色组合、自定义背景、高对比度和缩放。对于半透明窗、文字阴影和动画，区分外观要求与窗口命中、可读性和焦点要求。

## 给 Gemini 的方案评审任务

请根据截图、实际文件和上述边界给出**可实施的前端修改方案**：

1. 指出受影响的窗口、控件和状态，并写明哪些结论来自源码、哪些属于待确认的视觉建议。截图如未随文档提供，请列出需要补充的界面和主题状态。
2. 给出一套首选方案。若两种实现有实质取舍，可列一个备选，并说明 XAML 模板、WPF 资源、宿主消息或 React CSS 各需修改什么。
3. 列出建议修改的文件、共享资源的影响范围、执行顺序，以及每步对应的验收条件。针对用户指出的目标界面安排局部验证，注明额外的高 DPI 和多屏验证需求。
4. 输出适合继续交给实现者的清单。方案阶段以设计、交互和可维护性为主，涉及功能变更时单列说明。

Gemini 若只能读取上传的文件，需要随本交接文档提供目标界面截图，以及文件索引中对应的当前源码。文中的本机路径用于定位文件。

## 构建与验证入口

- `global.json` 固定 .NET SDK `10.0.400` 并允许同版本补丁。AI 前端使用 Node.js、pnpm 和 Rspack，依赖由 `src/FloatDesk.Assistant.Web/pnpm-lock.yaml` 锁定。
- `scripts/publish.ps1` 构建前端和 Windows 自包含便携包，`-SkipTests` 可在用户要求下跳过测试。发布时使用一个新的产物目录。
- WPF 相关测试在 `tests/FloatDesk.Ui.Tests`。按改动范围选择 `EndfieldDualThemeTests`、`ThemeResourceTests`、`SettingsWindowVisualTests`、`WheelAppearanceTests` 或 `BrightnessControlWindowTests` 中的对应项。1.4.81 实际验证的用例为 `OpeningRestoresPlacementBeforeRevealingWhileBrightnessReadIsPending`。
- `docs/settings-visual-system.md` 记录较早的玻璃风格设计背景。评审当前终末地皮肤时以源码中的令牌、组件模板和实际截图为准。
