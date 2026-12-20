# 月语 1.4.37 AI助手测试版交接

日期：2026-11-10。仓库 `D:/FloatDesk`，分支 `feat/settings-visual-redesign`，HEAD `18632bd`。保留大量先前未提交工作，新增实现未提交/推送，不得reset、覆盖或git add -A。当前模型实施、测试与自审；未自动安装服务或改变用户虚拟机。

## 本版

独立WPF AI助手：兼容API/SSE聊天、会话、角色/Skill导入、基础来源记忆、临时电脑操作授权、预览批准的持久自动任务、可选主动录音/ASR/SAPI、轮盘/自定义快捷键、独立裁切背景和整窗透明度。默认关闭、热键未绑定。复用既有桌面执行器，不以角色或Skill文本授予权限。

临时授权绑定会话/目标/类别且15分钟过期，切换/锁屏/停用撤销；应用启动逐次确认，已知脚本宿主需走完整任务审核。云端敏感上下文按实际payload确认。凭据独立DPAPI，音频仅内存。助手关闭不会停用已经批准启用的持久任务。

普通用户备份新增助手在线数据库快照/独立背景，导入后助手、操作/任务管理权限、内网许可、已选素材与语音自动发送关闭；保留VM与本机凭据。所有数据测试使用临时目录。

## 产物

- 程序：`D:/FloatDesk/artifacts/ai-assistant-1.4.37/publish/win-x64/YueYuOrb.exe`
- 便携包：`D:/FloatDesk/artifacts/ai-assistant-1.4.37/YueYuOrb-1.4.37-win-x64-portable.zip`
- ZIP SHA256：`08deb760d2f39030e71bb014f36d0658f079a3bd0bae39dd84abe609b819fb12`
- EXE SHA256：`bafa55b1ded647aecb4f35f50c6fb8d9167d679d0d8beb8f930abe8a64c491e4`
- 体积293635590字节、1413条目；关键程序集/指南哈希与发布目录一致，无用户助手DB、凭据、录音、网页登录或VM磁盘。

## 验证

- 最终日志：`D:/FloatDesk/artifacts/ai-assistant-evidence/publish-1.4.37-delivery.log`；发布脚本exit0。
- 完整Release：1534/1534，Core218、Infra187、Windows374、UI755；0警告0错误。
- Windows10 22H2本机真实助手/设置窗口：六标签、深浅主题、480/720宽度、隐藏重开、轮盘启停；实际localhost HTTP/SSE→WPF→SQLite。真实透明度像素差opaque0/55%230。
- 已批准任务→JSON持久化重读→关闭助手→现有GlobalDesktopTaskHost真实执行PowerShell，仅写临时标记文件，成功。
- WinMM合成WAV/假ASR协议、DPAPI、内网地址、UTF8单字节SSE/多行/取消/超限、角色PNG、权限/备份保护等测试通过。
- `git diff --check` exit0。没有终止用户运行中的月语，不运行会终止实例的smoke脚本。

## 不能声称已经通过

真实云端聊天/ASR、真实麦克风声学/SAPI声音、Windows11、混合DPI、助手在真实本地分身/Hyper-V内操作尚未全面实测。知识库、向量检索和自动学习原本明确延期。Character Card只支持指南列出的格式，不支持全部第三方扩展。

原网络加速服务/CA及算法未改动。现有服务仍有已知的程序哈希授权版本限制；测试版若提示不匹配，用现有网络设置“安装/修复服务”，不能绕过系统策略或悄悄更换证书。

## 后续入口

- 设计：`D:/FloatDesk/docs/superpowers/specs/2026-11-09-ai-assistant-design.md`
- 计划：`D:/FloatDesk/docs/superpowers/plans/2026-11-09-ai-assistant.md`
- ledger：`D:/FloatDesk/.superpowers/sdd/2026-11-09-ai-assistant/progress.md`
- 使用说明：`D:/FloatDesk/docs/ai-assistant-guide.md`
- 示例：`D:/FloatDesk/docs/ai-assistant-example-role.json`、`D:/FloatDesk/docs/ai-assistant-example-SKILL.md`

下一轮优先由用户在软件密码框配置API做真实聊天/工具/语音验证，不在聊天中索取密钥；真实分身验证不得接管或注销未知会话。新增改动后重新运行适当回归，发布前保留现有稳定版与用户配置。
