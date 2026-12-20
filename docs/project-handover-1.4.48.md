# 月语 1.4.48 交接

仓库D:/FloatDesk，分支feat/settings-visual-redesign，HEAD仍为1af2453。本轮没有提交或推送。保留原有大量未提交工作，不要reset/clean/add-A。原运行实例及服务未停止，未修改虚拟机/网络服务/证书。

## 本轮改动

1. NightModeController仅让亮度恢复面板高于遮罩，普通窗口均降暗。忽略自有遮罩事件，重排每16ms最多一次，避免原生事件反馈与Dispatcher饥饿。
2. WindowCoordinator打开普通窗口不再来回切换Topmost，保留原置顶设置。
3. X:经精确核对为YueYuShareChildTest临时目录的DOS别名，已删除该别名，未删除目录/磁盘。新增SharedDriveLeaseJournal记录PID/启动时间/会话/精确目标，异常恢复只清理已退出进程的自有映射；替换、活跃、根磁盘保留。启动恢复锁等待上限2秒。
4. 增强FileLogger，增加DiagnosticLogPolicy/Exporter、App全局错误处理与环境/窗口/黑夜事件记录。设置→关于→诊断日志导出ZIP，仅environment.json/events.jsonl/README.txt，过滤旧日志，保留异常类型/HResult/底层代码/方法名，排除敏感正文和路径。动态显示真实程序集版本。

详细流程和证据：docs/superpowers/plans/2026-11-10-night-mode-support-logs.md。

## 验证与限制

- 发布脚本完整Release测试：218 Core + 215 Infrastructure + 389 Windows + 815 UI = 1637全部通过，无跳过；Release构建0错误，仍有既有分析器警告（发布时52条含重复项，探针一条nullable其后修复）。不可宣称零警告。
- 原生探针：设置亮度43→18；10次打开Topmost变化0；设置/轮盘低于遮罩；关于页实际导出；独立子进程退出遗留别名回收且源文件保留。日志artifacts/support-hotfix-native-final.log。
- 日志隐私、轮换、损坏事件、取消原子性、异常底层码测试；盘符活跃/替换/根路径保护测试。git diff --check退出0，subst无遗留。
- 原玻璃外框测试读桌面会被用户正在启用的黑夜遮罩影响，现PrintWindow捕获自己的完整HWND保留原断言；手动Deactivate测试临时恢复测试守卫；生命周期测试放入WPF串行集合。
- Win11、混合DPI、第三方受保护弹窗未全面手测。现有分身诊断候选改动随源码保留，不据此声称本机/Hyper-V后端已完成真实验证。
- 不运行会结束用户实例的smoke.ps1。网络后台服务有版本绑定，若新包需要修复服务，使用现有安装/修复入口；本轮没有自动改服务或启用加速。

## 产物

- 程序：D:/FloatDesk/artifacts/release-1.4.48/publish/win-x64/YueYuOrb.exe
- 便携包：D:/FloatDesk/artifacts/release-1.4.48/YueYuOrb-1.4.48-win-x64-portable.zip
- 便携包SHA256：10354a43cef0673c60fa75445bcef5c9b02ec81c393aeae0c2574da07893e6c8
- Agent ZIP：D:/FloatDesk/artifacts/release-1.4.48/YueYuOrb-1.4.48-session-agent-win-x64.zip
- ZIP1429项，核心载荷及说明哈希与目录一致，没有用户配置/数据库/密钥/网页登录目录/日志等条目。此版本未制作安装包，未发布GitHub。
