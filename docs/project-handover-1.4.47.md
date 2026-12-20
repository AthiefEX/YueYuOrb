# 月语 1.4.47 交接文档

日期 2026-11-10。仓库 `D:/FloatDesk`，分支 `feat/settings-visual-redesign`，HEAD `1af2453`（v1.4.41 发布提交）。
**工作区有 114 项未提交改动，必须原样保留，不要 `git reset`、不要 `git add -A`、不要提交或推送。**
本版未安装服务、未改注册表、未改动用户正在运行的实例。

---

## 1. 这一版交付了什么

发布产物：`artifacts/release-1.4.47/`

| 文件 | 大小 | SHA256 |
|---|---|---|
| `YueYuOrb-1.4.47-win-x64-portable.zip` | 283.8 MB | `83bc709e3c0b0d06ccb61dc51c27fc9a2f7402c41cce777b814eb5356b30f923` |
| `YueYuOrb-1.4.47-session-agent-win-x64.zip` | 66.7 MB | `41f1ce64a3358e0269224deb068da0c3ba82906d144bcc7cf6df552f738b83d3` |
| `publish/win-x64/YueYuOrb.exe` | 0.16 MB | `223afed9b3b52f6f0c2164661a14a73cbd89fc153736feacb2cc3e31440453f6` |

exe 版本 `1.4.47.0`。便携包自带运行时（含 `coreclr.dll`/`hostfxr.dll`），无需安装 .NET；清单为 `asInvoker`，不需要管理员。系统要求 Windows 10 2004（19041）以上 / Windows 11 x64。

程序数据不在程序目录，在 `%LocalAppData%\FloatDesk`（`assets`、`launcher-icons`、`data\notes.db`、`WebView2`、`logs`）。"便携"只表示免安装。

### 用户可见的变化（1.4.47）

1. **轮盘展开后整条带子都能吃滚轮**：从悬浮球边缘到抽屉远边，包括行与行之间的缝隙、图标与名称胶囊之间的缝、胶囊右侧空白。
2. **轮盘行整行可点**：点图标本身、图标旁的缝、行的边缘都能启动应用或内置功能；此前只有名称胶囊那一小块能点。

### 根因（这是本版最重要的一条知识）

主面板是 `AllowsTransparency` 的**逐像素 alpha 分层窗口**。Windows 对这类窗口的命中测试按合成后的**像素 alpha** 判定：alpha 为 0 的区域，系统认为窗口不存在，`WM_MOUSEWHEEL` 与鼠标键都被交给下面的窗口（桌面）。WPF 的 `InputHitTest`、在进程内 `RaiseEvent` 全部**看不见**这个问题——1.4.46 就是这样"验证通过"却仍然失效。

两处具体缺陷：

- `WheelInputBand`（1.4.46 新增）用 `Background="Transparent"`：不画任何像素，等于没占位。现改为 `Background="#01000000"`（1/255 alpha，肉眼不可见、系统可见）。
- 行按钮模板根是**没有背景的 `Grid`**，而 `WheelIconDisc` 自身 `IsHitTestVisible="false"`：点图标中心命中的是 `ScrollViewer`。现在模板根 `Background="{TemplateBinding Background}"`，整行 196×48 都是命中区。

### 实测（真实光标 + 真实滚轮/点击，同一探针同一几何，只回退上述两处）

| | 改前 | 改后 |
|---|---|---|
| 18 个滚轮采样点里生效的 | 3 | **11** |
| 4 个真实点击点里生效的 | 1 | **4** |
| 带子区域像素 | 全透明 | 15334 可命中 / 1430 alpha=0 |

余下 7 个滚轮死点：6 个在球体内部（**刻意**留给球体，否则点球关不掉轮盘）、1 个在轮盘外。那 1430 个透明像素就是抽屉最左 34 DIP、压在球上的那一条。

### 1.4.47 改动的文件

- `src/FloatDesk.App/Views/QuickPanelWindow.xaml`：输入带 `#01000000`；行模板根绑定 `Background`。
- `src/FloatDesk.App/Views/QuickPanelWindow.xaml.cs`：`ArrangeWheelInputBand` 改走 `WheelMetrics.InputBand`。
- `src/FloatDesk.App/Views/WheelAppearance.cs`：新增纯函数 `WheelMetrics.InputBand(anchorX, orbHalfWidth, opensLeft, drawerLeft)`（左开镜像、球再大也不压球）。
- `tests/FloatDesk.Ui.Tests/QuickPanelWindowLayoutTests.cs`：改写 `WheelBandRunsFromTheSphereRimToTheCapsules`；新增 `TheWholeWheelBandIsPaintedSoTheOsCanDeliverInput`、`EveryPointOfARowBelongsToTheRow`。
- `tools/SettingsWindowProbe/Program.WheelRealInput.cs`：新增 `--wheel-real-input` 真输入探针。

两条新测试都做过**反向验证**（撤掉修复即变红）：`2749 pixels of the wheel band are fully transparent` / `112 points on a row do not reach the row's button`。

