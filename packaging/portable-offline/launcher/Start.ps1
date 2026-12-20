<#
    月语悬浮球 - 全离线便携版启动器
    启动前校验文件指纹、系统版本、C 运行时与 WebView2，再拉起主程序。
    参数：-Check 只自检  -Safe 兼容模式  -Trace 输出宿主加载日志
#>
[CmdletBinding()]
param(
    [switch]$Check,
    [switch]$Safe,
    [switch]$Trace,
    [switch]$Dump,
    [switch]$SoftwareRender,
    [Parameter(ValueFromRemainingArguments = $true)]
    [string[]]$AppArgs
)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
Set-Location -LiteralPath $root

$failures = New-Object System.Collections.Generic.List[string]

function Say {
    param([string]$Text = '')
    [Console]::WriteLine($Text)
}

Say ''
Say '==============================================='
Say '   月语悬浮球 - 全离线便携版'
Say '   自带 .NET 运行时，不需要预装 .NET'
Say '==============================================='
Say ''

# ---------------------------------------------------------------- 1. 文件指纹
Say '[1/4] 检查程序文件完整性...'
$sizeFile = Join-Path $root 'runtime-sizes.txt'
if (Test-Path -LiteralPath $sizeFile) {
    foreach ($line in (Get-Content -LiteralPath $sizeFile -Encoding UTF8)) {
        if ([string]::IsNullOrWhiteSpace($line)) { continue }
        $parts = $line.Split('|')
        if ($parts.Count -lt 2) { continue }
        $name = $parts[0]
        $expected = [int64]$parts[1]
        $path = Join-Path $root $name
        if (-not (Test-Path -LiteralPath $path)) {
            Say "      [缺失] $name"
            $failures.Add($name)
            continue
        }
        $actual = (Get-Item -LiteralPath $path).Length
        if ($actual -ne $expected) {
            Say "      [大小不符] $name  实际 $actual / 应为 $expected"
            $failures.Add($name)
        }
    }
}
else {
    Say '      找不到 runtime-sizes.txt，跳过指纹核对。'
}

if ($failures.Count -gt 0) {
    Say ''
    Say '      文件不完整，或与出厂指纹不一致。'
    Say ''
    Say '  这是 0x80131506（CLR 执行引擎内部错误）最常见的原因：'
    Say '  DLL 被截断、被杀毒软件改动，或把新版本覆盖解压到了旧目录。'
    Say ''
    Say '  处理办法：'
    Say '  1) 删除当前解压目录；'
    Say '  2) 把压缩包重新解压到一个全新的空目录（不要覆盖旧目录）；'
    Say '  3) 若仍失败，运行 Diagnose.cmd 并把输出发给开发者。'
    if (-not $Check) { [void](Read-Host '按回车键退出') }
    exit 1
}
Say '      正常：核心文件齐全且指纹一致。'

