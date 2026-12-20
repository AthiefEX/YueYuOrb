# 月语 AI 助手 Implementation Plan

> **For agentic workers:** 使用 executing-plans 在当前会话逐项实施；用户已明确批准提案并要求规划后开始开发，不重复请求计划确认。步骤使用复选框跟踪。

**Goal:** 新增可关闭的原生AI助手，支持API流式聊天、Skill/角色、可控电脑操作、持久自动任务、基础记忆、可选语音及独立玻璃窗口外观。

**Architecture:** WPF宿主协调助手会话，Infrastructure负责HTTP/SSE、SQLite、素材解析和隐私，Windows负责DPAPI与音频。模型提出类型化工具或任务草稿，既有桌面任务系统校验并执行；模型不直接取得Shell或数据库权限。

**Tech Stack:** .NET10、WPF、Microsoft.Data.Sqlite、HttpClient、System.Text.Json、现有Win32/DPAPI。优先无新增第三方依赖。

**Spec:** `docs/superpowers/specs/2026-11-09-ai-assistant-design.md`（用户已批准）

## Global Constraints

- Windows10 22H2/Windows11 x64；SchemaVersion=1，新增枚举仅追加。
- 保留当前工作树281项既有改动，不reset/stash/checkout/git clean，不自动提交、推送或安装。
- 不改网络算法、不终止用户程序、不操作真实虚拟机或导入/删除用户真实数据；新包的后台授权限制如实交接，不能绕过系统策略。
- API密钥与聊天/记忆/音频正文不进日志；密钥DPAPI独立保存，普通备份排除凭据。
- 关闭助手取消会话、录音、朗读及临时工具调用；既有已启用持久任务独立运行，UI明确提示。
- 参考目录只作为设计数据，不授予文件中的Skill或角色任何电脑控制权限。
- 每项按失败回归→实现→聚焦验证→记录推进。源码与计划差异必须记录理由。

## Review Focus

1. SSE跨帧、多行/UTF8与中断：Task3验证解析、截断、取消及输出上限。
2. 跨供应商/跨目标权限：Task4/7验证最终请求哈希及目标绑定，过期授权/结果拒绝。
3. 恶意素材及故障数据：Task2/5拒绝链接/越界、过大文件，记忆删除含来源抑制，导入不执行。
4. 助手关闭与窗口隐藏的异步竞态：Task6/10验证取消后无后续执行，重开可用、未完成操作不误报成功。
5. 音频/真实透明度：Task9/11用真实设备能力检测与屏幕像素，缺设备明确不可用，不以模拟或Opacity属性代替真实成功。

## 文件与接口分工

- `Core/Assistant/AssistantSettings.cs`：AssistantSettings、AssistantWindowSettings、AssistantVoiceSettings、AssistantPermissions。
- `Core/Assistant/AssistantContracts.cs`：AssistantMessage、AssistantSession、AssistantMemory、AssistantAsset、AssistantChatRequest/Delta、IAssistantStore、IAssistantModelClient、IAssistantCredentialStore、工具及隐私契约。
- `Infrastructure/Assistant/AssistantStore.cs`：会话、消息、记忆/来源/版本/抑制及素材SQLite仓库。
- `Infrastructure/Assistant/AssistantApiClient.cs`：兼容接口、SSE、端点策略和取消；`AssistantPrivacy.cs`：最终负载指纹与外发检查。
- `Infrastructure/Assistant/AssistantAssetLoader.cs`：SKILL.md目录/Markdown/版本JSON角色导入；不执行脚本。
- `Windows/Assistant/AssistantCredentialStore.cs`、`AssistantSpeech.cs`：DPAPI独立密钥槽、WinMM录音和系统TTS/云端识别。
- `App/Assistant/AssistantRuntime.cs`：模型调用生命周期、素材/记忆选取、权限及工具编排。
- `App/Assistant/AssistantTaskBridge.cs`：现有任务验证、启用/调度/运行/取消及回执。
- `App/Views/AssistantWindow.cs`、`SettingsWindow.Assistant.cs`：对话/设置UI；`AppRuntime.Assistant.cs`接线。
- 在Core/Infrastructure/Windows/UI各测试项目新增对应的`Assistant*Tests.cs`；工具`SettingsWindowProbe/AssistantProbe.cs`验证真实窗口与合成。

## Task 1：默认配置、契约和兼容性

- [ ] 新建Core的AssistantSettings/Contracts，AppSettings增加Assistant默认禁用；HotkeyAction、WheelActionKind、ToolWindow末尾追加Assistant入口。
- [ ] 先测试默认禁用、旧JSON无字段迁移、新热键缺省、原枚举数值不变、端点/尺寸/透明度/上下文限制。
- [ ] AssistantValidator.Validate(AssistantSettings)返回错误列表；设置验证器接入，禁用且未配置模型可正常保存。
- [ ] 聚焦：`dotnet test tests/FloatDesk.Infrastructure.Tests -c Release --no-restore --filter FullyQualifiedName~AssistantSettingsTests`。记录RED/GREEN，不提交。

