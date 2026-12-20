# 新系统可用性与环境修复实施计划

> 当前模型按 executing-plans 执行，实现、验证、自审均不调用子代理。用户已明确要求定位并修复及提供同风格修复页面，沿用现有WPF架构；不提交或推送。

**目标：** 修复主动打开浏览器不可交互、助手关闭时入口无窗口、子会话查询错误不明确的问题；在设置→关于→环境修复提供受检后可复核的安装/开启操作。

**设计：** 保留启动/观看时默认穿透，用户从轮盘/托盘/功能快捷键主动打开则进入交互，模式快捷键仍可回到穿透；关闭助手仅禁止模型/电脑操作，仍可显示禁用态窗口和设置入口。修复页采用现有玻璃卡片与横向标签：项目、状态、说明、对应按钮；自动检测不安装、不启动会话；点击安装/开启才执行，管理员操作显示UAC。每次操作完成重新检测，不以进程启动/退出0直接判定环境就绪。缺失随包载荷需完整便携包、系统不支持或需重启有明确状态，不承诺任意Windows/精简版均能运行。

**技术：** WPF/.NET10、现有WTS/RDP/Broker、官方Microsoft WebView2安装器；SchemaVersion保持1；Windows10 22H2/11 x64。所有下载使用HTTPS、受限大小/超时，执行前校验Windows信任链和Microsoft签名，不安装第三方工具。

## 任务与文件

- [ ] T1：检查实际新Win10配置/日志，补浏览器主动打开、助手关闭态窗口、原生查询错误回归。文件AppRuntime.cs、AppRuntime.Assistant.cs、AiBrowserWindow.Floating.cs、ChildSessionNative.cs及对应测试。先RED后GREEN。WTS false的错误即时采集，明确1168不存在；权限/服务/其他错误不得当作无会话继续。
- [ ] T2：增加Windows环境检查与窄操作实现（Windows/Diagnostics/WindowsEnvironmentHealth.cs、EnvironmentRepairActions.cs），不创建/删除会话、不注销未知会话，不开放主机RDP端口/防火墙。Broker提供显式启用Windows子会话命令。WebView2安装按钮用官方签名校验下载器。测试检测状态、损坏载荷/取消/非Microsoft签名拒绝。
- [ ] T3：设置→关于→环境修复：WebView2、系统动画、本地子会话、Broker/TermService/RDP组件、浏览器交互和AI助手开关，修复按钮逐项执行并复查。用现有样式，取消/失败保留可重试状态，后台刷新不阻塞窗口。日志记录稳定code/stage/nativeErrorCode，过滤原始消息与秘密。
- [ ] T4：实际隔离设置/浏览器/助手UI探针，真实全新Win10来宾检测、主动交互与禁用态助手窗口；不替换正在运行的程序，不改主机服务/证书。真实启动子会话仅对本任务创建且可证明所有权的会话清理，遇到非自有会话停止而不接管。
- [ ] T5：全套Release测试/构建，自审日志隐私、权限、取消、环境限制；新目录生成1.4.49便携包，记录与交付真实证据。不把模拟测试或打包成功当作分身后端完成。

## 当前证据

已有ZIP显示1.4.48/Win10 19045/x64、Assistant.Enabled=false、childSessionsEnabled=false、RenderTier0。独立真实来宾：动画关闭、RDP会话、Broker未安装。浏览器代码默认WS_EX_TRANSPARENT/NOACTIVATE屏蔽整个窗口；OpenAssistant在Enabled=false时只跳设置。截图中的英文查询失败在当前源码无同名常量，需考虑旧实例/载荷及原生失败；必须记录实际Win32错误，不能只翻译文本。
