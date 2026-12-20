# 设置界面视觉系统（1.4.64 视觉层）

本轮只改视觉层：把深色、浅色、自定义图片三种显示模式收敛到同一套语义令牌和组件样式，不改变任何设置项、绑定和执行逻辑。

## 一、架构

沿用项目既有结构，没有引入新框架：

| 层 | 位置 | 职责 |
| --- | --- | --- |
| 令牌 | `Bootstrap/ThemeService.cs` 的 `Palette` | 每个语义键一对（Light, Dark）色值，`ApplyToResources` 写入 `Application.Resources` |
| 默认值 | `App.xaml` | 首次渲染与设计器使用；必须与 `Palette` 的 Light 列一致 |
| 强调色渐变 | `Resources/SettingsWindowResources.xaml` | 蓝阶在两种主题下相同，切换主题不改控件身份 |
| 组件样式 | `Resources/SettingsWindowResources.xaml` | 导航、卡片、按钮、开关、输入、滚动条 |
| 窗口骨架 | `Views/SettingsWindow.xaml` | 标题栏、主视觉、一级/二级导航、内容、底部操作条 |
| 图片模式 | `ThemeService.ApplyCustomBackground` | 读图算亮度，决定遮罩上限与卡片不透明度 |

所有控件仍通过 `{DynamicResource ...}` 取值，主题切换是替换资源对象，不是重建窗口。

## 二、颜色令牌

深色为深海军蓝，浅色为极浅蓝白，两者是同一色相的明度两端。

| 键 | 浅色 | 深色 | 用途 |
| --- | --- | --- | --- |
| `SettingsWindowBackgroundBrush` / `SettingsShellBrush` | `#F5F9FF` / `#F7FBFF` | `#07182D` | 窗口底 |
| `SettingsCardBrush` | `#FFFFFF` | `#F20D2340` | 卡片 |
| `SettingsCardSubtleBrush` | `#F5FAFF` | `#F20A1E38` | 卡内嵌块、底栏 |
| `SettingsFieldBrush` | `#FFFFFF` | `#F2142D4C` | 输入框、下拉、列表 |
| `SettingsHeroBrush` | `#E9F3FF` | `#0A2342` | 顶部主视觉带 |
| `ToolWindowTitleBarBrush` | `#EAF2FF` | `#0A2342` | 标题栏（与主视觉同色，避免分段） |
| `SettingsInkBrush` | `#102440` | `#F1F7FF` | 正文/标题 |
| `SettingsMutedBrush` | `#546D8F` | `#AFC5DF` | 说明文字 |
| `SettingsAccentBrush` | `#168FFF` | `#3B9EFF` | 强调文字、图标、焦点 |
| `SettingsLineBrush` | `#1F2B5B8C` | `#3D5C8FBD` | 分隔线与卡片描边 |
| `SettingsNavBarBrush` | `#D9FBFDFF` | `#D90B1F3A` | 导航玻璃条 |
| `SettingsSwitchOffBrush` | `#C2CEDD` | `#3C5675` | 开关关闭轨道 |

`Menu*`、`ToolWindow*`、`SettingsGrid*`、`SettingsSliderGroove*` 同步换成同一色族，避免弹窗、浏览器、笔记窗口与设置页色温不一致。

## 三、新增的强调色令牌

| 键 | 值 | 用途 |
| --- | --- | --- |
| `SettingsNavSelectedBrush` | `#4FB0FF → #168FFF → #0A6FE4` | 选中导航、开关开启轨道 |
| `SettingsNavSelectedHoverBrush` | `#67BBFF → #2299FF → #0D79EE` | 选中项悬停 |
| `SettingsPrimaryButtonBrush` | `#45A8FF → #168FFF → #0B72E6` | 主按钮 |
| `SettingsPrimaryButtonHoverBrush` | `#5FB9FF → #2A9BFF → #1180F0` | 主按钮悬停 |
| `SettingsPrimaryButtonPressedBrush` | `#1284E8 → #0A63C8` | 主按钮按下 |
| `SettingsIconTileBrush` | `#33168FFF → #0F168FFF` | 区块图标底（半透明，两主题通用） |
| `NavigationSelectionGlow` | 蓝 `#1E86E8`，blur 16，opacity .55 | 选中导航外发光 |
| `PrimaryAccentShadow` | 蓝 `#0B63C8`，blur 16，depth 3，opacity .42 | 主按钮投影 |

发光不画在承载文字的容器上：导航项用一层独立的空 `Border` 做发光板，否则 `Effect` 会把文字栅格化到 96dpi，字形发虚。

## 四、组件规范

