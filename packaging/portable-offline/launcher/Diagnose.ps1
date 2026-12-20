<#
    月语悬浮球 - 环境诊断
    只读：收集系统版本、运行时文件、C 运行时、WebView2、指纹核对与最近崩溃事件。
#>
[CmdletBinding()]
param()

$ErrorActionPreference = 'Continue'
$root = $PSScriptRoot
Set-Location -LiteralPath $root

function Say {
    param([string]$Text = '')
    [Console]::WriteLine($Text)
}

Say ''
Say '月语悬浮球 环境诊断'
Say '================================================'
Say "时间: $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')"
Say "目录: $root"
Say ''

Say '[系统]'
$os = Get-CimInstance -ClassName Win32_OperatingSystem -ErrorAction SilentlyContinue
if ($os) {
    Say "  产品: $($os.Caption)"
    Say "  版本: $($os.Version)  内部版本: $($os.BuildNumber)"
    Say "  OS 架构: $($os.OSArchitecture)"
}
else {
    try {
        $cv = Get-ItemProperty -LiteralPath 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion'
        Say "  产品: $($cv.ProductName)"
        Say "  内部版本: $($cv.CurrentBuildNumber)"
    }
    catch {
        Say '  无法读取系统信息。'
    }
}
Say "  进程架构: $env:PROCESSOR_ARCHITECTURE"
try {
    $cv = Get-ItemProperty -LiteralPath 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion'
    $ubr = [int]$cv.UBR
    Say "  版本名: $($cv.DisplayVersion)  补丁级别: $($cv.CurrentBuildNumber).$ubr"
    if ($ubr -lt 3000) {
        Say "  提示: 累积更新较旧。.NET 在旧补丁级别上更容易出现 CLR 初始化异常，"
        Say "        建议安装该版本最新的累积更新后再试。"
    }
}
catch {
    Say '  无法读取补丁级别。'
}
Say ''

Say '[自带 .NET 运行时]'
foreach ($file in @('coreclr.dll', 'clrjit.dll', 'hostfxr.dll', 'hostpolicy.dll', 'System.Private.CoreLib.dll', 'PresentationFramework.dll', 'PresentationCore.dll', 'PresentationNative_cor3.dll', 'wpfgfx_cor3.dll')) {
    $path = Join-Path $root $file
    if (Test-Path -LiteralPath $path) {
        $size = (Get-Item -LiteralPath $path).Length
        Say ("  存在  {0}  ({1:N0} 字节)" -f $file, $size)
    }
    else {
        Say "  缺失  $file"
    }
}
$runtimeConfig = Join-Path $root 'YueYuOrb.runtimeconfig.json'
if ((Test-Path -LiteralPath $runtimeConfig) -and
    (Select-String -LiteralPath $runtimeConfig -Pattern 'includedFrameworks' -Quiet)) {
    Say '  模式: 自带运行时 self-contained（不查系统 .NET）'
}
else {
    Say '  模式: 未确认自包含！runtimeconfig.json 可能不是 includedFrameworks。'
}
Say ''

Say '[C 运行时]'
foreach ($file in @('ucrtbase.dll', 'vcruntime140.dll', 'vcruntime140_1.dll', 'msvcp140.dll')) {
    $path = Join-Path $env:SystemRoot "System32\$file"
    if (Test-Path -LiteralPath $path) {
        Say "  存在  $file"
    }
    else {
        Say "  缺失  $file"
    }
}
Say ''

Say '[WebView2]'
$fixedRuntime = Join-Path $root 'runtime\webview2\fixed'
if (Test-Path -LiteralPath (Join-Path $fixedRuntime 'msedgewebview2.exe')) {
    $exe = Join-Path $fixedRuntime 'msedgewebview2.exe'
    Say "  内置内核: 存在（$((Get-Item -LiteralPath $exe).VersionInfo.ProductVersion)）"
}
else {
    Say '  内置内核: 不存在'
}
$wv2Keys = @(
    'HKCU:\Software\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}',
    'HKLM:\SOFTWARE\WOW6432Node\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}',
    'HKLM:\SOFTWARE\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}'
)
$wv2Version = $null
foreach ($key in $wv2Keys) {
    try { $wv2Version = (Get-ItemProperty -LiteralPath $key -Name pv -ErrorAction Stop).pv } catch { $wv2Version = $null }
    if ($wv2Version) { break }
}
if ($wv2Version) { Say "  系统安装: $wv2Version" } else { Say '  系统安装: 未安装' }
Say ''

