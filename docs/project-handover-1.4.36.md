# 项目交接文档 —— 1.4.36（桌面分身状态灯修复后的当前状态）

> 时间：2026-11-09 22:05（GMT+8）
> 分支：`feat/settings-visual-redesign`（工作区 279 项未提交：102 修改、177 新增）
> 上一份交接：`docs/project-handover-1.4.34.md`；网络模块单独看 `docs/steam-network-handover.md`
> 本文覆盖 1.4.34 / 1.4.35 / 1.4.36 三轮的实际状态，读完这一份即可接手

---

## 0. 一句话交接

桌面分身的「保存状态 / 关闭行为 / 状态灯」三个问题已全部修完并有端到端证据（1.4.36 包可用）；
**真正需要用户动手的只剩两件**：这台虚拟机的 GPU 分区不摘除，「保存状态」在 Windows 层面永远失败；
Steam 后台服务授权仍指向 1.4.33 的旧哈希，需要人在正常桌面点一次「安装证书」。
代码全部未提交、未推送、未安装。

---

## 1. 当前构建与产物

| 版本 | 目录 | 说明 |
| --- | --- | --- |
| 1.4.31 | `artifacts/steam-network-repair-1.4.31/` | 网络模块回退后的可用版本 |
| 1.4.34 | `artifacts/compact-browser-1.4.34-final/` | 悬浮浏览器后台化；`*-superseded/` 是作废的同版本旧目录，别装错 |
| 1.4.35 | `artifacts/vm-close-policy-1.4.35/` | 虚拟机保存/关闭行为修复 |
| **1.4.36** | **`artifacts/release-1.4.36-final/`** | **当前最新，状态灯修复** |

1.4.36 哈希（`artifacts/release-1.4.36-final/SHA256SUMS.txt`）：

```
6b5a43e0ec6935ecd1684f1412250932acf4b25dd0ea1967d39c24ae660e30fa  publish/win-x64/YueYuOrb.exe
fd7cb0400aab938b12097a7a0cb6e8b419223eadcc3ec07ac62df5310259ff42  YueYuOrb-1.4.36-win-x64-portable.zip
fb1433a5083563073abc942fbdb08be0a33ddc53247638c02c346d5a185d5f4b  YueYuOrb-1.4.36-session-agent-win-x64.zip
```

`YueYuOrb.exe` 是启动器壳，改动都在 DLL 里，所以它跨版本哈希不变是正常的；
**判断是否装了新版要看 `YueYuOrb.dll` / `FloatDesk.Windows.dll` 的哈希**。

---

## 2. 1.4.36：环境列表状态灯不跟随关闭（本轮）

证据：`artifacts/vm-state-indicator-1.4.36-evidence/report.md`

**根因**：`FrameworkElementFactory(typeof(Ellipse), "DesktopEnvironmentState")` 的第二个参数只登记
模板名字域的 x:Name，**不会给 `FrameworkElement.Name` 赋值**。刷新函数按 `Name` 在视觉树里找圆点，
永远匹配不到，于是圆点停在页面首次绘制时的颜色。数据侧 `_desktopVmStates` 每 3 秒都是对的，只是界面从不重绘。

**修复**：

| 文件 | 改动 |
| --- | --- |
| `src/FloatDesk.App/Views/SettingsWindow.DesktopSessions.Power.cs` | 附加属性 `IsEnvironmentStateIndicator` 标记圆点；`RememberDesktopVmState` 统一写状态并打时间戳 |
| `src/FloatDesk.App/Views/DesktopVmStateBadge.cs`（新） | 状态 → 文案/颜色纯函数 + 20 秒快照保鲜期 |
| `src/FloatDesk.App/Views/SettingsWindow.HyperVManagement.cs` | 刷新成功记时间戳；失败清缓存并归零 |
| `src/FloatDesk.App/Views/SettingsWindow.HyperVStatus.cs` | 3 秒 tick 即使跳过刷新也重估圆点（过期转灰） |
| `tools/SettingsWindowProbe/VmStateIndicatorProbe.cs`（新） | 端到端探针 `--vm-state-indicator-ui` |
| `tests/FloatDesk.Ui.Tests/DesktopVmStateBadgeTests.cs`（新） | 7 条单测 |