### 验证

- 测试：**1607 全通过**（218 Core / 212 Infrastructure / 375 Windows / 802 UI），0 失败。
- 性能未回退：滚动 median 7.1–7.2 ms、最后一格后静置 45 ms；展开 median 7.4–7.5 ms、每次展开 1.0 次布局。带子只是多画一个 alpha=1 的矩形。
- 外观：74 张实拍（`artifacts/wheel-look-1.4.47/`），1/255 的黑在深/浅壁纸下均无可见边界。
- 报告：`artifacts/wheel-look-1.4.47/report-1.4.47.md`；原始数据 `input/`（改前改后两张表）与 `perf/`。

---

## 2. 工作区里还有一批**未打包**的改动（1.4.48 候选，尚未发布）

这部分不在上面那个包里，但它就在工作区里，接手时不要误判为"已经交付"。用户是在 1.4.47 交付后报了一个别人的机器上的错误，我修到一半被要求先写交接文档：

报错现场：`环境启动失败：桌面分区 1（桌面环境启动失败：Child session existence query failed.）`

已改（未打包、未提交）：

- `src/FloatDesk.Windows/DesktopSessions/ChildSessionNative.cs`：探测函数不再抛异常；`IChildSessionNative` 加 `LastChildSessionQueryError`；`WTSConnectState` 提为具名常量。
- 新增 `src/FloatDesk.Windows/DesktopSessions/ChildSessionQueryFailure.cs`：错误码分类（"会话不在" vs "查询被拒"）+ 三条中文可操作文案。
- `src/FloatDesk.App/DesktopSessions/RdpChildSessionLauncher.cs`：启动前核验被拒时给明确原因；等待循环容忍瞬时失败、连续失败 3 秒后报可操作错误；等待超时不再抛 `A task was canceled.` 而给中文提示。
- 新增 `src/FloatDesk.App/DesktopSessions/DesktopSessionErrorText.cs`：把 `ChildSessionsDisabled` 等错误码翻成中文；`ChildSessionBackend.cs`、`DesktopSessionRuntime.cs` 改用它，另外汉化两处内部拒绝文案。
- `src/FloatDesk.App/DesktopSessions/DesktopSessionDiagnostics.cs` + `Views/SettingsWindow.DesktopSessions.cs`：诊断页新增 **`Windows 子会话`** 一行（不支持 / 需启用 / 已启用 / 查询被拒绝 / 无法读取，附 Win32 说明）。
- `src/FloatDesk.App/DesktopSessions/DesktopSessionApplicationService.cs` + `AppRuntime.cs`：环境启动失败写日志 `desktop-session.start.failed`；logger 抛异常不影响动作。
- `src/FloatDesk.SessionAgent/Program.cs`：新增 `--child-state`，一行行打印支持/启用/子会话号/错误码，便于让对方把结果贴回来。
- 测试：新增 `ChildSessionQueryFailureTests`（12）、`DesktopSessionErrorTextTests`（7），`DesktopSessionDiagnosticsTests` +4，`DesktopSessionApplicationServiceTests` +2。
- 探针：新增 `--desktop-sessions-ui`（截诊断页并导出全部状态行）。
- `QuickPanelWindow.xaml.cs`：新增 `_autoHideOnDeactivate`（见第 5 节"测试与运行中的实例互抢激活"）。

状态：Debug 全量曾到 **218/212/387/815**；写这份文档时最后一次全量仍有个别窗口级用例因**用户在运行的月语实例抢激活**而红，尚未做最终确认。**这部分没有打包，不要当成已交付。**

---

## 3. 构建、测试、打包

```powershell
# 构建
dotnet build FloatDesk.sln -c Release -p:NuGetAudit=false

# 全量测试（218 + 212 + 387 + 815 条量级，约 1 分钟）
dotnet test FloatDesk.sln -c Release --no-build -p:NuGetAudit=false

# 单条
dotnet test tests/FloatDesk.Ui.Tests/FloatDesk.Ui.Tests.csproj -c Debug --no-build --filter "FullyQualifiedName~关键字"

# 打包（ArtifactRoot 必须用**全新**目录，指向已存在目录会被安全策略拦）
.\scripts\publish.ps1 -Version 1.4.48 -ArtifactRoot artifacts/release-1.4.48
```

打包脚本会自己跑全量测试、写 `SHA256SUMS.txt`、产出 portable 与 session-agent 两个 zip，并校验会话助手载荷。打包后校验：

```powershell
(Get-Item .\artifacts\release-1.4.48\publish\win-x64\YueYuOrb.exe).VersionInfo.FileVersion
Get-FileHash .\artifacts\release-1.4.48\YueYuOrb-1.4.48-win-x64-portable.zip -Algorithm SHA256
```

---

## 4. 探针工具（`tools/SettingsWindowProbe`）

这是本项目判断"到底修好没有"的主要手段，比肉眼看截图可靠。全部支持 `FLOATDESK_PROBE_OUT=<目录>` 覆盖输出目录。

