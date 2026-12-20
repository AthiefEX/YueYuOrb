#Requires -Version 5.1
<#
.SYNOPSIS
    Builds a fully offline portable bundle of YueYuOrb (self-contained .NET + WebView2 + VC++).

.DESCRIPTION
    This is a standalone packaging path. It does not touch scripts/publish.ps1, the
    installer, or the normal release artifacts. Output goes to
    artifacts/portable-offline-<version> only.

    The bundle contains:
      - self-contained .NET 10 desktop runtime (coreclr / hostfxr / WPF assemblies)
      - WebView2 Evergreen Standalone Installer (x64, offline, ~215 MB)
      - VC++ 2015-2022 Redistributable (x64, offline, ~25 MB) as UCRT fallback
      - Start.cmd launcher that validates files, OS build and runtimes before launch

.PARAMETER Version
    Product version stamped into the bundle name and assembly metadata.

.PARAMETER OutputRoot
    Optional output directory. Defaults to artifacts/portable-offline-<version>.

.PARAMETER SkipBuild
    Reuse an existing publish folder (artifacts/release-<version>/publish/win-x64)
    instead of rebuilding from source.

.PARAMETER DownloadInstallers
    Download the WebView2 and VC++ offline installers into artifacts/vendor if absent.

.PARAMETER NoZip
    Stage the bundle folder only; skip archive creation.