**验证**：探针在真实主机上三轮 PASS（已关闭 `#CD5C5C` → 运行中 `#3CB371` → 已关闭 `#CD5C5C`）；
全量 1492 条测试通过（Debug + Release）。

---

## 3. 1.4.35：保存状态 / 关闭行为 / 状态灯（上一轮）

证据：`artifacts/vm-close-policy-1.4.35-evidence/report.md`

四层原因，按重要性：

1. **GPU 分区阻断保存**（硬限制）：事件日志 15150「无法保存」+ 19568「已分配 GPU 分区」。
   而 `settings.json` 里 `gpuSharingEnabled=false` 只是设置值，适配器仍挂在 VM 上，属残留。
   `HyperVGpuSharing.ApplyAsync(false)` 要求 VM 先 Off，于是「保存」形成死锁。
   代码现在会在保存前检查并给出中文说明，不再静默失败。
2. **关闭行为挂在 vmconnect 退出码上**：退出码不是契约，可能为 1/-1，导致关闭策略被跳过。
   已移入 `HyperVConsoleWindow.Closing`，失败保留窗口并显示原因，再次关闭只关窗口。
3. **状态灯吃缓存**：刷新失败保留旧绿灯；现在失败即清缓存转灰。
4. **保存脚本不读回**：`BuildCloseScript` 增加 90 秒状态读回循环；`PowerShellHyperVHost` 加 180 秒超时
   （原来 `WaitForExitAsync` 无上限，会永久卡住按钮）。

`Get-VM` 在保存刚结束时会短暂返回 `Running`（实测 2.4 秒时旧值、5 秒时 `Saved`），需要读回循环，不要靠单次 `Get-VM` 判定。

---

## 4. 尚未完成 / 需要人来做的

### 4.1 用户的虚拟机挂着 GPU 分区（阻塞「保存状态」）

```
Get-VMGpuPartitionAdapter -VMName '月语自动分身-20261107-192741'
→ Microsoft:8F10B015-…\B0D74A89-130A-4C55-891A-DC1218775B57
```

只要适配器在，「保存状态」在 Windows 层面必然失败。两条路：

- 设置 → 桌面分身 → 选中该环境 → 高级设置 → 取消勾选「显卡共享」并应用（VM 需先 Off）；
- 或把关闭行为改成「关机」，放弃保存状态。

已验证：临时 Gen2 虚拟机上保存 2.4 秒返回、5 秒后 `Saved`。

### 4.2 Steam 后台服务授权仍是 1.4.33 的哈希

`C:\Program Files\YueYuOrb\steam-network\network-service.json` 当前内容：

```json
{"Sid":"S-1-5-21-2637342720-1248414719-2367144674-500",
 "ClientHashes":{"YueYuOrb.exe":"238A9C6F…B3821BCF",
                 "YueYuOrb.dll":"31A075BD…85F2232AA",
                 "FloatDesk.Windows.dll":"DA5EED21…B452EE253"}}
```

后台按 `YueYuOrb.dll` 哈希校验客户端；`.NET` 构建非确定性，每次重建哈希都变，所以**必须在最终安装目录重新注册**。
更新要调用 `sc.exe`，它在本机程序黑名单里，自动化会被拦（`Win32Exception -2147467259`）。

操作：让用户点一次「安装证书」并同意 UAC，然后跑：

```
YueYuOrb.exe --steam-background-probe cycle
YueYuOrb.exe --steam-background-probe status
```

期望 `ready:true`；若仍是 `NotAuthorized`，核对 `ClientHashes` 里是不是当前目录的 DLL。

### 4.3 证书弹窗（用户明确说先搁置）

启动/开始加速/停止加速时的证书确认弹窗未处理。用户原话：「证书问题可暂时搁置，优先解决加速后社区仍不可用」。
网络已回退到 1.4.31 的可用模式，**不要为了消弹窗再改握手/证书路径**，会把可用性弄坏。

### 4.4 网络模块的残余失败率

1.4.31 实测：窗口 A 社区 4/4、工坊 2/2、商店 2/2；5 分钟后窗口 B 社区 3/4、工坊 1/2、商店 0/2，
失败都是边缘地址 SYN 无响应（链路侧丢失，不是逻辑错误）。若要继续优化，方向是候选地址轮换与更长的重试预算，
但必须先复现并留下 `artifacts/steam-network-repair-*/live/*.json` 证据。

