# 项目交接文档 —— 1.4.34 构建收尾

> **已被 `docs/project-handover-1.4.36.md` 取代。** 本文的构建数据与授权结论仍然有效，
> 但桌面分身部分已在 1.4.35 / 1.4.36 修复，接手请先读 1.4.36 那份。


> 时间：2026-11-09 19:50（GMT+8）
> 交接人：接手「未完成任务」的 Agent
> 上一份交接：`docs/steam-network-handover.md`（1.4.31 网络模块，仍然有效，本文是它的续篇）
> 本轮**未改动任何源代码**，只做构建、验证、产物整理与文档

---

## 0. 一句话交接

1.4.34 的**构建与打包已补完**（1480 条测试全过，0 警告），但**「更新网络后台授权」这一步被本机安全策略拦住**：注册服务需要调用 `sc.exe`，而它在该机器的程序黑名单里。服务与机器根证书都没被破坏，只差**人工在正常桌面环境点一次「安装证书」并同意 UAC**。

---

## 1. 本次补完的构建

```
命令：& "D:\FloatDesk\scripts\publish.ps1" -Version 1.4.34 -ArtifactRoot "artifacts/compact-browser-1.4.34-final"
时间：19:42:26 → 19:44:25（2 分 24 秒）
结果：restore（locked）→ build Release → test → publish → 校验 payload → zip → SHA256SUMS
```

| 项 | 结果 |
| --- | --- |
| 编译 | **0 警告 / 0 错误** |
| 测试 | 157 + 218 + 368 + 737 = **1480，0 失败** |
| payload 校验 | 必需文件 10 个通过；session agent SHA `de85d5f278c49bc4…` |
| 产物目录 | `artifacts/compact-browser-1.4.34-final/` |

包哈希（`SHA256SUMS.txt`）：

| 文件 | SHA-256 |
| --- | --- |
| `publish/win-x64/YueYuOrb.exe` | `b734eb639e620532738bfcd86c5a0ba527c447ed789c0c7aae3346026946dbef` |
| `YueYuOrb-1.4.34-win-x64-portable.zip` | `94632b905c715b9618cd7fddbdbfcac659083806ecbfe29d052165e482c12551` |
| `YueYuOrb-1.4.34-session-agent-win-x64.zip` | `ec6ebbb7afd98d861e2e8fa63070b5615df0139d43aa726eb450d6bdae4d62be` |

> **19:27 那版已改名为 `artifacts/compact-browser-1.4.34-superseded/`**。原因见 §4：两次构建的 `YueYuOrb.exe` 哈希相同，但 `YueYuOrb.dll` / `FloatDesk.Windows.dll` 不同，两个目录同时存在会让人装错目录、装完又提示未授权。

> 校验提示：`SHA256SUMS.txt` 是 PowerShell 写出的 CRLF 行尾，`sha256sum -c` 会报 `No such file or directory`（文件名带 `\r`）；用 Python 逐行比对或先 `sed -i 's/\r$//'`。本轮已用 Python 逐个核对，三个文件全部 OK。

---

## 2. 唯一阻塞项：后台授权更新

`C:\Program Files\YueYuOrb\steam-network\network-service.json` 记录的仍是 **1.4.33** 的客户端哈希：

```json
{"Sid":"S-1-5-21-2637342720-1248414719-2367144674-500",
 "ClientHashes":{
   "YueYuOrb.exe":"238A9C6F…B3821BCF",       ← 1.4.33 的 exe
   "YueYuOrb.dll":"31A075BD…85F2232AA",
   "FloatDesk.Windows.dll":"DA5EED21…B452EE253"}}
```

用新包实测状态（`artifacts/compact-browser-1.4.34-evidence/background-status-not-authorized.json`）：

```json
{"ready":false,"readyCode":"NotAuthorized","completed":false,"errorType":"IOException"}
```

即：**界面会显示「已发现证书 · 后台不可用，请安装/修复」，点开始加速会被后台拒绝。** 不是网络算法问题，是客户端哈希不匹配。

尝试执行注册时的失败证据（`install-blocked-by-sandbox.json`）：

```json
{"stage":"stop-service","errorType":"Win32Exception","errorCode":-2147467259}
```

