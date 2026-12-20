# 全离线便携包（portable-offline）

独立的打包变体：把软件运行所需的全部环境打进同一个压缩包，目标机器**不需要预装 .NET、不需要联网**。

这条链路**不参与常规发布**：

- 不修改 `scripts/publish.ps1`、`installer/FloatDesk.iss`、`FloatDesk.sln` 的任何逻辑
- 产物只写入 `artifacts/portable-offline-<version>/`
- 不改变正式版 `artifacts/release-<version>/` 的内容
- 不提交、不推送，不影响分支发布流程

## 与常规便携包的区别

| 项 | 常规 portable.zip | 本包 |
|---|---|---|
| .NET 运行时 | 已自带（self-contained） | 同左 |
| WebView2 运行时 | 仅 `WebView2Loader.dll`（加载器） | **内置 fixed 内核**（免安装），另附离线安装器兜底 |
| VC++ / UCRT | 依赖系统 | **附带 VC++ 2015-2022 离线安装器**，缺失时自动安装 |
| 启动方式 | 直接运行 exe | 经 `Start.cmd` 启动，先做环境自检 |
| 文件完整性校验 | 无 | 关键运行时文件**大小指纹**比对 |
| 兼容模式 | 无 | `Start.cmd /safe`（关 R2R / 分层编译 / W^X） |
| 诊断 | 无 | `Diagnose.cmd` + `Start.cmd /trace` 宿主日志 |

所以：常规包本身已自带 .NET；本包解决的是"自带 .NET 之外仍会失败"的那部分原因。

## 构建

```powershell
# 首次：自动下载两个离线安装器到 artifacts/vendor（已 git-ignored）
.\packaging\portable-offline\build-portable-offline.ps1 -Version 1.4.53 -DownloadInstallers

# 复用已有安装器缓存重建
.\packaging\portable-offline\build-portable-offline.ps1 -Version 1.4.53

# 复用上一版发布产物，只重新组包（跳过编译）
.\packaging\portable-offline\build-portable-offline.ps1 -Version 1.4.53 -SkipBuild
```

参数：

- `-Version` 版本号，写入程序集元数据与包名
- `-OutputRoot` 自定义输出目录（默认 `artifacts/portable-offline-<version>`）
- `-WebView2Installer` / `-VcRedistInstaller` 指定本地安装器，跳过下载
- `-WebView2FixedSource` 指定内置 WebView2 内核目录；默认自动取本机
  `Microsoft\EdgeWebView\Application\<最新版本>`（含 `msedgewebview2.exe` 的目录）
- `-DownloadInstallers` 缺失时下载
- `-SkipBuild` 复用 `artifacts/release-<version>/publish/win-x64`
- `-NoZip` 只产出目录，不压缩

## 产物

```text
artifacts/portable-offline-<version>/
  YueYuOrb-<version>-offline-win-x64/        解压即用的程序目录
  YueYuOrb-<version>-offline-win-x64.zip     分发用压缩包
  SHA256SUMS.txt                             校验值
  build.log                                  本次编译输出
```

## 兼容性策略

针对 `0x80131506`（CLR 执行引擎内部错误）与 `0xc0000135`（找不到 DLL）两类现场故障：

1. **自带 .NET 桌面运行时**，`runtimeconfig.json` 为 `includedFrameworks`，不读取系统 .NET。
2. **不做 R2R 预编译**（`PublishReadyToRun=false`）：全部走目标机 JIT，避免预编译代码与目标 CPU 指令集不匹配。
3. **不裁剪、不单文件封装**：保持与已验证发布包一致的文件布局，便于定位问题。
4. **启动前指纹校验**：`runtime-sizes.txt` 记录 17 个关键运行时文件的字节数；大小不符即判定为截断或新旧混版，直接给出处理指引，而不是让程序崩在 CLR 里。
5. **C 运行时兜底**：系统缺 `ucrtbase.dll` / `vcruntime140.dll` / `msvcp140.dll` 时，调用随包 VC++ 离线安装器修复。
6. **兼容模式** `/safe`：`DOTNET_ReadyToRun=0`、`DOTNET_TieredCompilation=0`、`DOTNET_EnableWriteXorExecute=0`。
7. **宿主追踪** `/trace`：`COREHOST_TRACE=1` 输出 `corehost-trace.log`，用于定位加载阶段失败。

