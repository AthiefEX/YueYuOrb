# 月语悬浮球 1.4.54 测试版交接

日期：2026-11-11（Asia/Hong_Kong）。按用户指定顺序实施 Hyper-V 环境准备、黑夜模式、框选截图。未提交、未推送；保留已有未提交改动。完整过程见 `docs/superpowers/plans/2026-11-11-active-repair-queue.md`。

## 最终产物

- 程序：`D:\FloatDesk\artifacts\release-1.4.54-final\publish\win-x64\YueYuOrb.exe`
- 便携包：`D:\FloatDesk\artifacts\release-1.4.54-final\YueYuOrb-1.4.54-win-x64-portable.zip`
- ZIP SHA256：`02d1397d0284aaef9107814b6a617bcf9d6bf2d594c2113178b3d22d43b209bf`
- EXE SHA256：`81df7d33b088cb8afd1fa08ec9dce4adeca78f294caf6da8cd8b782cfbedd93d`
- 来宾 Agent ZIP SHA256：`fd9ea80b11b8a7ba4555f7ae510ccfd6bb44f961761d9d94bd752284ca6c17bc`

使用 final 目录；不使用此前的 `artifacts/release-1.4.54` 候选包。没有自动安装、替换正在运行的程序或变更宿主服务／网络／证书。

## 实现

环境修复原先只启用 Hyper-V-All，漏掉独立管理工具和启动项步骤。统一为一次 UAC 的固定 PowerShell 命令，显式准备总角色、Tools-All、Management-PowerShell、启动项；各阶段失败和待重启有独立代码。环境修复与系统组件安装共用此实现。

安装页“一键准备环境与网络”及自动安装前检查贯通模块、宿主启动状态、交换机；已有交换机不能绕过宿主未启动检查。保存非敏感硬件草稿，遇到重启或失败即停止后续操作；不会自动重启，重启后由用户回到安装页继续。ISO、来宾密码和是否真正安装 Windows 仍由用户提供。完整系统版本、固件虚拟化及外层嵌套虚拟化无法由普通依赖安装绕过。外部交换机可能短暂影响宿主网络，保留原有网卡选择与授权边界。

黑夜模式优先使用 Magnification 全桌面颜色变换，不再依赖新窗口显示后重新提升遮罩。组合已有色彩矩阵，保留变换所有权检查；截图／字幕／锁屏暂停语义保持。原遮罩回退开启 DWM Peek 排除，模式记录到日志及亮度按钮提示。不修改指针主题、不强制隐藏光标、不注入其他进程。

截图 ToBitmap 和 RenderTargetBitmap 原先把像素宽高用作 DPI，已统一为 96 DPI，保证渲染画布与物理像素一致。横竖三种尺寸及 PNG 编码后全像素检查先失败后通过，真实编辑器复制和跨进程 WPF/DIB 消费确认完整。

## 验证与限制

- 最终发布脚本全套：Core 218、Infrastructure 216、Windows 420、UI 827，总计 1681/1681。
- 最终 Release：0 错误，51 项既有警告。没有宣称 0 警告。
- 真实 WPF 安装页探针：缺模块→组件→网络衔接、重启／失败停止、硬件草稿保存、已有交换机不绕过宿主启动检查。组件与网络操作为注入模拟；实际未在全新电脑执行角色安装或新建交换机。
- 宿主实际只读：交换机查询 Ready，1 个交换机。固定安装脚本经 PowerShell 语法解析，0 错误。
- 真实颜色 API：设置／读回／恢复、本机进程退出恢复均通过；WPF 截图暂停恢复、6 次窗口显隐、无抢焦点、无额外遮罩、DWM Peek 排除设置成功。最后像素检查亮度 597→306。
- 真实截图编辑器→另一进程：320×180 全像素及 WinForms/DIB 远角通过。探针在剪贴板仍属于本次测试时尝试恢复，遇占用重试；期间剪贴板序列改变则不覆盖新内容。不记录原剪贴板内容。
- ZIP 1429 项；EXE、App/Windows DLL、用户指南与发布目录一致，哈希清单全部匹配；未发现运行时配置、聊天／笔记数据库、日志、浏览器 Cookie／登录数据库或 PFX 私钥。
- PowerShell 组件安装、Windows 11、真实硬件光标、输入法／任务栏 Aero Peek、HDR、混合 DPI 多屏仍待对应实机验证。不能把 API 返回成功或构建通过视为所有设备的无闪烁保证。
- `BrokerChildSessionMismatch` 未解决，保持原父子会话身份校验，不接管未知会话。
- 已安装 Steam 后台服务可能绑定旧程序哈希；本轮未自动改动，若其提示版本不匹配应使用现有“安装／修复服务”。

证据日志位于 `artifacts/hyperv-preparation-*.log`、`artifacts/night-color-*.log`、`artifacts/capture-*-*.log`、`artifacts/priority-repairs-publish-final.log`；最终测试 TRX 位于 final 目录的 `test-results`。