### 4.5 279 项改动未提交

分支 `feat/settings-visual-redesign`，102 修改 + 177 新增，全部停留在工作区。
1.4.32–1.4.36 的改动混在其中，**没有按功能拆分提交**。用户未授权提交，接手者不要自行 commit/push。

### 4.6 悬浮浏览器紧凑工具栏计划

`docs/superpowers/plans/2026-11-09-compact-browser-toolbar.md`：工具栏、弹出面板、设置归类、透明度修复、
1.4.34 打包全部完成，只剩最后一项「更新网络后台授权」仍阻塞，原因与操作同本文 §4.2。

---

## 5. 操作手册

### 5.1 构建

```powershell
cd D:\FloatDesk
dotnet build FloatDesk.sln -v q --nologo      # 期望 0 警告 0 错误，约 13 秒
```

### 5.2 测试

```powershell
dotnet test FloatDesk.sln --nologo -v q       # 期望 1492 通过
```

分组：Core 218 / Infrastructure 157 / Windows 372 / Ui 745。
`FloatDesk.Ui.Tests` 里有 4 条会把 `SettingsWindowProbe.exe` 当外部进程跑，改动设置窗口布局后一定要跑全量。

### 5.3 打包（重要坑）

`scripts/publish.ps1` 开头会 `Remove-Item -Recurse` 整个 `-ArtifactRoot`。本机安全策略对
「一次删除超过 50 个文件」会拦截（`SAFE_DELETE_BULK_CONFIRM_REQUIRED`），所以**不要指向 `artifacts/` 根目录**，
也不要复用已存在的产物目录：

```powershell
& "D:\FloatDesk\scripts\publish.ps1" -Version 1.4.37 -ArtifactRoot "artifacts/release-1.4.37-final"
```

脚本依次执行：restore（locked）→ build Release → `dotnet test -c Release` → publish 五个入口
→ 校验 payload（必需文件 10 个）→ zip → SHA256SUMS。**测试不过就不会出包**，这是有意设计。

`SHA256SUMS.txt` 是 CRLF 行尾，`sha256sum -c` 会因文件名带 `\r` 报错，请用 Python 逐行比对。

### 5.4 探针（`tools/SettingsWindowProbe`）

| 参数 | 用途 |
| --- | --- |
| （无参数） | 完整设置窗口生命周期：布局、分页、状态灯颜色、滚动、来宾密码隔离 |
| `--vm-state-indicator-ui` | **本轮新增**：真实主机上「关机→开机→关机」验证环境列表圆点 |
| `--console-power-ui` | 控制台开机/关机按钮与失败保留面板 |
| `--console-close-policy-ui` | 关闭策略：失败保留窗口、成功关闭、应用退出时跳过 |
| `--console-startup-failure-ui` | 无头进程不能被当成 RDP 桌面 |
| `--hyperv-console-ui <vmGuid>` | 控制台嵌入、缩放、滚动条 |
| `--steam-bridge-probe <host> [--repeat N] [--no-sni-off]` | 单域名 TLS 桥连通与时延 |
| `--steam-network-diagnostics` / `--steam-network-lease` | 解析/租约诊断 |
| `--steam-network-ui` | 截图网络设置页（暗/亮）到 `artifacts/steam-network/screenshots` |
| `--floating-browser-background-ui` / `--glass-frame-ui` / `--scroll-watch` | 悬浮浏览器与窗体玻璃 |

`--vm-state-indicator-ui` 会**真的启动并关闭**用户那台虚拟机，只在需要验证状态链路时跑，
不要放进循环或 CI。

### 5.5 验证状态灯（最快路径）

```powershell
$exe = "D:\FloatDesk\tools\SettingsWindowProbe\bin\Debug\net10.0-windows10.0.19041.0\SettingsWindowProbe.exe"
& $exe --vm-state-indicator-ui
# 期望最后一行 vm.indicator.followsClose=PASS
```

---

## 6. 代码地图（桌面分身）