# ---------------------------------------------------------------- 2. 系统版本
Say '[2/4] 检查系统版本...'
$buildNumber = 0
try {
    $buildNumber = [int](Get-ItemProperty -LiteralPath 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion' -Name CurrentBuildNumber -ErrorAction Stop).CurrentBuildNumber
}
catch {
    $buildNumber = 0
}
if ($buildNumber -lt 19041) {
    Say "      当前 Windows 内部版本 $buildNumber，低于本程序要求的 19041。"
    Say ''
    Say '  需要 Windows 10 版本 2004 及以上，或 Windows 11（仅 64 位）。'
    Say '  这是 .NET 10 与 WPF 的硬性前提，任何开关都无法绕过。'
    if (-not $Check) { [void](Read-Host '按回车键退出') }
    exit 1
}
Say "      正常：系统内部版本 $buildNumber。"

# ---------------------------------------------------------------- 3. C 运行时
Say '[3/4] 检查 C 运行时组件...'
$crtFiles = @('ucrtbase.dll', 'vcruntime140.dll', 'msvcp140.dll')
$crtMissing = @($crtFiles | Where-Object {
        -not (Test-Path -LiteralPath (Join-Path $env:SystemRoot "System32\$_"))
    })

if ($crtMissing.Count -eq 0) {
    Say '      正常。'
}
else {
    Say ('      缺少：' + ($crtMissing -join '、'))
    Say '      这是精简版系统上启动即崩（0xc0000135）的常见原因。'
    $vcInstaller = Join-Path $root 'runtime\vcredist\VC_redist.x64.exe'
    if (-not (Test-Path -LiteralPath $vcInstaller)) {
        Say '      随包未找到 VC++ 运行库安装器，若启动失败请手动安装 VC++ 2015-2022 x64。'
    }
    else {
        Say '      正在安装微软官方 VC++ 运行库（会请求一次管理员授权）...'
        try {
            Start-Process -FilePath $vcInstaller `
                -ArgumentList '/install', '/quiet', '/norestart' `
                -Wait | Out-Null
            $crtMissing = @($crtFiles | Where-Object {
                    -not (Test-Path -LiteralPath (Join-Path $env:SystemRoot "System32\$_"))
                })
            if ($crtMissing.Count -eq 0) {
                Say '      安装完成。'
            }
            else {
                Say '      安装后仍缺少组件（可能取消了授权）。请手动运行 runtime\vcredist\VC_redist.x64.exe。'
            }
        }
        catch {
            Say "      安装失败：$($_.Exception.Message)"
        }
    }
}

# ---------------------------------------------------------------- 4. WebView2
Say '[4/4] 检查 WebView2 运行时...'
$wv2Keys = @(
    'HKCU:\Software\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}',
    'HKLM:\SOFTWARE\WOW6432Node\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}',
    'HKLM:\SOFTWARE\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}'
)
$systemWv2 = $null
foreach ($key in $wv2Keys) {
    try {
        $value = (Get-ItemProperty -LiteralPath $key -Name pv -ErrorAction Stop).pv
    }
    catch {
        $value = $null
    }
    if ($value) {
        $systemWv2 = $value
        break
    }
}

$fixedRuntime = Join-Path $root 'runtime\webview2\fixed'
$fixedExe = Join-Path $fixedRuntime 'msedgewebview2.exe'
$fixedVersion = $null
if (Test-Path -LiteralPath $fixedExe) {
    $fixedVersion = (Get-Item -LiteralPath $fixedExe).VersionInfo.ProductVersion
}

function Test-AtLeast([string]$Left, [string]$Right) {
    if ([string]::IsNullOrWhiteSpace($Left) -or [string]::IsNullOrWhiteSpace($Right)) { return $false }
    try { return ([version]$Left -ge [version]$Right) } catch { return $false }
}

# 始终用较新的那个：强制降级到包内旧内核会让新 SDK 的浏览器功能异常。
if ($fixedVersion -and $systemWv2 -and (Test-AtLeast $systemWv2 $fixedVersion)) {
    Say "      使用系统已安装的 WebView2 $systemWv2（不低于内置 $fixedVersion）。"
}
elseif ($fixedVersion) {
    $env:WEBVIEW2_BROWSER_EXECUTABLE_FOLDER = $fixedRuntime
    if ($systemWv2) {
        Say "      使用随包内置内核 $fixedVersion（系统 $systemWv2 较旧）。"
    }
    else {
        Say "      使用随包内置内核 $fixedVersion（免安装、不写系统）。"
    }
}
elseif ($systemWv2) {
    Say "      使用系统已安装的 WebView2 $systemWv2。"
}
else {
    $wv2Installer = Join-Path $root 'runtime\webview2\MicrosoftEdgeWebView2RuntimeInstallerX64.exe'
    if (Test-Path -LiteralPath $wv2Installer) {
        Say '      未安装，正在静默安装（仅当前用户，不需要管理员，约 1-3 分钟）...'
        try {
            Start-Process -FilePath $wv2Installer -ArgumentList '/silent', '/install' -Wait | Out-Null
        }
        catch {
            Say "      安装调用失败：$($_.Exception.Message)"
        }
        Say '      安装已结束。若悬浮浏览器仍不可用，其余功能不受影响。'
    }
    else {
        Say '      随包未找到 WebView2 内核或安装器，悬浮浏览器与 AI 网页可能不可用。'
        Say '      其余功能（悬浮球、笔记、截图、翻译、亮度）不受影响。'
    }
}

# ---------------------------------------------------------------- 启动
Say ''
$env:DOTNET_MULTILEVEL_LOOKUP = '0'
if ($Safe) {
    $env:DOTNET_ReadyToRun = '0'
    $env:DOTNET_TieredCompilation = '0'
    $env:DOTNET_EnableWriteXorExecute = '0'
    Say '      兼容模式：已禁用 R2R 预编译、分层编译与 W^X。'
}
if ($Trace) {
    $env:COREHOST_TRACE = '1'
    $env:COREHOST_TRACEFILE = (Join-Path $root 'corehost-trace.log')
    $env:COREHOST_TRACE_VERBOSITY = '4'
    Say "      诊断模式：宿主加载日志写入 $(Join-Path $root 'corehost-trace.log')。"
}
if ($Dump) {
    # 由 CLR 自身的 createdump 捕获，能覆盖托管未处理异常与原生崩溃。
    $crashDir = Join-Path $root 'crashes'
    New-Item -ItemType Directory -Force -Path $crashDir | Out-Null
    $env:DOTNET_DbgEnableMiniDump = '1'
    $env:DOTNET_DbgMiniDumpType = '4'
    $env:DOTNET_DbgMiniDumpName = (Join-Path $crashDir 'crash.%p.dmp')
    Say "      转储模式：崩溃时会把 dump 写入 $crashDir"
}

if ($Check) {
    Say '自检完成，未启动程序。'
    exit 0
}

# WPF 软件渲染：只对本次启动生效，退出前恢复原值。用于排除显卡驱动/D3D 因素。
$avalonKey = 'HKCU:\SOFTWARE\Microsoft\Avalon.Graphics'
$script:previousHwAcceleration = $null
$script:hadHwAcceleration = $false

function Enable-SoftwareRender {
    try {
        if (Test-Path -LiteralPath $avalonKey) {
            $existing = Get-ItemProperty -LiteralPath $avalonKey -Name DisableHWAcceleration -ErrorAction SilentlyContinue
            if ($null -ne $existing -and $null -ne $existing.DisableHWAcceleration) {
                $script:previousHwAcceleration = $existing.DisableHWAcceleration
                $script:hadHwAcceleration = $true
            }
        }
        else {
            New-Item -Path $avalonKey -Force | Out-Null
        }
        Set-ItemProperty -LiteralPath $avalonKey -Name DisableHWAcceleration -Value 1 -Type DWord
        Say '      软件渲染模式：本次启动强制 WPF 软件渲染，退出后自动还原。'
    }
    catch {
        Say "      无法设置软件渲染：$($_.Exception.Message)"
    }
}

function Restore-SoftwareRender {
    if (-not $SoftwareRender) { return }
    try {
        if ($script:hadHwAcceleration) {
            Set-ItemProperty -LiteralPath $avalonKey -Name DisableHWAcceleration -Value $script:previousHwAcceleration -Type DWord
        }
        else {
            Remove-ItemProperty -LiteralPath $avalonKey -Name DisableHWAcceleration -ErrorAction SilentlyContinue
        }
    }
    catch {
        # 还原失败不影响本次启动结果
    }
}

if ($SoftwareRender) { Enable-SoftwareRender }

Say '启动月语悬浮球...'
$exe = Join-Path $root 'YueYuOrb.exe'
$startArgs = @{
    FilePath         = $exe
    WorkingDirectory = $root
}
if ($AppArgs -and $AppArgs.Count -gt 0) {
    $startArgs['ArgumentList'] = $AppArgs
}

# 已知的致命退出码：CLR 执行引擎内部错误、缺 DLL、访问冲突、栈溢出、栈缓冲溢出、未处理托管异常
$fatalCodes = @(0x80131506, 0xC0000135, 0xC0000005, 0xC0000409, 0xC00000FD, 0xC0000142, 0xE0434352)
$logPath = Join-Path $root 'last-launch.txt'

function Start-App {
    Start-Process @startArgs -PassThru
}

$process = Start-App
Say '      正在确认启动状态（约 8 秒）...'
if (-not $process.WaitForExit(8000)) {
    Restore-SoftwareRender
    exit 0
}

$code = $process.ExitCode
if ($code -eq 0) {
    # 单实例交接或用户主动退出，属于正常结束
    Restore-SoftwareRender
    exit 0
}

$raw = $code -band 0xFFFFFFFF
if ($Safe -or $SoftwareRender -or ($fatalCodes -notcontains $raw)) {
    Say ("      程序以 0x{0:X8} 退出。" -f $raw)
    "exit=0x{0:X8} safe={1} softwarerender={2} at={3}" -f $raw, $Safe, $SoftwareRender, (Get-Date -Format 's') |
        Set-Content -LiteralPath $logPath -Encoding UTF8
    Restore-SoftwareRender
    exit 1
}

Say ("      检测到启动崩溃：0x{0:X8}" -f $raw)
Say '      正在自动切换兼容模式重试（关闭 R2R、分层编译与 W^X）...'
$env:DOTNET_ReadyToRun = '0'
$env:DOTNET_TieredCompilation = '0'
$env:DOTNET_EnableWriteXorExecute = '0'

$retry = Start-App
if (-not $retry.WaitForExit(8000)) {
    Say '      兼容模式启动成功。以后可直接双击 Start-Safe.cmd 启动。'
    "exit=0x{0:X8} retry-safe=ok at={1}" -f $raw, (Get-Date -Format 's') |
        Set-Content -LiteralPath $logPath -Encoding UTF8
    Restore-SoftwareRender
    exit 0
}

$retryCode = $retry.ExitCode -band 0xFFFFFFFF
Say ("      兼容模式下仍以 0x{0:X8} 退出。" -f $retryCode)
Say '      请依次尝试：Start-Safe.cmd、Start-Software.cmd，然后运行 Diagnose.cmd。'
"exit=0x{0:X8} retry-safe=0x{1:X8} at={2}" -f $raw, $retryCode, (Get-Date -Format 's') |
    Set-Content -LiteralPath $logPath -Encoding UTF8
Restore-SoftwareRender
if (-not $Check) { [void](Read-Host '按回车键退出') }
exit 1