#>
param(
    [string]$Version = '1.4.53',
    [string]$OutputRoot = '',
    [string]$WebView2Installer = '',
    [string]$VcRedistInstaller = '',
    [string]$WebView2FixedSource = '',
    [switch]$SkipWebView2Fixed,
    [switch]$SkipBuild,
    [switch]$DownloadInstallers,
    [switch]$NoZip
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$packageDir = $PSScriptRoot
$root = Split-Path -Parent (Split-Path -Parent $packageDir)
$vendorDir = Join-Path $root 'artifacts/vendor'
$webView2Vendor = Join-Path $vendorDir 'webview2/MicrosoftEdgeWebView2RuntimeInstallerX64.exe'
$vcRedistVendor = Join-Path $vendorDir 'vcredist/VC_redist.x64.exe'
$webView2Url = 'https://go.microsoft.com/fwlink/p/?LinkId=2124701'
$vcRedistUrl = 'https://aka.ms/vs/17/release/vc_redist.x64.exe'

$outputDirectory = if ([string]::IsNullOrWhiteSpace($OutputRoot)) {
    Join-Path $root "artifacts/portable-offline-$Version"
} elseif ([System.IO.Path]::IsPathRooted($OutputRoot)) {
    $OutputRoot
} else {
    Join-Path $root $OutputRoot
}

$bundleName = "YueYuOrb-$Version-offline-win-x64"
$bundleDirectory = Join-Path $outputDirectory $bundleName
$buildDirectory = Join-Path $outputDirectory 'build'
$zipPath = Join-Path $outputDirectory "$bundleName.zip"
$hashPath = Join-Path $outputDirectory 'SHA256SUMS.txt'
$logPath = Join-Path $outputDirectory 'build.log'
$buildArguments = @(
    '-p:UseArtifactsOutput=true',
    "-p:ArtifactsPath=$buildDirectory"
)

$resolvedRoot = [System.IO.Path]::GetFullPath($root)
$resolvedOutput = [System.IO.Path]::GetFullPath($outputDirectory)
if (-not $resolvedOutput.StartsWith(
        $resolvedRoot + [System.IO.Path]::DirectorySeparatorChar,
        [StringComparison]::OrdinalIgnoreCase)) {
    throw "Output path escaped the repository: $resolvedOutput"
}

function Write-Step([string]$Message) {
    Write-Host ''
    Write-Host "== $Message" -ForegroundColor Cyan
}

function Resolve-Installer([string]$Explicit, [string]$VendorPath, [string]$FallbackName) {
    if (-not [string]::IsNullOrWhiteSpace($Explicit)) {
        if (-not (Test-Path -LiteralPath $Explicit)) {
            throw "Installer not found: $Explicit"
        }
        return (Resolve-Path -LiteralPath $Explicit).Path
    }
    if (Test-Path -LiteralPath $VendorPath) { return $VendorPath }
    return $null
}

if (Test-Path -LiteralPath $outputDirectory) {
    try {
        Remove-Item -LiteralPath $outputDirectory -Recurse -Force -ErrorAction Stop
    }
    catch {
        # Locked by a previous build or a file handle; move it aside instead of failing.
        $quarantine = "$outputDirectory.stale-$(Get-Date -Format 'yyyyMMddHHmmss')"
        Move-Item -LiteralPath $outputDirectory -Destination $quarantine -Force
        Write-Warning "Previous output could not be deleted and was moved to $quarantine"
    }
}
New-Item -ItemType Directory -Force -Path $outputDirectory | Out-Null
New-Item -ItemType Directory -Force -Path $bundleDirectory | Out-Null

$webView2Path = Resolve-Installer $WebView2Installer $webView2Vendor 'MicrosoftEdgeWebView2RuntimeInstallerX64.exe'
$vcRedistPath = Resolve-Installer $VcRedistInstaller $vcRedistVendor 'VC_redist.x64.exe'

function Invoke-OfflineDownload([string]$Uri, [string]$Destination, [int]$MinimumBytes) {
    $directory = Split-Path -Parent $Destination
    New-Item -ItemType Directory -Force -Path $directory | Out-Null
    $temporary = "$Destination.download"
    if (Test-Path -LiteralPath $temporary) { Remove-Item -LiteralPath $temporary -Force }
    try {
        Invoke-WebRequest -Uri $Uri -OutFile $temporary -UseBasicParsing
        $size = (Get-Item -LiteralPath $temporary).Length
        if ($size -lt $MinimumBytes) {
            throw "Downloaded file is truncated: $size bytes (expected at least $MinimumBytes)."
        }
        Move-Item -LiteralPath $temporary -Destination $Destination -Force
    }
    finally {
        if (Test-Path -LiteralPath $temporary) { Remove-Item -LiteralPath $temporary -Force }
    }
}

if ($DownloadInstallers) {
    if (-not $webView2Path) {
        Write-Step 'Downloading WebView2 offline installer (~215 MB)'
        Invoke-OfflineDownload $webView2Url $webView2Vendor 200000000
        $webView2Path = $webView2Vendor
    }
    if (-not $vcRedistPath) {
        Write-Step 'Downloading VC++ redistributable (~25 MB)'
        Invoke-OfflineDownload $vcRedistUrl $vcRedistVendor 20000000
        $vcRedistPath = $vcRedistVendor
    }
}

if (-not $webView2Path) {
    throw 'WebView2 installer missing. Pass -WebView2Installer <path> or -DownloadInstallers.'
}
if (-not $vcRedistPath) {
    throw 'VC++ redistributable missing. Pass -VcRedistInstaller <path> or -DownloadInstallers.'
}

# Guard against truncated downloads staged in the vendor cache.
if ((Get-Item -LiteralPath $webView2Path).Length -lt 200000000) {
    throw "WebView2 installer looks truncated: $webView2Path. Delete it and re-run with -DownloadInstallers."
}
if ((Get-Item -LiteralPath $vcRedistPath).Length -lt 20000000) {
    throw "VC++ redistributable looks truncated: $vcRedistPath. Delete it and re-run with -DownloadInstallers."
}

Push-Location $root
try {
    if ($SkipBuild) {
        Write-Step "Reusing publish output for $Version"
        $source = Join-Path $root "artifacts/release-$Version/publish/win-x64"
        if (-not (Test-Path -LiteralPath $source)) {
            throw "Source publish folder not found: $source"
        }
        Copy-Item -Path (Join-Path $source '*') -Destination $bundleDirectory -Recurse -Force
    }
    else {
        Write-Step 'Restoring, building and publishing (self-contained)'
        $transcript = Join-Path $outputDirectory 'build.log'
        & {
            dotnet restore FloatDesk.sln --locked-mode -p:NuGetAudit=false @buildArguments
            if ($LASTEXITCODE -ne 0) { throw 'Locked restore failed.' }

            dotnet build FloatDesk.sln -c Release --no-restore @buildArguments
            if ($LASTEXITCODE -ne 0) { throw 'Release build failed.' }

            $publishCommon = @(
                '-c', 'Release', '-r', 'win-x64', '--self-contained', 'true', '--no-restore',
                '-p:PublishTrimmed=false', '-p:NuGetAudit=false',
                '-p:PublishReadyToRun=false',
                "-p:Version=$Version"
            )

            dotnet publish src/FloatDesk.App/FloatDesk.App.csproj @publishCommon `
                -p:PublishSingleFile=false -o $bundleDirectory @buildArguments
            if ($LASTEXITCODE -ne 0) { throw 'App publish failed.' }

            dotnet publish src/FloatDesk.SessionAgent/FloatDesk.SessionAgent.csproj @publishCommon `
                -p:PublishSingleFile=false -o (Join-Path $bundleDirectory 'desktop-sessions/agent') @buildArguments
            if ($LASTEXITCODE -ne 0) { throw 'Session agent publish failed.' }

            dotnet publish src/FloatDesk.SessionClient/FloatDesk.SessionClient.csproj @publishCommon `
                -p:PublishSingleFile=false -o (Join-Path $bundleDirectory 'desktop-sessions/client') @buildArguments
            if ($LASTEXITCODE -ne 0) { throw 'Session client publish failed.' }

            dotnet publish src/FloatDesk.SessionBroker/FloatDesk.SessionBroker.csproj @publishCommon `
                -p:PublishSingleFile=true -o (Join-Path $bundleDirectory 'desktop-sessions/broker') @buildArguments
            if ($LASTEXITCODE -ne 0) { throw 'Session broker publish failed.' }

            dotnet publish src/FloatDesk.McpServer/FloatDesk.McpServer.csproj @publishCommon `
                -p:PublishSingleFile=false -o (Join-Path $bundleDirectory 'desktop-sessions/mcp') @buildArguments
            if ($LASTEXITCODE -ne 0) { throw 'MCP server publish failed.' }
        } 2>&1 | Tee-Object -FilePath $transcript
    }

    Write-Step 'Staging launcher, docs and offline installers'
    Copy-Item -Path (Join-Path $packageDir 'launcher/*') -Destination $bundleDirectory -Force

    # Windows PowerShell 5.1 decodes .ps1 by BOM; without it Chinese text mangles at parse time.
    $utf8Bom = New-Object System.Text.UTF8Encoding($true)
    Get-ChildItem -LiteralPath $bundleDirectory -Filter '*.ps1' -File | ForEach-Object {
        $text = [System.IO.File]::ReadAllText($_.FullName, [System.Text.Encoding]::UTF8)
        [System.IO.File]::WriteAllText($_.FullName, $text, $utf8Bom)
    }

    Copy-Item -LiteralPath (Join-Path $root 'LICENSE') -Destination $bundleDirectory -Force
    Copy-Item -LiteralPath (Join-Path $root 'README.md') -Destination (Join-Path $bundleDirectory 'README.md') -Force

    $docsDirectory = Join-Path $bundleDirectory 'docs'
    New-Item -ItemType Directory -Force -Path $docsDirectory | Out-Null
    foreach ($document in @(
            'manual-desktop-sessions.md',
            'user-guide.md',
            'desktop-automation-guide.md',
            'ai-assistant-guide.md',
            'ai-assistant-example-role.json',
            'ai-assistant-example-SKILL.md',
            'third-party-notices.md',
            'third-party-pdfpig-LICENSE.txt')) {
        $source = Join-Path $root "docs/$document"
        if (Test-Path -LiteralPath $source) {
            Copy-Item -LiteralPath $source -Destination (Join-Path $docsDirectory $document) -Force
        }
    }
    $examples = Join-Path $root 'docs/examples'
    if (Test-Path -LiteralPath $examples) {
        Copy-Item -LiteralPath $examples -Destination (Join-Path $docsDirectory 'examples') -Recurse -Force
    }

    $webView2Target = Join-Path $bundleDirectory 'runtime/webview2'
    New-Item -ItemType Directory -Force -Path $webView2Target | Out-Null
    Copy-Item -LiteralPath $webView2Path `
        -Destination (Join-Path $webView2Target 'MicrosoftEdgeWebView2RuntimeInstallerX64.exe') -Force

    # App-local (Fixed Version layout) WebView2 runtime: removes the last target-machine
    # dependency, so the browser works with no installation at all.
    $fixedTarget = Join-Path $webView2Target 'fixed'
    $fixedSource = $WebView2FixedSource
    if ([string]::IsNullOrWhiteSpace($fixedSource) -and -not $SkipWebView2Fixed) {
        $candidateRoots = @(
            (Join-Path ${env:ProgramFiles(x86)} 'Microsoft/EdgeWebView/Application'),
            (Join-Path $env:ProgramFiles 'Microsoft/EdgeWebView/Application')
        ) | Where-Object { $_ -and (Test-Path -LiteralPath $_) }
        foreach ($candidateRoot in $candidateRoots) {
            $candidate = Get-ChildItem -LiteralPath $candidateRoot -Directory -ErrorAction SilentlyContinue |
                Where-Object { $_.Name -match '^\d+\.' -and (Test-Path -LiteralPath (Join-Path $_.FullName 'msedgewebview2.exe')) } |
                Sort-Object { [version]$_.Name } -Descending |
                Select-Object -First 1
            if ($candidate) {
                $fixedSource = $candidate.FullName
                break
            }
        }
    }
    $fixedVersion = ''
    if (-not [string]::IsNullOrWhiteSpace($fixedSource)) {
        if (-not (Test-Path -LiteralPath (Join-Path $fixedSource 'msedgewebview2.exe'))) {
            throw "WebView2 fixed runtime source is not a runtime folder: $fixedSource"
        }
        New-Item -ItemType Directory -Force -Path $fixedTarget | Out-Null
        Copy-Item -Path (Join-Path $fixedSource '*') -Destination $fixedTarget -Recurse -Force
        $fixedVersion = Split-Path -Leaf $fixedSource
    }

    $vcRedistTarget = Join-Path $bundleDirectory 'runtime/vcredist'
    New-Item -ItemType Directory -Force -Path $vcRedistTarget | Out-Null
    Copy-Item -LiteralPath $vcRedistPath -Destination (Join-Path $vcRedistTarget 'VC_redist.x64.exe') -Force

    Write-Step 'Verifying self-contained runtime payload'
    $required = @(
        'YueYuOrb.exe',
        'YueYuOrb.dll',
        'YueYuOrb.deps.json',
        'YueYuOrb.runtimeconfig.json',
        'coreclr.dll',
        'hostfxr.dll',
        'hostpolicy.dll',
        'PresentationFramework.dll',
        'PresentationCore.dll',
        'PresentationNative_cor3.dll',
        'wpfgfx_cor3.dll',
        'WebView2Loader.dll',
        'e_sqlite3.dll',
        'Start.cmd',
        'Start-Safe.cmd',
        'Start-Software.cmd',
        'Start-Dump.cmd',
        'Start.ps1',
        'Diagnose.cmd',
        'Diagnose.ps1'
    )
    $missing = foreach ($file in $required) {
        if (-not (Test-Path -LiteralPath (Join-Path $bundleDirectory $file))) { $file }
    }
    if ($missing) {
        throw "Bundle is incomplete. Missing: $($missing -join ', ')"
    }

    $runtimeConfigPath = Join-Path $bundleDirectory 'YueYuOrb.runtimeconfig.json'
    $runtimeConfig = Get-Content -LiteralPath $runtimeConfigPath -Raw | ConvertFrom-Json
    if (-not $runtimeConfig.runtimeOptions.includedFrameworks) {
        throw 'runtimeconfig.json is not self-contained (no includedFrameworks).'
    }
    $includedFrameworks = $runtimeConfig.runtimeOptions.includedFrameworks

    # Size manifest: lets the launcher detect truncated or mixed-version runtime files,
    # which is the usual cause of CLR 0x80131506 (COR_E_EXECUTIONENGINE) at startup.
    $criticalFiles = @(
        'YueYuOrb.exe', 'YueYuOrb.dll', 'YueYuOrb.deps.json', 'YueYuOrb.runtimeconfig.json',
        'coreclr.dll', 'clrjit.dll', 'hostfxr.dll', 'hostpolicy.dll',
        'System.Private.CoreLib.dll',
        'PresentationFramework.dll', 'PresentationCore.dll', 'WindowsBase.dll',
        'PresentationNative_cor3.dll', 'wpfgfx_cor3.dll', 'D3DCompiler_47_cor3.dll',
        'WebView2Loader.dll', 'e_sqlite3.dll'
    )
    $sizeLines = foreach ($file in $criticalFiles) {
        $path = Join-Path $bundleDirectory $file
        if (Test-Path -LiteralPath $path) {
            "$file|$((Get-Item -LiteralPath $path).Length)"
        }
    }
    $sizeLines | Set-Content -LiteralPath (Join-Path $bundleDirectory 'runtime-sizes.txt') -Encoding ascii

    # Counted after staging; +1 accounts for BUILD-INFO.txt, written just below.
    $fileCount = (Get-ChildItem -LiteralPath $bundleDirectory -Recurse -File).Count + 1
    $sizeBytes = (Get-ChildItem -LiteralPath $bundleDirectory -Recurse -File |
            Measure-Object -Property Length -Sum).Sum

    $webView2Hash = (Get-FileHash -Algorithm SHA256 -LiteralPath $webView2Path).Hash.ToLowerInvariant()
    $vcRedistHash = (Get-FileHash -Algorithm SHA256 -LiteralPath $vcRedistPath).Hash.ToLowerInvariant()

    $info = [System.Collections.Generic.List[string]]::new()
    $info.Add("YueYuOrb offline portable bundle")
    $info.Add("Version:              $Version")
    $info.Add("Built:                $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')")
    $info.Add("Bundle folder:        $bundleName")
    $info.Add("Files:                $fileCount")
    $info.Add("Uncompressed bytes:   $sizeBytes")
    $info.Add("Uncompressed size:    $([math]::Round($sizeBytes / 1MB, 1)) MB")
    $info.Add("Deployment mode:      self-contained (bundled .NET runtime)")
    $info.Add("ReadyToRun:           disabled (IL only, JIT on target CPU)")
    $info.Add("Compatibility mode:   no R2R images, no trimming, single-file off")
    foreach ($framework in $includedFrameworks) {
        $info.Add("Bundled framework:    $($framework.name) $($framework.version)")
    }
    $info.Add("WebView2 installer:   MicrosoftEdgeWebView2RuntimeInstallerX64.exe")
    $info.Add("WebView2 SHA256:      $webView2Hash")
    if ($fixedVersion) {
        $info.Add("WebView2 built-in:    fixed runtime $fixedVersion (app-local, no install)")
    }
    else {
        $info.Add("WebView2 built-in:    not included (installer fallback only)")
    }
    $info.Add("VC++ installer:       VC_redist.x64.exe")
    $info.Add("VC++ SHA256:          $vcRedistHash")
    $info.Add("Minimum OS:           Windows 10 build 19041 (2004) x64")
    $info | Set-Content -LiteralPath (Join-Path $bundleDirectory 'BUILD-INFO.txt') -Encoding utf8

    $hashLines = [System.Collections.Generic.List[string]]::new()
    if (-not $NoZip) {
        Write-Step 'Creating archive'
        Add-Type -AssemblyName System.IO.Compression
        Add-Type -AssemblyName System.IO.Compression.FileSystem
        if (Test-Path -LiteralPath $zipPath) { Remove-Item -LiteralPath $zipPath -Force }
        # Entry names must use forward slashes and UTF-8 so third-party extractors
        # (7-Zip, WinRAR, non-Windows tools) see the same tree as Explorer.
        $basePath = (Get-Item -LiteralPath $bundleDirectory).FullName
        $archive = [System.IO.Compression.ZipFile]::Open($zipPath, [System.IO.Compression.ZipArchiveMode]::Create)
        try {
            Get-ChildItem -LiteralPath $basePath -Recurse -File | ForEach-Object {
                $relative = $_.FullName.Substring($basePath.Length + 1) -replace '\\', '/'
                [void][System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile(
                    $archive,
                    $_.FullName,
                    "$bundleName/$relative",
                    [System.IO.Compression.CompressionLevel]::Optimal)
            }
        }
        finally {
            $archive.Dispose()
        }
        $zipHash = (Get-FileHash -Algorithm SHA256 -LiteralPath $zipPath).Hash.ToLowerInvariant()
        $zipSize = (Get-Item -LiteralPath $zipPath).Length
        $hashLines.Add("$zipHash  $bundleName.zip")
        Write-Host "   Archive: $([math]::Round($zipSize / 1MB, 1)) MB"
    }

    $exeHash = (Get-FileHash -Algorithm SHA256 -LiteralPath (Join-Path $bundleDirectory 'YueYuOrb.exe')).Hash.ToLowerInvariant()
    $hashLines.Insert(0, "$exeHash  $bundleName/YueYuOrb.exe")
    $hashLines | Set-Content -LiteralPath $hashPath -Encoding ascii

    Write-Step 'Done'
    Write-Host "  Bundle:    $bundleDirectory"
    Write-Host "  Files:     $fileCount"
    Write-Host "  Size:      $([math]::Round($sizeBytes / 1MB, 1)) MB"
    if (-not $NoZip) {
        Write-Host "  Archive:   $zipPath"
    }
    Write-Host "  Hashes:    $hashPath"
}
finally {
    Pop-Location
}
