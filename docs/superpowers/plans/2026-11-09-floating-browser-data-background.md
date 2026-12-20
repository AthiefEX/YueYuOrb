# 悬浮浏览器及用户数据实施计划

规格：`D:\FloatDesk\docs\superpowers\specs\2026-11-09-floating-browser-data-background-design.md`。按用户已选方案执行，不请求重复确认。

- [x] 1. 配置/安全边界与失败回归：浏览器状态、数据保护投影、背景透明度及夜间遮罩。
- [x] 2. 浏览器合成渲染、穿透/交互、置顶、边缘缩放、透明度、窗口记忆；保留登录和主题。
- [x] 3. 地址与收藏书签、启动页与快捷键接线、设置UI；启动不抢游戏焦点。
- [x] 4. 普通用户数据白名单备份、SQLite快照、导入/删除延期事务与虚拟机配置保护；常规UI。
- [x] 5. 自定义背景裁切和图层透明度；修复悬浮球夜间遮罩。
- [x] 6. 聚焦测试、完整回归、实际窗口/WebView2与数据测试，发布新包并记录证据。仅测试临时数据，不清空用户真实配置，不提交或推送。

新增服务不需要，本任务不改网络加速代码。新包因应用哈希变化需要更新本机既有网络后台授权，沿用此前批准的安装/修复流程，保持其CA不变。

## 实施及自审证据（2026-11-09）

- 真实窗口探针：`dotnet run --project tools/SettingsWindowProbe/SettingsWindowProbe.csproj -c Release --no-restore -p:NuGetAudit=false -- --floating-browser-background-ui`。
- 独立测试目录位于 `artifacts/floating-browser-evidence/isolated-profile-*`；裁切320×200图片中的160×100矩形后读回尺寸正确。深/浅主题设置页、裁切窗口和真实WebView2截图位于同级目录。
- 浏览器使用WebView2CompositionControl，实际初始化真实Runtime，用拦截的HTTPS测试网页验证绘制与错误层状态，不依赖外网。原有HTTPS限制不变；没有将NavigateToString被拦截后的错误页当作成功。
- 验证原生窗口穿透/不激活标记、显式交互标记、420×460缩放、55%窗口透明度、隐藏重开、释放后重建及重复Dispose。
- 实际创建悬浮球及40%夜间遮罩，重新置顶悬浮球后检查原生窗口顺序，悬浮球仍位于遮罩下；结束后撤销遮罩。关闭自定义背景后读回标准主题画刷。
- 自审修复：图片先前会被SettingsShellBrush覆盖，改为在实际壳层绘制；卡片只调整底色Alpha，不降低文字透明度。小虚拟桌面尺寸的恢复边界不抛异常。
- 原生探针额外复现旧BrowserTopmost=true会覆盖新界面的关闭置顶选择，已改为以新可见设置为准；默认始终置顶。修复前真实探针失败，修复后重跑。
- 对同一路径连续替换不同裁切图片并读取实际像素，复现WPF复用旧图缓存；使用IgnoreImageCache保证重新裁切/选图即时更新，不要求重启。像素回归先失败后通过。
- 数据：白名单ZIP、SQLite在线快照/完整性和表结构校验、限大小/条目/重名、随机CreateNew临时文件、链接路径拒绝、失败回滚与停止自动重试。旧JSON导入/重置也经过虚拟机保留投影。
- 损坏备份新增四项回归先实测失败（空对象/数组/空Hotkeys异常及错误笔记结构被接受），修复后全部通过。仅操作随机临时目录，未导入/删除用户真实数据。
- 首轮全套1476项通过；数据失败分支补强后再执行最终发布脚本，最终数量及散列在下节记录。
- 不保证真正独占全屏可覆盖；未进行实际游戏、Windows11或混合DPI全场景手测。网页登录目录不变，但未操作用户实际登录账户。未提交或推送GitHub。

## 最终验证

- 最终目录：`D:\FloatDesk\artifacts\floating-browser-background-1.4.33-ready`；此前同版本的中间目录不作为交付包。
- 最终发布脚本完整Release构建：0警告、0错误；完整测试1480/1480（Core218、Infrastructure157、Windows368、UI737），0失败、0跳过，TRX在该目录`test-results`。
- 从最终构建的SettingsWindowProbe再次执行真实窗口探针，WebView2/裁切/深浅主题/背景替换像素/禁用恢复/悬浮球夜间层级全部通过。
- 用最终发布EXE修复既有网络服务，退出码0，服务Running；三个登记客户端散列与最终发布目录一致。原CA指纹`C81FEEB8780A9350A981466EC28A6E31204B6F13`保留。未自动启用加速、未修改网络算法。
- 用户原1.4.32进程仍运行，因此未运行会要求退出用户进程的全应用启动烟测；未终止该进程。应手动退出旧版再测试新便携包。
- 普通数据导入/删除只用随机临时目录验证，未触碰用户笔记、虚拟机或登录状态。游戏独占全屏、Windows11和混合DPI仍需实际环境验证。
- 便携包：`D:\FloatDesk\artifacts\floating-browser-background-1.4.33-ready\YueYuOrb-1.4.33-win-x64-portable.zip`，1410条目，SHA256：`79c67517cb31f89c2f80443421c9ee98dbfec68bcb7e669a97899631e41f0d44`。与SHA256SUMS一致，ZIP中的EXE及App/Infrastructure/Windows组件逐项与发布目录匹配。
- 程序：`D:\FloatDesk\artifacts\floating-browser-background-1.4.33-ready\publish\win-x64\YueYuOrb.exe`。发布脚本退出码0，`git diff --check`通过。