`SteamBackgroundInstallation.Configure` 的第一步就是 `sc.exe stop`；`sc.exe` 被安全策略拦截，进程直接抛 `Win32Exception`，**未进入复制/注册阶段**，因此：

- 服务仍是 `Running / Automatic`
- 机器根证书仍是 `C81FEEB8780A9350A981466EC28A6E31204B6F13`（**未被替换，符合「保留 CA」要求**）
- Program Files 里的 payload 仍是 18:51 的 1.4.33 版本
- hosts 干净（无月语段落）

### 需要人工做的（二选一）

**A. 走界面（推荐）**

1. 启动 `D:\FloatDesk\artifacts\compact-browser-1.4.34-final\publish\win-x64\YueYuOrb.exe`
2. 设置 → 网络加速 → 点「安装证书」（此时应显示「已发现证书 · 后台不可用，请安装/修复」）
3. UAC 弹窗点「是」（只有这一次；CA 已存在，不会再弹信任确认）
4. 状态应变为「已安装 · 后台服务就绪（计算机级）」

**B. 管理员终端直接执行**

```powershell
& "D:\FloatDesk\artifacts\compact-browser-1.4.34-final\publish\win-x64\YueYuOrb.exe" `
  --steam-background-install S-1-5-21-2637342720-1248414719-2367144674-500
```

（该进程内部会检查管理员身份；从普通终端用 `Start-Process -Verb RunAs` 也可以。**注意：必须用 `-final` 这个目录**，授权哈希取自该目录下的文件。）

### 完成后的验证（两条，都很快）

```powershell
# 1) 状态：应 ready=true、rootThumbprint 仍为 C81FEEB8…
cd D:\FloatDesk\artifacts\compact-browser-1.4.34-evidence
& "D:\FloatDesk\artifacts\compact-browser-1.4.34-final\publish\win-x64\YueYuOrb.exe" --steam-background-probe status