| 关注点 | 文件 |
| --- | --- |
| 设置页桌面分身页面 | `src/FloatDesk.App/Views/SettingsWindow.DesktopSessions.cs` |
| 环境列表与状态圆点 | `SettingsWindow.DesktopSessions.Power.cs`、`DesktopVmStateBadge.cs` |
| 3 秒状态轮询 | `SettingsWindow.HyperVStatus.cs` |
| 虚拟机管理面板/列表 | `SettingsWindow.HyperVManagement.cs` |
| 控制台窗口与关闭策略 | `src/FloatDesk.App/Views/HyperVConsoleWindow.cs` |
| 控制台控制器 | `src/FloatDesk.App/DesktopSessions/HyperVConsoleController.cs` |
| 电源/关闭脚本 | `src/FloatDesk.Windows/DesktopSessions/HyperVConsoleSettings.cs` |
| PowerShell 宿主（超时/杀进程） | `src/FloatDesk.Windows/DesktopSessions/PowerShellHyperVHost.cs` |
| VM 列表与状态解析 | `src/FloatDesk.Windows/DesktopSessions/HyperVVirtualMachineManager.cs` |
| GPU 分区（保存前置检查） | `src/FloatDesk.Windows/DesktopSessions/HyperVGpuSharing.cs` |

Steam 网络：`src/FloatDesk.Windows/Network/`（`SteamUpstreamTls.cs` 超时 24/7/4、`SteamTlsBridge.cs` 无 SNI 记忆、`SteamNetworkResolver.cs` 解析与边缘记忆）。

---

## 7. 踩坑清单

1. **`FrameworkElementFactory(Type, name)` 不设置 `FrameworkElement.Name`** —— 视觉树里按 Name 找模板元素必然失败。用附加属性或 `Tag`。
2. **`Get-VM` 状态有读回延迟** —— 关机/保存刚结束的 1–5 秒内可能仍是旧值，必须轮询到目标状态。
3. **GPU-P 与保存状态互斥** —— 有 GPU 分区时 `Stop-VM -Save` 必然失败，别试图绕过。
4. **`.NET` 构建非确定性** —— exe 哈希稳定、DLL 每次不同，后台授权必须按最终目录重新注册。
5. **`scripts/publish.ps1` 会删产物目录** —— 用新目录名，别指向 `artifacts/` 根。
6. **`SHA256SUMS.txt` 是 CRLF** —— `sha256sum -c` 会失败，用 Python 校验。
7. **PowerShell 子进程必须设超时并 `Kill(entireProcessTree: true)`** —— 否则设置页按钮永久卡死。
8. **状态缓存要带时间戳** —— 只缓存值会让停机后的绿点一直绿；超过 20 秒未刷新就转灰。
9. **设置窗口的 `IsVisible` 在窗口最小化时仍为 true** —— 不能靠它判断用户是否在看页面，轮询按面板可见性即可。
10. **不要删 `.workbuddy/`**，也不要终止用户正在运行的 Steam 进程。

---

## 8. 边界与权限（沿用前几轮约定）

- 只改 `D:\FloatDesk` 内与本任务相关的功能，不动无关模块。
- 不自动 commit / push / 安装；不自动重启用户的电脑或虚拟机。
- 每轮改动必须落证据：`artifacts/<主题>-<版本>-evidence/report.md`。
- 不委派子代理做需要判断的改动（本轮全部由主代理完成）。
- 修改前先看 `git status`，工作区里有 279 项历史改动，不要误覆盖。

---

## 9. 证据索引

| 主题 | 路径 |
| --- | --- |
| 1.4.36 状态灯 | `artifacts/vm-state-indicator-1.4.36-evidence/report.md` |
| 1.4.35 保存/关闭行为 | `artifacts/vm-close-policy-1.4.35-evidence/report.md` |
| 1.4.34 构建与授权阻塞 | `artifacts/compact-browser-1.4.34-evidence/` |
| 1.4.31 网络修复实测 | `artifacts/steam-network-repair-1.4.31-evidence/report.md` + `live/*.json` |

---

## 10. 建议的接手顺序

1. `git status` + 本文 §1 确认产物目录；
2. `dotnet build` + `dotnet test`（期望 1492 通过）；
3. 需要动桌面分身 → 先跑 `--vm-state-indicator-ui` 与无参数探针，确认基线；
4. 需要动网络 → 先读 `docs/steam-network-handover.md`，按 §4.3 的约定不要碰证书路径；
5. 收尾时更新本文与工作区记忆 `.workbuddy/memory/YYYY-MM-DD.md`。