## Task 2：持久化、删除和备份边界

- [ ] `IAssistantStore`异步提供创建/列会话、追加/读消息、删除会话、保存/列/删记忆及素材；所有写入由仓库处理。
- [ ] `AssistantStore(string databasePath)`自行初始化独立`assistant/assistant.db`，WAL、参数SQL、事务、内容及数量上限；记忆修订/来源保留。
- [ ] 测试重开读回、并发追加顺序、删除来源及提取抑制、损坏数据库/取消、关闭存储连接释放。所有测试临时目录。
- [ ] 扩展普通用户数据备份白名单时用在线SQLite快照，排除密钥/音频/登录；导入后权限清零、功能不自动启用。测试VM/凭据不变。

## Task 3：模型接口和流式聊天

- [ ] `IAssistantModelClient.StreamAsync(AssistantChatRequest,CancellationToken)`返回`IAsyncEnumerable<AssistantChatDelta>`；请求内鉴权密钥不序列化进messages或存储。
- [ ] OpenAI兼容/chat/completions，支持SSE及非流式；配置BaseURL规范化，只允许HTTPS或明确回环HTTP；禁自动跨主机重定向；超时、上下文/响应上限、工具能力显式配置。
- [ ] 测试假HttpMessageHandler的真实UTF8/SSE分块、多行、DONE、工具调用片段、401/429、HTML错误体不泄漏、超限/取消无重试，非流式内容。
- [ ] Windows凭据仓库按服务用途+规范化端点绑定DPAPI密钥；测试不明文、错误端点不可复用、保存/删除失败不清除旧值。

## Task 4：隐私、授权和生命周期

- [ ] 最终消息+历史+素材+记忆+工具结果统一构造，计算规范负载哈希；P2附件/屏幕按次预览，P3拒绝入上下文。认证头不受正文清洗影响。
- [ ] 权限按会话、目标、操作种类保存为可撤销临时授权，不冒充已信任MCP客户端；素材不能扩大授权。
- [ ] `AssistantRuntime`一次只发送一个请求，提供SendAsync/Cancel/SetEnabled，取消后拒绝迟到片段/工具执行；会话独立，无后台自动发消息。
- [ ] 测试换模型/端点/负载/目标使授权失效、关闭立即停止、失败保留草稿及已输出部分、不自动云端降级。

## Task 5：Skill和角色卡、基础记忆

- [ ] Loader输出AssistantAsset（来源/类型/文本/引用/内容哈希），支持UTF8 SKILL.md和目录安全引用、Markdown角色及版本JSON角色；只声明经过样本验证的兼容格式。
- [ ] PNG第三方角色卡不隐式声称支持：公开格式适配器与样本测试完成后启用，首个格式选择记录在用户指南。
- [ ] 素材独立启停/预览/移除；禁止路径穿越/链接、超大内容、导入执行及自动安装。
- [ ] 基础记忆手动保存、候选确认、编辑/停用/删除，保留来源与版本；无本地模型不启用自动提取。测试冲突不覆盖、撤回后不重新检索。

## Task 6：原生对话窗和助手设置

- [ ] WPF原生玻璃窗口：会话列表、可选择复制的消息、输入/发送/取消、模型/角色/Skill选择、目标和授权状态、工具进度。
- [ ] 助手设置页六个横向标签：连接、素材、操作/任务、记忆/隐私、语音、窗口/入口。密码框保存DPAPI，不绑定明文配置；总开关和开关后的状态明确。
- [ ] 独立裁切背景、图片不透明度和整窗不透明度，使用WPF分层窗口，拖边/位置记忆；不复用全局背景路径。
- [ ] 测试实际窗口初始化/隐藏重开/Dispatcher、粘贴选择复制、背景替换缓存、禁用时按钮状态与取消。

## Task 7：电脑操作与持久自动任务

- [ ] 模型工具只输出结构化请求，不直接执行Shell/SQL；由AssistantTaskBridge检查目标、权限和DesktopTaskPackagePolicy。
- [ ] 支持目标列表、观察已授权桌面、应用启动/关闭/UI动作、亮度、任务创建/编辑/启停/运行/状态/取消。仅暴露现有执行器真实能力，未知能力报不可用。
- [ ] 草稿预览完整步骤/触发器/路径→确认启用时同时持久化触发器、版本与独立任务授权，实时刷新自动任务列表。
- [ ] 调用现有DesktopSessionApplicationService，沿用运行ID/幂等、回执/取消，失败不显示成功；助手关闭不影响持久独立任务。
- [ ] 测试同目标成功、跨目标/未授权/陈旧修订拒绝、草稿不执行、启用后调度、重启无API仍复现、无主桌面回退；真实控制仅临时测试程序。

## Task 8：轮盘、快捷键与现有设置融合