| 组件 | 规范 |
| --- | --- |
| 一级导航项 | 高 42，圆角 11，最小宽 96，内边距 12,9；选中为蓝阶渐变 + 白字 + 外发光；悬停为半透明蓝 |
| 二级导航 | 复用同一 `TabControl` 样式，玻璃条圆角 18、内边距 9,6 |
| 卡片 | 圆角 14，内边距 20,18，1px 冷蓝描边；内嵌块圆角 12 |
| 图标砖 | 40×40，圆角 11，半透明蓝渐变 + 描边 |
| 主按钮 | 高 40，圆角 10，蓝阶渐变 + 投影；悬停更亮，按下变深 |
| 次按钮 | 高 38，圆角 10，卡片底色 + 低对比描边，悬停转强调描边 |
| 开关 | 46×26 轨道，开启用同一蓝阶渐变，滑块为白色玻璃珠；关闭轨道在深色为 `#3C5675`，两主题都能看出边界 |
| 输入框 | 高 38，圆角 9，聚焦描边转强调色 |
| 滚动条 | 宽 10，滑块圆角 4，拖动时转强调色 |
| 页面 | 统一 `ScrollViewer` 内边距与卡片间距；代码构建的页面补上与其他页一致的卡片容器 |

`SettingsWindowResources.xaml` 新增一条隐式 `ScrollViewer` 样式，把 `TextElement.Foreground` 锚定到 `SettingsInkBrush`。原因：选中导航项会把自身 `Foreground` 设成白色，而 `TabItem` 是页面内容的逻辑父级，页面里没有显式前景色的文本会继承成白色——浅色主题下会出现白底白字。锚定在页面根部的 `ScrollViewer` 上后，标题始终是正文色，导航胶囊仍保持白字。

## 五、自定义图片模式

背景图片仍按原方式铺满窗口（`DrawingBrush` + `Stretch.UniformToFill`），新增两处自适应：

1. **遮罩上限**：先按 48px 缩略图算平均亮度 `L`（0=黑，1=白），文字色由主题决定，因此图片的不透明度受对比度约束：
   - 深色主题：`上限 = 0.92 - 0.57 × L`（亮图压到 0.35，暗图放到 0.92）
   - 浅色主题：`上限 = 0.35 + 0.57 × L`
   - 实际取值 `min(用户设定, 上限)`：用户调低永远生效，调高会被可读性封顶。
2. **卡片不透明度**：`190 + 42 × 风险`，风险 = 深色取 `L`、浅色取 `1-L`，落在 190–232 之间；复杂亮图下的内容面板更实。

不改变文字颜色，因此对比度仍由调色板负责，图片只影响"透过多少"。

## 六、改动文件

- `src/FloatDesk.App/Bootstrap/ThemeService.cs`：调色板重排；`ApplyCustomBackground` 增加亮度采样与自适应遮罩；新增 `AverageLuminance`。
- `src/FloatDesk.App/App.xaml`：默认令牌与浅色调色板对齐。
- `src/FloatDesk.App/Resources/SettingsWindowResources.xaml`：新增强调色渐变/发光资源；重写导航项与主按钮模板；卡片、图标砖、开关、页面滚动容器样式更新。
- `src/FloatDesk.App/Views/SettingsWindow.xaml`：主视觉重做（径向光晕 + 山脊 + 底部溶解遮罩），导航条圆角与间距。
- `src/FloatDesk.App/Views/SettingsWindow.Automation.cs`：代码构建的页面补上统一卡片容器。
- `tools/SettingsWindowProbe/Program.VisualCapture.cs`（新增）、`Program.cs`：`--settings-visual` 采集模式，三主题 + 全部顶级页面截图。

## 七、验证

- 构建：`dotnet build FloatDesk.sln -c Release` 0 错误。
- 截图（真实 WPF 窗口，`artifacts/settings-visual/`）：`settings-Dark.png`、`settings-Light.png`、`settings-general-Dark.png`、`settings-general-Light.png`、`settings-custom-image.png`（暗图）、`settings-custom-image-bright.png`（亮图）、`settings-tab-00..07.png`（全部一级页面）。
- 采集命令：`SettingsWindowProbe.exe --settings-visual`，使用临时配置目录与临时图片，不触碰用户数据。

## 八、已知问题与未完成

1. 「关于」页缺少顶部的应用徽章/版本卡片，首次打开即如此，与本轮视觉改动无关（`ConsolidateDiagnosticsNavigation` 重组时该 section 未进入描述页），待单独修。
2. 「桌面分身」页自身带二级导航，被页面级卡片再包一层，视觉上比其他页多一层边框；后续可让 `AddCategory` 在内容自带 `TabControl` 时跳过包裹。
3. 代码构建的页面没有区块图标砖（XAML 页面有），标题层级仍靠字号区分；如需完全一致，需要给每个分类补图标映射。
4. 导航项切换用即时状态，没有做背景色渐变过渡：WPF 对渐变画刷做颜色动画需要逐 stop 动画，收益低于复杂度，仍保留开关滑块的 160ms 动效。
5. 图片模式的亮图场景是"保可读性"而非"保画面"，亮图会被压到 35% 左右、整体偏灰；这是刻意的取舍。
6. 未在 125%/150% 缩放、多屏混合 DPI 下逐页复核；本轮截图均为 100%。
