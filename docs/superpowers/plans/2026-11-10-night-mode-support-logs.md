# 1.4.48 黑夜模式、设置窗口与支持日志

按用户要求执行，保留现有未提交1.4.42–47及1.4.48候选改动，不提交/推送、不停止用户实例或修改服务/证书。

已查明：NightModeController把除Orb外所有WPF窗口置于遮罩上方；WindowCoordinator在显示设置时翻转Topmost；X盘经只读WMI/subst确认映射到YueYuShareChildTest临时目录，已按精确设备目标移除，没有删除磁盘/文件。

1. 黑夜遮罩覆盖普通窗口（轮盘、设置、浏览器、助手等）；只允许亮度恢复控件例外，调整顺序时不抢焦点、不反复翻转Topmost。真实z-order/亮度与重复打开探针。
2. 文件夹共享别名持久记录owner PID/启动时间/会话与精确目标；仅恢复确认已退出所有者的映射，保留活跃/替换/真实磁盘。修正测试隔离、补实际孤立别名恢复探针，防止再留测试盘符。
3. 增强已有FileLogger：有界轮换/保留期、结构化安全错误类型/HResult/方法栈和关键窗口/黑夜/启动事件；不记录明文凭据、聊天/文件正文、完整路径、原始异常消息。
4. 设置→关于增加诊断日志导出，显示真实版本。ZIP只含脱敏事件、受限系统/功能概况及说明，不打包整个用户目录/旧raw日志、数据库、密钥、浏览器、证书或虚拟机。
5. 错误与隐私回归先RED后GREEN；隔离原生探针、全套Release和自审后新目录打包1.4.48，区分历史/本轮证据。保留现有运行实例，不把诊断提示修复当作分身后端已实测。

## 本轮证据

- 夜间层级测试观察到RED（`artifacts/night-mode-layer-red.log`），日志API测试观察到RED（`artifacts/support-logs-red.log`），实现后GREEN。
- `artifacts/support-hotfix-native.log`：真实设置窗口像素亮度43→18，连续隐藏/打开10次Topmost属性变化0；设置和真实轮盘均低于遮罩；“关于”页实际导出ZIP通过。隔离子进程故意不Dispose，退出后遗留的别名被精确回收，源文件保留。
- 额外发现原生遮罩重排事件反馈会饿死Dispatcher idle；忽略自有遮罩事件，并将实际重排限制为每16ms最多一次，原探针由阻塞转为完成。调试仅停止本轮拥有的探针进程，未停止用户月语/Steam服务。
- 初次并发真实探针/全套UI导致层级和激活互扰，记录保留，随后串行复测。两个已有手动Deactivate测试关闭了其测试专用auto-hide守卫，现只在显式事件调用期间恢复守卫，仍验证原有收回断言。
- 玻璃外框旧探针读取桌面像素时，用户正在运行的45%黑夜遮罩使SteelBlue等比例变暗；改用PrintWindow捕获探针自身完整原生外框，原边缘颜色/圆角断言保留，不关闭用户黑夜模式。设置生命周期测试归入WPF串行集合。
- 最新全套：`artifacts/support-hotfix-tests-final.log`，Core218、Infrastructure215、Windows389、UI815，共1637通过；无跳过。正式发布脚本会再次构建和测试。
- 自审：日志导出仅3个白名单文件，旧日志二次过滤；异常信息仅类型/代码/方法；取消时保留原ZIP、移除临时ZIP；日志删除严格匹配程序文件名；共享恢复检查PID+开始时间+会话+精确目标，仅移除别名，不移除目录/磁盘。未发现需阻塞交付的问题。
- 工作区原有分析器警告尚在；不把增量构建零告警误报为干净全量构建。Win11、混合DPI和用户各第三方顶层弹窗仍未全面手工验证。未修改网络算法、服务/证书、虚拟机环境；保留既有1.4.48分身错误诊断改动，不宣称分身后端完成。

## 交付

- `scripts/publish.ps1 -Version 1.4.48 -ArtifactRoot artifacts/release-1.4.48` 完成（新目录），发布脚本再次1637/1637通过，Release构建0错误。发布时含52条分析器/编译警告（有重复项），其后修复本轮探针的一条nullable警告；未改动发布产品组件。
- 程序：`artifacts/release-1.4.48/publish/win-x64/YueYuOrb.exe`，文件版本1.4.48.0。
- 便携ZIP：`artifacts/release-1.4.48/YueYuOrb-1.4.48-win-x64-portable.zip`，SHA256 `10354a43cef0673c60fa75445bcef5c9b02ec81c393aeae0c2574da07893e6c8`。
- ZIP1429项；exe、App/Windows/Infrastructure组件、user-guide与发布目录逐一SHA256一致；无用户settings.json/数据库、WebView2、日志、密钥库、pfx等用户数据条目；会话载荷验证通过。
- 最后原生复测 `artifacts/support-hotfix-native-final.log` 退出0，窗口/导出/死进程别名恢复均PASS；`git diff --check`退出0；`subst`无遗留映射，原用户PID26028、服务PID15748仍在，未安装/升级服务或改证书。
