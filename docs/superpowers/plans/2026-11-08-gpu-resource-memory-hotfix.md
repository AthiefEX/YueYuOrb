# GPU 共享下 CPU / 内存修改修复

日期：2026-11-08。当前模型实现、验证和审查；不提交、不推送 GitHub。

## 原因与处理

用户截图中 Set-VM 提示 GPU 分区与动态内存范围冲突。真实 VM
8f10b015-1df9-4682-8a18-a32d76d9f119 已关机，有 1 个 GPU 分区；
原配置 4 CPU、4096 MiB，动态内存开启，最小 512 MiB、最大 1 TiB。

资源应用检测 GPU 分区，在同一次 Set-VM 操作中应用 CPU、启动容量与
StaticMemory，避免只修改启动容量而保留不兼容的动态模式。无 GPU 时不
传入固定模式，保持原动态内存配置。成功后校验 CPU、容量及 GPU 固定模式，
界面明确显示固定内存。失败恢复原 CPU、容量；GPU VM 保持兼容的固定模式，
不恢复原先不兼容的动态模式。回退失败保留原错误与回退错误，避免误报成功。

## 验证

- [x] 新回归测试先失败（缺少 GPU 检测），修复后资源测试 9/9 通过。
- [x] 真实目标应用 4 CPU / 8192 MiB 成功，DynamicMemoryEnabled=False。
- [x] 同一已关机 GPU VM 改为 6 CPU / 6144 MiB 成功，再恢复用户请求的
  4 CPU / 8192 MiB，全部通过实际生产入口读回。未启动或删除用户 VM。
- [x] 临时无磁盘非 GPU VM：2 CPU / 2 GiB 改为 3 CPU / 3 GiB，动态内存
  仍开启，512 MiB / 4 GiB 上下限保持。按本次创建的 ID 与名称校验后删除。
- [x] 初次非 GPU 外部读回误用了同进程缓存的 Get-VMMemory 对象；全新
  Windows PowerShell 进程读回确认实际配置正确。没有据此修改生产实现。
- [x] 完整 Release：Core 204、Infrastructure 143、UI 714、Windows 256，
  总计 1317/1317 通过。Release 构建 0 警告、0 错误。

仍未实测：真实 Hyper-V 部分写入故障及回退失败注入、Windows 11。没有为本次
修复重启来宾或主机，也没有改动磁盘、网络、共享或 GPU 适配器。

## 交付

1.4.14 自包含程序与便携 ZIP 位于 `artifacts/gpu-memory-fix`。发布程序真实
启动、打开设置、第二实例退出正常。ZIP 1401 项，主程序、Windows 组件、
认证客户端及修复说明与发布目录内容哈希一致。

ZIP SHA256：`8e9a36766f591f8217eba7e048f38e2716073419af7be292412c9e0d5abead6b`。