- [ ] AppRuntime分部接线初始化/设置变更/退出资源，工厂与WindowCoordinator新增助手；轮盘选择项/渲染/图标/动作映射保持同风格。
- [ ] 热键默认不占用已有组合，可设置且冲突可见；禁用时无助手后台工具操作，轮盘仍可引导到助手设置启用。
- [ ] 设置陈旧合并不得覆盖实时会话/窗口/任务变更，助手数据不进入既有网络服务日志。
- [ ] UI集成测试热键/轮盘呼出、关闭再开、启停、原工具及任务保持。

## Task 9：可选语音

- [ ] WinMM按住录音，内存WAV有时长/大小上限，可靠取消/释放；不保存音频正文到日志或普通文件。
- [ ] 可配置ASR兼容端点（独立凭据/模型），识别结果先填输入框；自动发送需显式开启。ASR不可用仅提示，不破坏文字聊天。
- [ ] Windows SAPI TTS可用时朗读，支持停止/切换会话打断，朗读时禁止自收音；列出声音/语言能力，不下载组件。
- [ ] 测试音频封装/取消/上限及假ASR协议、设备缺失/权限拒绝、朗读互斥；真实设备未验证就如实记录。

## Task 10：隐私/故障自审与用户说明

- [ ] 自审最终负载、Skill注入、API返回工具、跨目标授权、取消/迟到结果、数据库删除/导入、音频资源、包内密钥泄漏。
- [ ] 更新`docs/ai-assistant-guide.md`与user-guide：API/格式、角色示例、任务操作、隐私授权、开关影响及语音端点要求。提供可导入无危险操作的示例。
- [ ] 重要问题新增真实失败测试后修复，不能只报告模拟成功；逐项更新ledger。

## Task 11：全套验证及便携交付

- [ ] 完整Release测试/构建，0警告0错误；真实设置/助手窗口、400/680宽度、深浅主题、背景/透明度屏幕像素、轮盘/热键、故障关闭路径。
- [ ] 真API使用用户自行配置，不索取聊天里的密钥；无凭据只记录本地假服务协议验证，不能声称真实云端已联通。
- [ ] 独立版本便携包及payload/hash校验。网络后台授权若仍被本机策略阻止，明确披露，不为了测试绕过或改网络功能。
- [ ] 完成计划/ledger/交接，列已验证/缺设备或环境未验证内容，不提交/推送/安装。

## 当前执行

按上述顺序在现有分支实施。用户的本轮执行授权优先于技能中重复确认计划的默认流程。每个任务记录状态与实际命令结果，未通过不可标完成。

## 2026-11-10 当前交付状态

任务1–10的实现已接线，收尾验证与打包进行中；完整证据在 `.superpowers/sdd/2026-11-09-ai-assistant/progress.md`，不要将上方未逐条勾选的复合验证项理解为全部实机通过。

| 范围 | 已有证据 | 实测边界 |
|---|---|---|
| 配置/API/素材/隐私 | 旧配置默认、DPAPI、单字节UTF8/多行SSE、PNG角色、负载审批、内网限制 | 无用户云端密钥，不宣称真实云联通 |
| 原生UI/轮盘 | 真窗口六标签、深浅主题、缩放、隐藏重开、本地HTTP/SSE/SQLite、像素透明度 | Windows11和混合DPI待测；热键路径编译/集成，未实际抢占用户热键 |
| 电脑与任务 | 跨目标/权限拒绝、确认后任务持久化；重开后关闭助手仍能真实写临时文件 | 未自动启动或接管用户真实本地分身/VM |
| 语音 | 内存WAV、ASR假服务协议、取消接线与系统朗读接线 | 真实麦克风、声学和供应商ASR/TTS待测 |
| 用户数据 | 助手在线快照、保留VM/凭据、导入清权、重置仅白名单 | 全部使用临时测试数据 |

最后完整测试、发布路径与包校验在流水线完成后补记。该测试版不自动安装，不提交或推送GitHub。

### 最终测试版证据

2026-11-10，1.4.37便携测试版生成。最终完整Release1534/1534（Core218/Infra187/Windows374/UI755），0警告0错误；实际窗口/SSE/SQLite/透明度及临时持久任务证据见ledger。应用启动逐次确认，直接脚本宿主入口负例4项先失败后通过。SAPI使用纯文本模式。

程序：`D:/FloatDesk/artifacts/ai-assistant-1.4.37/publish/win-x64/YueYuOrb.exe`。
便携包：`D:/FloatDesk/artifacts/ai-assistant-1.4.37/YueYuOrb-1.4.37-win-x64-portable.zip`。
ZIP SHA256：`08deb760d2f39030e71bb014f36d0658f079a3bd0bae39dd84abe609b819fb12`。

1413条目，关键程序集与发布目录哈希一致，无用户数据库/凭据/录音/虚拟磁盘；随包助手指南和示例齐全。任务1–10实现已接通，任务11本机测试版交付完成；表中真实云/音频设备/来宾/Win11等验证仍待用户具备对应环境，不能标记全部生产验收通过。
