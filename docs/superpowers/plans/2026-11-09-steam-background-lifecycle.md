# Steam 后台启停实施计划

用户已批准后台服务与计算机级证书方案，另要求安装/卸载证书按钮及状态。仅网络模块和必要入口接线；不改 1.4.31 DNS、SNI、重试或转发参数。

- [x] 1. 添加协议边界和证书生命周期失败回归：限定域名/请求大小/掩码，启动恢复不删除根，状态无私钥。
- [x] 2. 独立受保护网络服务：固定 hosts 操作、机器 CA、受限叶签发、身份检查、租约断线恢复、一次管理员安装。
- [x] 3. UI 用户进程保留 TLS 桥，只接收签好的公钥叶证书，私钥仅在用户 CNG；根私钥由服务持有。
- [x] 4. 区分启动/停止恢复与明确卸载；添加安装/卸载按钮与实际根状态；保留1.4.31原包用于回退，不伪报静默模式。
- [x] 5. 聚焦测试、完整测试、Release 构建、真实服务/证书/租约验证；未终止用户月语或 Steam，未验证项见下。
- [x] 6. 新目录发布 1.4.32 测试包，验证 payload 和哈希；不覆盖1.4.31，不提交或推送。

服务使用相同发布程序的专用命令入口，以独立 Windows 服务进程运行；完整运行文件复制到受保护 Program Files 子目录，不复用桌面分身 Broker。只有安装时确认的用户 SID、与登记哈希一致的客户端才能调用；指令无任意路径或命令参数。服务只安装自身机器根，签发固定 Steam 域名，hosts 全局独占租约，其他账户明确拒绝并发接管。

证书卸载前停止本实例加速；其他活动租约存在时拒绝卸载。软件启动不调用完整证书删除。首次初始化仍遵循 Windows 必要授权，日常启停不再启动runas助手。

## 实施结果和边界

- 独立服务名 `YueYuOrbSteamNetwork`；受保护安装目录 `%ProgramFiles%\YueYuOrb\steam-network`。使用相同发布程序的专用服务入口，不依赖也未修改桌面分身 Broker。
- 服务认证使用本地命名管道报告的 PID、进程真实用户令牌 SID，以及首次安装记录的 exe/App/Windows DLL 哈希；不在处理请求时模拟低权限客户端身份。固定域名签发重新建立SAN、用途和CA=false，不继承CSR任意扩展。
- 启动只调用 `RecoverRuntimeAsync`，清理遗留叶密钥与租约；根证书保留。安装/卸载证书为显式管理员操作，正常加速启停不调用runas。
- UI新增安装证书、卸载证书、证书状态。后台缺失、证书缺失、版本授权不匹配分别显示未就绪信息；状态从真实服务/存储读取，非仅保存一个安装布尔值。
- 旧当前用户根不在启动时删除，明确卸载时才处理。首次迁移后仍可回退原1.4.31包；新后台首次安装失败时不会声称静默模式已可用。

## 验证证据（2026-11-09）

证据根：`D:\FloatDesk\artifacts\steam-network-background-1.4.32-evidence`。

- 协议初始RED：8项中3项失败，证明固定操作尚未开放；后续增加生命周期、恶意CSR、消息上限、真实SID和hosts共享冲突回归。最终后台专项14/14通过。
- 首次真实接入暴露身份模拟时受保护运行文件加载失败；改为OS管道PID绑定真实进程令牌，而非放宽SID/文件哈希检查。服务停止确认存在竞争，现以实际停止状态为准。
- 真实停止曾出现 `0x80070020` hosts短暂共享占用；修正为仅针对共享/锁冲突最多10次有界重试，不吞永久错误。初期失败证据保留在目录中，不能用首次整包测试通过掩盖这些问题。
- `cycle-final-1/2/3.json`：三个独立进程、合计九轮开始/停止全部通过，每轮hosts与原始字节哈希一致、根证书thumbprint保持不变、社区首页及工坊入口经月语HTTP200。
- `uninstall.json`：卸载退出码0，机器根数量0、服务目录不存在、hosts恢复；服务查询1060。验证完成后从最终包重新安装，当前本机后台已初始化，但加速保持停止。
- `final-package-cycle.json`：最终发布程序再次完成三轮启停与真实社区/工坊桥接HTTP200，证书/数据只返回公钥、任意指令被拒、根复用。
- `service-restart.json`：活动租约锁存在时卸载被拒，服务重启后证书thumbprint不变；`foreign-client.json`：同账户其他可执行程序被拒，证书未披露。
- `crash-recovery.json`：仅终止PID/路径/创建时间匹配的专属测试进程，后台自动恢复hosts，机器根保留。测试的遗留叶密钥在验证后按专属记录清理；普通运行期叶恢复另有单元测试。未终止用户应用。
- 真实设置窗口深/浅色渲染、窗口生命周期探针通过；截图 `D:\FloatDesk\artifacts\steam-network\screenshots`。
- 最终完整测试 **1463/1463**：Core218、Infrastructure143、Windows368、UI734；Release **0警告、0错误**。详见 `publish-final.log` 和最终包的 `test-results`。
- DNS、上游TLS和转发策略三个文件哈希在本任务前后保持一致：
  - `SteamUpstreamTls.cs`: `5DCD13FB3244C1BCDADED7FF19F06CA2C8B0AFBF0AD73C35484D7EEBBE864F37`
  - `SteamNetworkResolver.cs`: `40DE0205C1093238617CC56FB1853C84EE0EDCA632F67E2EF68F6F86ABBD0A00`
  - `SteamTlsBridge.cs`: `B77B6B3B96A3E4F9BD8D0685CFE3AC3DA83AC02F869EA633E777989E5BE78500`

## 交付

- 最终程序：`D:\FloatDesk\artifacts\steam-network-background-1.4.32-final\publish\win-x64\YueYuOrb.exe`
- 便携包：`D:\FloatDesk\artifacts\steam-network-background-1.4.32-final\YueYuOrb-1.4.32-win-x64-portable.zip`
- SHA256：`036e691c4e997634e96c202eee6578b6a675ffc20a964395a6f1b3708901c342`
- 包校验1410条目，10个关键payload及发布SHA256清单匹配，分身/MCP原有组件保留。
- 未进行Windows11实机、实际重启电脑、多个Windows账户切换、Steam客户端登录/订阅/下载验证；当前网络下的HTTP入口测试不扩大为这些功能均已验证。服务自身强制崩溃的SCM自动重启未单独实测，已验证服务正常重启与客户端异常退出恢复。
- 没有提交、推送GitHub或覆盖1.4.31；早期1.4.32验证包不是最终交付，请使用带`-final`的路径。本机已安装的是最终包对应的专用网络后台。
