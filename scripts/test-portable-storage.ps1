param([Parameter(Mandatory = $true)][string]$TestRoot)

$ErrorActionPreference = 'Stop'
if (Test-Path -LiteralPath $TestRoot) { throw 'Use a new test directory.' }
$root = New-Item -ItemType Directory -Path $TestRoot
$publish = Join-Path $root.FullName 'publish'
$agent = Join-Path $publish 'desktop-sessions/agent'
New-Item -ItemType Directory -Path $agent -Force | Out-Null
$first = Join-Path $publish 'Shared.dll'
$second = Join-Path $agent 'Shared.dll'
$app = Join-Path $publish 'YueYuOrb.exe'
[IO.File]::WriteAllBytes($first, [byte[]]::new(262144))
Copy-Item -LiteralPath $first -Destination $second
[IO.File]::WriteAllText($app, 'fixture')
$archive = Join-Path $root.FullName 'fixture.zip'
Compress-Archive -Path (Join-Path $publish '*') -DestinationPath $archive
$hash = (Get-FileHash -LiteralPath $archive).Hash
$optimizer = Join-Path $PSScriptRoot 'optimize-portable-storage.ps1'

[IO.File]::WriteAllText($second, 'mismatched')
$rejected = $false
try { & $optimizer -PublishDirectory $publish -PortableZip $archive -ExpectedZipSha256 $hash }
catch { $rejected = $true }
if (-not $rejected) { throw 'A modified file must reject the entire preflight.' }
if ((Get-Item -LiteralPath $first).Length -ne 262144) { throw 'Preflight modified the source file.' }
Copy-Item -LiteralPath $first -Destination $second -Force

$result = & $optimizer -PublishDirectory $publish -PortableZip $archive -ExpectedZipSha256 $hash
if ($result.LinksCreated -ne 1 -or $result.AfterAllocatedBytes -ge $result.BeforeAllocatedBytes) {
    throw 'Matching DLLs did not share physical storage.'
}
$again = & $optimizer -PublishDirectory $publish -PortableZip $archive -ExpectedZipSha256 $hash
if ($again.LinksCreated -ne 0 -or $again.AfterAllocatedBytes -ne $result.AfterAllocatedBytes) {
    throw 'The optimization must be idempotent.'
}
$compressed = & $optimizer -PublishDirectory $publish -PortableZip $archive -ExpectedZipSha256 $hash -Compress
if ($compressed.CompressionFailures -ne 0 -or $compressed.AfterAllocatedBytes -ge $again.AfterAllocatedBytes) {
    throw 'NTFS compression did not reduce physical allocation on the fixture.'
}
'Zip preflight, deduplication, compression and repeat run passed.'