| 参数 | 用途 |
|---|---|
| `--wheel-scroll` | 连发 10 次滚轮，记录帧间隔中位数/p95/丢帧/最后一格后的静置时间/CPU/布局次数 |
| `--wheel-motion` | 展开动画逐帧成本与布局次数 |
| `--wheel-look` | 13 组外观实拍（深/浅、折扇多帧、隐藏名称、自定义胶囊、4/8 行、间距、设置页两张卡） |
| `--wheel-input` | **进程内**派发路由事件的命中表（注意：它会掩盖分层窗口问题，别只信它） |
| `--wheel-real-input` | **真实光标 + `mouse_event`** 滚轮与点击，逐点记录 渲染 alpha / 系统窗口 / WPF 命中 / 是否真的生效 |
| `--desktop-sessions-ui` | 打开设置→桌面分身→诊断，截图并导出全部状态行 |

教训：**验证鼠标输入类问题必须用 `--wheel-real-input`。** 1.4.46 就是因为只用进程内派发，测出"全部通过"而实际全死。

---

## 5. 已知问题与坑

1. **测试与运行中的月语互抢激活**：`QuickPanelWindow` 失焦即收起（`OnDeactivated`）。如果桌面上有正在运行的月语实例（或任何会抢焦点的窗口），窗口级 UI 用例会在 `Assert.True(IsPanelOpen)` 处长红，且**换一条用例红**。目前的做法：`QuickPanelWindow._autoHideOnDeactivate` 字段 + 测试侧反射关掉（`SuspendPanelAutoHide`，已插在每个 `ShowNear` 之前）。仍未做最终全量确认。
2. **新用例不要留下显示的窗口**：`window.Show()` 后必须 `Close()` 并 `PumpDispatcherFor(150ms)`，否则窗口句柄留到线程结束，会去激活下一个用例的面板。我为此踩过一次。
3. **本机有遗留子会话**：`YueYuOrb.SessionAgent.exe --child-state` 在本机打印 `childSession=3`、`childSessionsEnabled=True`。启动本机桌面分身会因"已存在子会话"被拒（这是**设计**，不能接管别人的会话）。清理入口：设置 → 桌面分身。
4. **桌面分身未在本机验收**：WTS/RDP ActiveX、锁屏、混合 DPI、Windows 11 均无实测证据，见 `docs/manual-desktop-sessions.md`。不要根据系统版本推断"支持"。
5. **探针窗口在本沙箱未被合成**：`--wheel-real-input` 里 `WindowFromPoint` 常报桌面（即使是已有 alpha=184 的像素），但 `mouse_event` 点击与滚轮**确实**能到面板。因此判断依据用 alpha + 是否生效两列，别用 `WindowFromPoint`。
6. **打包必须用全新 `ArtifactRoot`**：指向已存在目录会被安全策略拦。
7. **1/255 alpha 是刻意的**：任何"把带子背景改回 `Transparent`"的重构都会让本版两个问题复发。`TheWholeWheelBandIsPaintedSoTheOsCanDeliverInput` 就是为此存在的守卫。

---

## 6. 建议的下一步（按优先级）

1. **先确认 1.4.48 那批改动的测试状态**，然后打包 1.4.48（`-ArtifactRoot artifacts/release-1.4.48`）。它修的是别人机器上"环境启动失败"只给英文、没有出路的体验。
2. **拿对方的机器验证**：让对方在「设置 → 桌面分身 → 诊断」看 `Windows 子会话` 一行的状态，或运行 `desktop-sessions\agent\YueYuOrb.SessionAgent.exe --child-state` 把四行贴回来。这一行能直接区分：系统没开子会话 / 需要管理员 / 系统没有 WTS 能力。
3. 若对方是"系统尚未允许子会话"：以管理员启用「Windows 子会话」后**必须重启**；未重启不生效。
4. 若对方是"查询被拒绝（Win32 5）"：以管理员身份运行月语；若有遗留子会话，先在设置里清理。
5. 桌面分身在真机上补验收（WTS/RDP COM/锁屏/DPI/Windows 11），再决定是否从"实验性"升级。

---

## 7. 长期约束（沿用前几版）

- 只改 `D:/FloatDesk` 白名单功能，不动系统服务、不装证书、不重装网络加速授权。
- 不自动 `commit` / `push` / 合并；工作区既有 dirty 必须保留。
- 所有结论要有落盘证据（探针日志、实拍、测试输出），不要用"应该没问题"下结论。
- 不终止用户正在运行的进程（包括 Steam、包括本产品实例）。
- 不委派子代理做主线判断。

---

## 8. 相关文档

- 本版报告：`artifacts/wheel-look-1.4.47/report-1.4.47.md`
- 桌面分身人工验收：`docs/manual-desktop-sessions.md`
- 发布检查表：`docs/release-checklist.md`
- 架构：`docs/architecture.md`；使用说明：`docs/user-guide.md`；README 的下载表也需要在正式发版时同步版本号
- 历史交接：`docs/project-handover-1.4.34/36/37/38.md`
