# Steam Network Implementation Plan

> 当前模型顺序实施、验证与自审，不调用其他 agent，不自动提交。

**Goal:** 将可恢复、可检测的 Steam 定向网络能力集成月语。
**Architecture:** Core 配置/域名规则；Windows loopback CONNECT/PAC 服务、DNS 和当前用户 PAC 租约；App 共享运行时、设置页及轮盘入口。
**Tech Stack:** .NET 10 / WPF / TcpListener / HttpClient / HKCU WinINet。
**Spec:** ../specs/2026-11-09-steam-network-design.md

## Global Constraints
Windows 10 22H2 / Windows 11 x64；SchemaVersion=1。保留既有工作。不使用 Watt 代码/规则。不解密 TLS。不记录内容。不覆盖已有代理。

## Review Focus
域名后缀伪装、DNS 私网结果、恶意 CONNECT、并发停止、外部代理配置变更、设置旧快照覆盖。

### Task 1: 配置与站点边界
- [x] 测试域名精确匹配、禁用分组、私网 IPv4/IPv6 拒绝、旧设置默认停止。
- [x] 新建 Core/Models/SteamNetworkSettings.cs 与 Windows/Network/SteamNetworkPolicy.cs。
- [x] 验证测试由缺失实现失败到通过。

### Task 2: 本地服务与可恢复 PAC
- [x] Windows/Network/SteamNetworkService.cs：Start/Stop、PAC、受限 CONNECT；DNS 解析与 HTTPS 检测。
- [x] Windows/Network/SteamProxyLease.cs：先写恢复日志，获取所有权，停止/重启恢复；已有代理拒绝覆盖。
- [x] 测试真实 loopback HTTP、错误请求、恢复冲突。单元测试使用内存配置，不修改系统；另用原生探针短暂应用 PAC 并立即恢复，核对完整原值一致。

### Task 3: 设置与轮盘
- [x] SettingsWindow.Network.cs / SettingsViewModel.Network.cs：外观沿用现有资源，绑定配置并避免覆盖新设置。
- [x] AppRuntime.Network.cs 共享单一服务，退出停止；QuickPanelWindow.Network.cs 复用轮盘按钮样式。
- [x] 测试配置合并和轮盘显隐；验证设置真实窗口可打开。

### Task 4: 验证、文档和包
- [x] 完整 Release 测试/构建、自审与 diff --check。
- [x] 真实 HTTPS 探测，记录可达与不可达结果。
- [x] 更新指南，发布本地 1.4.21 测试便携包，不推送 GitHub。

## 2026-11-09 验证与自审

- 当前模型实施、验证、自审，无其他 agent；保留仓库原有未提交修改，不提交、不推送。
- Windows 原生 WinINet 查询、应用 PAC 后读回、停止后恢复原始 flags/URL 均 PASS。历史未启用 PAC 兼容问题先复现失败，再修正通过。
- 恢复冲突、恢复失败保留日志、域名伪装、IPv4/IPv6 私网地址、非白名单端口、超长头、真实 loopback PAC 服务均已回归。
- 设置合并、默认不应用系统配置、轮盘显隐/事件/重复应用不重复添加测试通过。
- 完整 Release：Core 218、Infrastructure 143、Windows 296、UI 733，共 **1390/1390**；构建 **0 警告、0 错误**。记录位于 artifacts/steam-network-1.4.21/test-results。
- 真实设置窗口与现有分身/任务 UI 生命周期探针 PASS；深浅色截图位于 artifacts/steam-network/screenshots，已检查最终三个子标签布局。
- 真实连通：store.steampowered.com、steamcommunity.com 直连及显式本地转发全部 HTTP 200；检测前后系统代理配置相同。当前线路本身可达，不能据此声称修复了大陆受限线路。
- 最终自审补充 HTTPS scheme 条件，避免普通 HTTP 链接被转发服务拒绝；随后重新执行完整发布测试流程。
- 本版本选择 HTTPS CONNECT 而非 TLS 解密反代，不安装证书；辅助 DNS、公开地址选择和短时缓存不改变网络出口。此限制已在界面与用户指南说明。

### 尚未验证
实际 Steam 客户端采用系统 PAC 的情况、账号登录/工坊订阅和资源下载、受限运营商网络下的效果、Windows 11 x64。当前旧月语实例保持运行，没有为烟雾测试将其强制退出。不能将这些项计作通过。

## 本地交付
- 程序：`D:\FloatDesk\artifacts\steam-network-1.4.21\publish\win-x64\YueYuOrb.exe`
- 便携包：`D:\FloatDesk\artifacts\steam-network-1.4.21\YueYuOrb-1.4.21-win-x64-portable.zip`
- ZIP SHA256：`13de7b2c190974232872c1611a5f71af0558d25462f7085a2de7da5b2aa98f02`
- 完整发布流程退出码 0，分身 payload 与 Agent 哈希校验通过；便携包 1410 项，包含 Agent、Client、Broker、MCP 与更新后的用户指南。ZIP 内 Windows 组件与发布目录哈希一致。
- 没有新增外部依赖、Watt 代码或证书；没有 git commit / push / GitHub release。
