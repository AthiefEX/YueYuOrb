param(
    [Parameter(Mandatory = $true)][string]$PublishDirectory,
    [Parameter(Mandatory = $true)][string]$StagedHelper,
    [Parameter(Mandatory = $true)][ValidateSet('client','mcp')][string]$Component
)

$ErrorActionPreference = 'Stop'
$name = if ($Component -eq 'client') { 'YueYuOrb.SessionClient' } else { 'YueYuOrb.McpServer' }
$root = (Resolve-Path -LiteralPath $PublishDirectory).Path
$source = (Resolve-Path -LiteralPath $StagedHelper).Path.TrimEnd('\')
$runtime = Get-Content -LiteralPath (Join-Path $root 'YueYuOrb.runtimeconfig.json') -Raw | ConvertFrom-Json
$version = ($runtime.runtimeOptions.includedFrameworks | Where-Object name -eq 'Microsoft.NETCore.App').version
if ($version -notmatch '^10\.\d+\.\d+$') { throw 'Unexpected published runtime version.' }

$dotnetRoot = Split-Path -Parent (Get-Command dotnet -CommandType Application).Source
$pack = "Microsoft.NETCore.App.Host.win-x64/$version/runtimes/win-x64/native/apphost.exe"
$nugetRoot = if ($env:NUGET_PACKAGES) { $env:NUGET_PACKAGES } else { Join-Path $env:USERPROFILE '.nuget/packages' }
$templates = @((Join-Path $dotnetRoot "packs/$pack"), (Join-Path $nugetRoot $pack.ToLowerInvariant()))
$template = $templates | Where-Object { Test-Path -LiteralPath $_ -PathType Leaf } | Select-Object -First 1
if (-not $template) { throw "The Windows x64 .NET $version apphost template is missing." }

# Keep one file for each dependency path. A conflicting binary must fail the build.
foreach ($file in Get-ChildItem -LiteralPath $source -File -Recurse) {
    $relative = $file.FullName.Substring($source.Length + 1)
    if ($relative -eq "$name.exe") { continue }
    $target = Join-Path $root $relative
    if (Test-Path -LiteralPath $target) {
        if ((Get-FileHash -LiteralPath $file.FullName).Hash -ne (Get-FileHash -LiteralPath $target).Hash) {
            throw "Shared dependency collision for $Component at $relative."
        }
        continue
    }
    New-Item -ItemType Directory -Path (Split-Path -Parent $target) -Force | Out-Null
    Copy-Item -LiteralPath $file.FullName -Destination $target
}

$launcherDirectory = Join-Path $root "desktop-sessions/$Component"
New-Item -ItemType Directory -Path $launcherDirectory -ErrorAction Stop | Out-Null
$launcher = Join-Path $launcherDirectory "$name.exe"
$assembly = Join-Path $root "$name.dll"
dotnet msbuild (Join-Path $PSScriptRoot 'shared-apphost.proj') -nologo -t:CreateSharedAppHost "-p:HostTemplate=$template" "-p:HostDestination=$launcher" "-p:HelperAssembly=$name" "-p:ResourceAssembly=$assembly"
if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath $launcher -PathType Leaf)) {
    throw "Could not create the compatible $Component launcher."
}
