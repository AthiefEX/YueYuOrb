# 浏览器紧凑工具栏与真实透明度修复

用户直接指定布局，沿用WPF玻璃风格，不更换技术，不修改网络加速算法。

- 顶部40 DIP单行：小标识/名称、后退、前进、刷新、短地址、交互、外部浏览器、收藏、透明度、最小化、竖排三点书签、最大化/还原、关闭。图标12 DIP、按钮26 DIP；窄窗口隐藏名称，全部操作保留，最小宽400 DIP。
- 图标悬停说明与快捷键；书签、不透明度及页面缩放使用玻璃弹出面板，点击外部关闭。
- 网页占满标题以下空间，取消常驻底部状态占位，错误层保留。配置、登录、穿透/快捷键和缩放保持。
- 自定义背景移入常规→启动与外观；用户数据并入常规→配置文件。移除单独的背景与用户数据页。

## 透明度根因

真实屏幕像素探针：前方浏览器55%不透明度，后方红变绿时网页变化0；100%时也为0。上版仅验证WPF属性值不足以证明透视。

探针进一步确认手工设置WS_EX_LAYERED/SetLayeredWindowAttributes会被WPF在后续渲染中清除。最终让WPF通过AllowsTransparency=True管理顶层分层窗口，使用现有合成WebView2参与同一画面合成。主窗口和登录弹窗均采用此方式；保留WindowChrome边缘缩放、穿透和圆角，不改本地分身或RDP承载方式。

实测55%时后方红/绿切换像素差230，100%时差0；故障前两者均0。真实原生WM_NCHITTEST返回HTLEFT(10)，边缘缩放有效。

官方依据：https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-setlayeredwindowattributes

WPF透明窗口依据：https://learn.microsoft.com/en-us/dotnet/api/system.windows.window.allowstransparency

## 检查

- [x] 真实透明度RED复现：opaqueDelta=0、transparentDelta=0。
- [x] 修复alpha并验证后方画面混合、缩放与交互。
- [x] 单行工具栏、弹出菜单、设置归类。
- [x] 深浅主题与窄窗口截图、完整测试、Release构建。（截图 19:20/19:24；19:42 重建：0 警告 0 错误，157+218+368+737=1480 全过）
- [x] 发布1.4.34便携包，校验组件；不提交或推送GitHub。（`artifacts/compact-browser-1.4.34-final`，交付脚本校验 10 个必需文件与 agent 哈希；19:27 那版已改名 `-superseded`，因其 dll 哈希与新构建不同）
- [ ] 更新现有网络后台授权并保留CA —— **阻塞**：注册需要调用 `sc.exe`，被本机安全策略（Security Center → 程序黑名单）拦截，报 `stage=stop-service / Win32Exception`。服务与机器根证书均未受影响（CA `C81FEEB8780A9350A981466EC28A6E31204B6F13` 未变）。需在正常桌面环境执行一次，见 `docs/project-handover-1.4.34.md` §3。