启动器实现说明：`Start.cmd` / `Diagnose.cmd` 只是 ASCII 批处理壳，真正逻辑在
`Start.ps1` / `Diagnose.ps1`。这样做的原因：cmd 在解析含中文的批处理时会按当前代码页
逐行解码，多字节 UTF-8 会把后续行切断（典型表现是一堆 "'xxx' 不是内部或外部命令"）。
PowerShell 侧统一用 `[Console]::WriteLine` 输出，避免 `Write-Host` 在不同宿主下
附加多余字符。`.ps1` 必须在打包时写成带 BOM 的 UTF-8，否则 PowerShell 5.1 会按 ANSI
解码导致中文和引号错乱——这一步由构建脚本自动完成。

## 体积构成

解压后约 1.70 GB、zip 约 838 MB，主要来自：

| 组成 | 约 |
|---|---|
| .NET 10 桌面运行时 + 应用（self-contained） | 935 MB |
| WebView2 fixed 内置内核（355 文件） | 742 MB |
| WebView2 离线安装器 | 215 MB |
| VC++ 离线安装器 | 25 MB |
| 分身 / 会话 / MCP 组件 | 520 MB |

如果只需要较小的分发包、并接受"首次启动安装一次 WebView2"，可以不内置内核重建：
删掉 `runtime/webview2/fixed` 后重新压缩即可，此时体积回到约 500 MB 量级。

## 启动器用法

```cmd
Start.cmd            正常启动（先自检，并观察前 8 秒是否稳定）
Start-Safe.cmd       兼容模式启动（关 R2R / 分层编译 / W^X）
Start.cmd /check     只自检，不启动
Start.cmd /safe      等价于 Start-Safe.cmd
Start.cmd /trace     启动并输出宿主加载日志
```

启动器会监视前 8 秒：若进程以 `0x80131506`、`0xC0000135`、`0xC0000005`、
`0xC0000409`、`0xC00000FD`、`0xC0000142`、`0xE0434352` 退出，自动用兼容模式
重试一次，并把结果写入 `last-launch.txt`。单实例交接（退出码 0）不会被误判。

## 分发注意

- 压缩包内**全部使用 ASCII 文件名**（`Start.cmd`、`README-OFFLINE.txt`、`POLICY-NOTES.txt`）。
  中文只出现在文件内容里。原因：zip 条目名在不同系统代码页下解码方式不一致，中文名在
  英文系统上解压容易乱码，而启动入口乱码会直接影响能不能用。
- 归档条目使用正斜杠分隔符：`System.IO.Compression.ZipFile.CreateFromDirectory` 在
  .NET Framework 下会写入反斜杠，第三方解压工具会当成一个超长文件名，因此改为手工
  逐文件写入 `YueYuOrb-<version>-offline-win-x64/<相对路径>`。

## 限制

- 仅 Windows 10 内部版本 19041+ / Windows 11，x64。不覆盖 Win7/8、32 位、ARM64。
  企业版 LTSC：2021（19044）可用，2019（17763）不可用。
- 安装器未做代码签名，SmartScreen 可能拦截；杀软也可能误报捆绑的 WebView2/VC++ 安装器。
- 桌面分身 / Hyper-V / 会话代理仍依赖系统组件与管理员权限，与本包无关。
- 指纹校验只能发现"大小变化"，同尺寸的极少数损坏无法识别；彻底校验请对 zip 比对 `SHA256SUMS.txt`。
- 安装器缓存位于 `artifacts/vendor/`（约 240 MB），已被 `.gitignore` 排除，不会进入仓库。
