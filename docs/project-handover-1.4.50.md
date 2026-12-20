# 月语悬浮球 1.4.50 本地测试包交接

## 本次变更

- 设置窗口和高级设置弹窗统一处理滚轮；内部滚动区有空间时优先滚动，到边界后交给外层页面。避免关闭的下拉框／滑块意外修改值。
- 虚拟机共享位置改成名称、路径、开关、删除列表。添加、移除、开关自动持久化，仅更新共享字段，保留其他草稿。
- 保留 HostSharedPaths，新增 DisabledHostSharedPaths；旧配置中已有位置默认开启，SchemaVersion 仍为 1。
- 普通、独立和原生控制台均读取有效共享位置。共享发生变化时重新协商自有连接；跳过关机／保存关闭策略，保留分辨率及窗口位置；未打开或已经关闭的视图不自动弹出。
- 保存失败和连接刷新失败分别提示，技术异常写入脱敏日志。

## 验证

- 最终全套测试 1654/1654 通过（218 + 215 + 399 + 822）。
- Release 构建通过，0 错误，51 项既有警告。
- 真实 WPF 探针覆盖 28 个可滚动子页面与高级弹窗；隔离配置实际写回、开关刷新回调、未保存草稿保留、重连期间防止环境切换均通过。
- 未对用户虚拟机进行自动重连测试。实际来宾重定向盘可见性、正在运行的应用在重连后的连续性、Windows 11／混合 DPI 仍需手工验证。上述探针使用隔离目录与模拟刷新回调，不能视为真实来宾共享证明。
- 本次没有安装服务、修改网络证书、变更虚拟机硬件、关闭用户进程或推送 GitHub。

## 最终测试路径

- 程序：D:\FloatDesk\artifacts\release-1.4.50-final\publish\win-x64\YueYuOrb.exe
- 便携包：D:\FloatDesk\artifacts\release-1.4.50-final\YueYuOrb-1.4.50-win-x64-portable.zip
- 校验文件：同目录 SHA256SUMS.txt。
- 初始 release-1.4.50 为中间版本，不作为最终交付。

## 证据

- docs/superpowers/plans/2026-11-11-settings-scroll-sharing.md
- artifacts/settings-sharing-full-tests-final.log
- artifacts/settings-sharing-publish-final.log
- artifacts/settings-sharing-app-publish-final.log
- artifacts/settings-sharing-probe.log
- artifacts/settings-sharing-evidence/sharing-list.png

## 未包含的修复

旧版新系统本地分身的 BrokerCallerNotActiveConsole 限制不在本次范围。本次不修改该安全校验，不宣称本地分身启动兼容问题已解决。既有 Steam 后台服务保留原状；如新版应用校验需要更新，使用现有安装／修复服务入口。
