# 历史检索与设置整理

沿用用户明确需求直接实施，不改现有密钥、网络、虚拟机与配置版本。

1. SQLite增加聊天FTS，兼容回填历史；只索引用户/助手文字，不索引工具/系统消息。项目隔离，来源删除清索引，项目删除后旧会话不泄漏为全局检索。开关默认关闭，云端发送相关短片段须既有实际payload确认；总引用沿用8条/10000字符预算，不全量发历史。
2. 新增/编辑密钥用同风格独立弹窗；左侧紧凑名称与密钥/模型/搜索开关、刷新按钮，右侧模型列表和单个/全部实际检测（串行、有停止、结果按模型展示，点击全部明确费用提示）。不检测禁用连接，不暗中更换主聊天模型。
3. 轮盘功能与快捷应用合一子页；翻译/音频/亮度移入悬浮球与轮盘子标签，沿用原控件及绑定，保持已有设置、处理器和布局可用。
4. 聚焦回归先失败再实现；完整Release、独立真实WPF探针、截图检查、自审；新版本1.4.40便携测试包。无提交/推送/服务更换。

验证边界：本机协议探针不证明真实供应商模型；全量模型检测可能收费、需用户主动触发。实际云端、Win11、混合DPI未全面验证。

## 2026-11-10 完成证据

- 历史检索：新增AssistantStore.History，FTS5 trigram、一次性历史回填/增量触发器、默认关闭的SearchHistory、最多4片段/每段1400/历史4500字符，仍受引用8条和整体预算限制。来源时间/角色可查看；云端须实际payload审批。项目删除留下检索排除记录，防止旧项目会话变为全局泄漏。
- Regression RED：缺RecallHistoryAsync时新用例编译失败；实现后迁移回填、来源删除、项目隔离、工具排除、云端审批和发送量用例GREEN。全套1562/1562（218Core、209Infrastructure、375Windows、760UI）。日志history-final-tests.log。
- 真实隔离WPF探针history-ui-delivery.log全PASS：新增密钥实际弹窗、保存/读取、单个检测与全部检测成功失败并存、禁用开关、旧记录→FTS→实际localhost HTTP/SSE请求与引用保存。没有使用用户API钥匙。
- 实际切换悬浮球与轮盘全部5个子页，顶层重复3个标签移除；截图orb-merged-settings.png、assistant-key-editor.png、assistant-settings-connections.png。原控件及绑定保留。
- 作者自审完成：默认隐私、项目删除/源删除、过时检测、凭据存储、模型测试不改选择、保存时防重入、回填不阻塞UI线程。角色/Skill不增加权限。未进行外部模型测试，不宣称自然语言百分百召回或自动精确时间筛选。
- 已更新ai-assistant-guide.md，发布新独立1.4.40；保留现有配置/虚拟机/网络服务。不提交、不推送。

### 最终交付

1.4.40发布脚本完成，独立构建0警告0错误，发布阶段再次1562/1562通过，ZIP1429条目；主程序、App/Core/Infrastructure和指南与发布目录SHA256一致。

- EXE：`D:\FloatDesk\artifacts\ai-assistant-1.4.40\publish\win-x64\YueYuOrb.exe`
- ZIP：`D:\FloatDesk\artifacts\ai-assistant-1.4.40\YueYuOrb-1.4.40-win-x64-portable.zip`
- SHA256：`c55117fb846d9c048acadf4b6ed2129c5de73eccfb78ef7024603f1008e9c9a0`
- 日志：`artifacts/ai-assistant-evidence/publish-1.4.40.log`。