Say '[文件指纹核对]'
$sizeFile = Join-Path $root 'runtime-sizes.txt'
$bad = 0
if (Test-Path -LiteralPath $sizeFile) {
    foreach ($line in (Get-Content -LiteralPath $sizeFile -Encoding UTF8)) {
        if ([string]::IsNullOrWhiteSpace($line)) { continue }
        $parts = $line.Split('|')
        if ($parts.Count -lt 2) { continue }
        $name = $parts[0]
        $expected = [int64]$parts[1]
        $path = Join-Path $root $name
        if (-not (Test-Path -LiteralPath $path)) {
            Say "  缺失  $name"
            $bad++
            continue
        }
        $actual = (Get-Item -LiteralPath $path).Length
        if ($actual -ne $expected) {
            Say "  大小不符  $name  实际 $actual / 应为 $expected"
            $bad++
        }
    }
    if ($bad -eq 0) { Say '  全部一致。' }
    else { Say "  异常 $bad 项：文件可能被截断、被安全软件改动，或新旧版本混用。" }
}
else {
    Say '  缺少 runtime-sizes.txt，跳过。'
}
Say ''

Say '[最近的崩溃记录]'
try {
    $records = Get-WinEvent -FilterHashtable @{ LogName = 'Application'; Id = 1000 } -MaxEvents 60 -ErrorAction Stop |
        Where-Object { $_.Message -like '*YueYuOrb*' } |
        Select-Object -First 5
}
catch {
    $records = @()
    Say '  无法读取事件日志（可能需要管理员权限）。'
}

if ($records -and $records.Count -gt 0) {
    $eventDump = New-Object System.Collections.Generic.List[string]
    foreach ($record in $records) {
        $message = $record.Message
        $eventDump.Add('----- ' + $record.TimeCreated.ToString('yyyy-MM-dd HH:mm:ss') + ' -----')
        $eventDump.Add($message)

        $code = [regex]::Match($message, '异常代码\s*[:：]\s*(0x[0-9a-fA-F]+)')
        $module = [regex]::Match($message, '错误模块名称\s*[:：]\s*([^，,\r\n]+)')
        $moduleVersion = [regex]::Match($message, '错误模块名称[^\r\n]*?版本\s*[:：]\s*([0-9.]+)')
        $offset = [regex]::Match($message, '错误偏移量\s*[:：]\s*(0x[0-9a-fA-F]+)')
        $appVersion = [regex]::Match($message, '错误应用程序名称[^\r\n]*?版本\s*[:：]\s*([0-9.]+)')

        Say "  时间: $($record.TimeCreated.ToString('yyyy-MM-dd HH:mm:ss'))"
        if ($code.Success) { Say "    异常代码: $($code.Groups[1].Value)" }
        if ($module.Success) {
            $line = "    错误模块: $($module.Groups[1].Value.Trim())"
            if ($moduleVersion.Success) { $line += " ($($moduleVersion.Groups[1].Value))" }
            Say $line
        }
        if ($offset.Success) { Say "    错误偏移: $($offset.Groups[1].Value)" }
        if ($appVersion.Success) { Say "    程序版本: $($appVersion.Groups[1].Value)" }
    }
    $eventFile = Join-Path $root 'diagnose-events.txt'
    $eventDump | Set-Content -LiteralPath $eventFile -Encoding UTF8
    Say ''
    Say "  完整事件原文已保存: $eventFile"
}
elseif ($records) {
    Say '  未发现 YueYuOrb 相关记录。'
}
Say ''

Say '[目录概况]'
$files = Get-ChildItem -LiteralPath $root -Recurse -File -ErrorAction SilentlyContinue
$total = ($files | Measure-Object -Property Length -Sum).Sum
Say ("  文件总数: {0}  合计 {1:N0} MB" -f $files.Count, ($total / 1MB))
Say ''

Say '诊断完成。若仍崩溃，请把本窗口截图或全文发给开发者。'
Say ''
[void](Read-Host '按回车键退出')
