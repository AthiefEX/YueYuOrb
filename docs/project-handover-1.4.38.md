# 月语1.4.38助手多连接测试版交接

日期2026-11-10，仓库D:/FloatDesk，分支feat/settings-visual-redesign，HEAD18632bd。大量既有dirty需保留，不reset或git add -A；本次未提交/推送/安装服务。

## 新功能

- 助手连接档案：名称、接口、模型、独立启停；同一端点多把密钥按档案ID+端点DPAPI隔离。原有chat单密钥兼容显示“原有连接”，不迁移用户秘密。
- 保存后自动GET models、模型下拉和独立手填ID、最小真实请求测试；列表不代表可用，聊天测试不代表联网/工具能力。当前聊天/搜索独立选连接，禁用不回退。
- web_search调用独立模型，仅送query且按次确认实际接收方/负载；不送完整历史，不开放操作工具。支持citations/url_citation/正文HTTPS来源并显示可打开链接；没有来源明确提示，不伪称已核实。
- 窗口标题、助手/用户消息名称自定义，沿用置顶开关。名称不修改消息协议role或任务权限。
- 档案变更取消活动请求，取消工具保留未知结果回执；拒绝搜索有失败回执。模型发现迟到结果被拒绝，模型缓存保留；现有下拉模板不支持编辑，因此单列真实TextBox。

主要实现：Core/Assistant/AssistantSettings.cs；Windows/Assistant/AssistantCredentialStore.cs；Infrastructure/Assistant/AssistantModelCatalog.cs、AssistantProfileCredentials.cs、AssistantSearchService.cs；App/Views/SettingsWindow.AssistantConnections.cs；现有Runtime、ViewModel和AssistantWindow接线。

## 产物与证据

程序：D:/FloatDesk/artifacts/ai-assistant-1.4.38/publish/win-x64/YueYuOrb.exe
便携包：D:/FloatDesk/artifacts/ai-assistant-1.4.38/YueYuOrb-1.4.38-win-x64-portable.zip
ZIP SHA256：06a64be33e527125487c0ac29e818af6a1e0986f503ddf4d0dd2fff20c83fafd

最终完整Release1544/1544（218/193/375/758），0警告0错误。最终日志artifacts/ai-assistant-evidence/publish-1.4.38-final.log。真实assistant-ui探针验证合成多密钥→localhost GET模型列表→POST所选模型、独立选择/禁用无回退、真实手填、名称/置顶及原有窗口透明度。ZIP1413条目/293678931字节，与发布目录关键文件哈希一致，无用户数据/密钥/音频/VM磁盘。

初次全量旧临时exe清理用例出现文件占用，单独和最终全量通过，未改该用例。真实云供应商/联网能力、Win11/混合DPI未实测，不以本地协议证明云端已通。原网络加速服务授权版本限制仍在，未重装或改证书。

下一步使用者在设置密码框自行填写服务密钥，保存发现、选择/测试模型再用于聊天或搜索。可用模型列表与联网模型实际能力由服务决定。指南docs/ai-assistant-guide.md，计划docs/superpowers/plans/2026-11-10-assistant-connections.md。