# 2) 三轮启停 + 真实社区（会短暂写 hosts 并在每轮后复原）
& "D:\FloatDesk\artifacts\compact-browser-1.4.34-final\publish\win-x64\YueYuOrb.exe" --steam-background-probe cycle
```

`cycle` 判据（会写入当前目录 `artifacts/steam-background-native-evidence/cycle.json`）：`ready=true`、`certificatePublicOnly=true`、`cycle1..3Running=true`、`cycle1..3HostsRestored=true`、`realCommunityBridgeUsable=true`、`rootReused=true`、`completed=true`。

> 若安全策略允许临时把 `sc.exe` 移出黑名单，我可以接手把这一步跑完并归档 `cycle.json`。

---

## 3. 为什么「每次构建都要重注册授权」

`Configure` 注册的是 **exe + `YueYuOrb.dll` + `FloatDesk.Windows.dll` 三个文件的 SHA-256**。当前构建未开启确定性编译，**同一份源码两次构建，exe 相同、dll 不同**（本次实测：exe 都是 `b734eb63…`，`YueYuOrb.dll` 分别是 `33c00b35…` 与 `3da96eb1…`）。后果：

- 重新构建后若不重注册 → 后台一律返回 `NotAuthorized`
- 用 A 目录注册、再运行 B 目录 → 同样 `NotAuthorized`

**建议（未实施，需评估）**：在 `Directory.Build.props` 打开 `<Deterministic>true</Deterministic>` 并固定 `PathMap`，让同源构建产出稳定哈希，减少「每次发版都要重装后台」的摩擦。注意这不会削弱校验（校验的本意是「只信任这份发布」），但会让「同源代码的不同构建」被视为同一份，是否接受要产品侧确认。

---

## 4. 本轮之前的三段进展（背景）

| 版本 | 内容 | 关键证据 |
| --- | --- | --- |
| **1.4.32** | 网络加速后台化：独立服务 `YueYuOrbSteamNetwork`、机器级 CA、hosts 租约、安装/卸载按钮 | `artifacts/steam-network-background-1.4.32-evidence/`：3 轮启停 hosts 均复原、`rootReused=true`、崩溃恢复保留机器根、外部客户端被拒且不披露证书、后台专项 14/14 |
| **1.4.33** | 悬浮浏览器（WebView2 合成）、图片背景与裁切、用户数据导出/导入/删除 | `artifacts/floating-browser-background-1.4.33-ready/`、`artifacts/floating-browser-evidence/` |
| **1.4.34** | 40 DIP 单行紧凑工具栏；修复「透明度只是改了 WPF 属性、屏幕像素没变」 | 见 `docs/superpowers/plans/2026-11-09-compact-browser-toolbar.md` |

1.4.34 的透明度根因值得记住：**手工 `SetLayeredWindowAttributes` 会被 WPF 后续渲染清除**，必须让 WPF 自己用 `AllowsTransparency=True` 管分层窗口。探针数值：修复前 55% 与 100% 的后方画面变化都是 0，修复后 55% 像素差 230、100% 差 0。

网络算法本身（DNS/SNI/重试/转发）从 1.4.31 起**未再改动**，仍是：总时限 24 s、单次尝试 7 s、建连 4 s、重置后重试 2 次、确认重置即自动升级无 SNI、边缘记忆 10 分钟、按主机记忆握手方式 10 分钟。

⚠️ `docs/user-guide.md` 里这段写的还是「5 秒 / 3 秒 / 20 秒」的旧值，与代码不一致，**待回填**（见 §7）。

---

## 5. 当前机器状态（19:50 实测）

| 项 | 状态 |
| --- | --- |
| 服务 `YueYuOrbSteamNetwork` | Running / Automatic（1.4.33 payload） |
| 机器根证书 | `CN=YueYu Steam Background CA 986b2a00…`，`C81FEEB8780A9350A981466EC28A6E31204B6F13`，2027-02-07 到期 |
| 后台授权 | **1.4.33**，与新包不匹配（§2） |
| hosts | 干净，无月语段落 |
| `127.0.0.1:443` | 无监听（加速未开启） |
| 桌面端 | 未运行 |
| 加速租约 | 无（全局互斥体不存在，可安全安装） |

---

## 6. 未验证项（明确列出，不要当成通过）

1. **1.4.34 + 后台授权更新后的真实链路**：状态/三轮启停/社区可达，全部待 §2 完成后执行。
2. **桌面端整体验收**：紧凑工具栏在真实 Steam 与真实桌面缩放下的表现，只有 19:20/19:24 的截图证据（`artifacts/floating-browser-evidence/browser-compact-{Light,Dark}-{400,680}.png`、`browser-real-transparency.png`），没有用户确认。
3. **1.4.32 的「一个后台对应一个授权账户」**：多账户并发接管只有单机单账户证据。
4. **异常退出（断电/杀进程）后的 hosts 恢复**：只验证了「服务进程被终止」这一种。

---

## 7. 下一步优先级

| 优先级 | 事项 | 判据 |
| --- | --- | --- |
| P0 | 完成 §2 的后台授权更新并跑 `--steam-background-probe cycle` | `cycle.json` 全 true |
| P0 | 真机验收 1.4.34：开始加速 → 打开社区/创意工坊 → 停止 | 用户确认 + 日志 `certificateValidated=true` |
| P1 | 回填 `docs/user-guide.md` 的上游超时参数（5/3/20 → 7/4/24） | 文档与 `SteamUpstreamTls` 常量一致 |
| P1 | 评估确定性构建（§3），减少每次发版重装后台 | 同源两次构建 dll 哈希一致 |
| P2 | 1.4.31 交接文档 §6 的 P1/P2 项（无 SNI 记忆持久化、传输空闲判定、可观测性、R6 RED 用例） | 各自判据不变 |

---

## 8. 本轮改动的文件

| 文件 | 改动 |
| --- | --- |
| `docs/superpowers/plans/2026-11-09-compact-browser-toolbar.md` | 勾选「截图/测试/构建」「发布与校验」，注明授权项阻塞原因 |
| `docs/project-handover-1.4.34.md` | 本文件 |
| `artifacts/compact-browser-1.4.34-final/` | 新建：1.4.34 完整构建与包 |
| `artifacts/compact-browser-1.4.34/` → `-superseded/` | 改名，避免装错目录 |
| `artifacts/compact-browser-1.4.34-evidence/` | 新建：`background-status-not-authorized.json`、`install-blocked-by-sandbox.json` |

**未提交、未推送、未安装到用户目录**（除 §2 待人工执行的一次授权更新）。工作区仍有 270+ 个与本轮无关的未提交改动，**不要 `git checkout` / `stash` / `reset`**。
