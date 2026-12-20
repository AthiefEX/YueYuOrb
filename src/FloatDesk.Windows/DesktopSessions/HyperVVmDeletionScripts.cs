namespace FloatDesk.Windows.DesktopSessions;

internal static class HyperVVmDeletionScripts
{
    internal const string Functions = """
        $ErrorActionPreference='Stop'
        Import-Module Hyper-V -ErrorAction Stop
        function Test-YueYuSafePath([string]$path) {
            if ([string]::IsNullOrWhiteSpace($path) -or $path.StartsWith('\\') -or $path -notmatch '^[A-Za-z]:\\' -or $path.Substring(2).Contains(':')) { throw 'HyperVDeletionPathUnsafe' }
            $full=[IO.Path]::GetFullPath($path)
            $current=$full
            while ($current) {
                if (Test-Path -LiteralPath $current) {
                    if ((Get-Item -LiteralPath $current -Force -ErrorAction Stop).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'HyperVDeletionReparsePoint' }
                }
                $parent=[IO.Path]::GetDirectoryName($current)
                if ($parent -eq $current) { break }; $current=$parent
            }
            return $full
        }
        function Test-YueYuUnder([string]$path,[string]$root) {
            return $path.StartsWith($root.TrimEnd('\')+'\',[StringComparison]::OrdinalIgnoreCase)
        }
        function Get-YueYuDiskChain([string]$path) {
            $seen=New-Object 'Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)
            $chain=New-Object 'Collections.Generic.List[string]'
            while ($path) {
                $path=Test-YueYuSafePath $path
                if (-not $seen.Add($path) -or $chain.Count -ge 64) { throw 'HyperVDiskChainInvalid' }
                if (-not (Test-Path -LiteralPath $path)) { break }
                $disk=Get-VHD -Path $path -ErrorAction Stop
                $chain.Add($path); $path=[string]$disk.ParentPath
            }
            return $chain.ToArray()
        }
        function Get-YueYuReferences([guid]$exclude) {
            $refs=New-Object 'Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)
            foreach ($other in @(Get-VM | Where-Object { $_.Id -ne $exclude })) {
                $heads=@(Get-VMHardDiskDrive -VM $other -ErrorAction Stop)
                foreach ($snapshot in @(Get-VMSnapshot -VM $other -ErrorAction Stop)) { $heads+=@(Get-VMHardDiskDrive -VMSnapshot $snapshot -ErrorAction Stop) }
                foreach ($head in $heads) { foreach ($part in @(Get-YueYuDiskChain $head.Path)) { [void]$refs.Add($part) } }
            }
            return ,$refs
        }
        function Get-YueYuDeletePlan([guid]$id) {
            $vm=Get-VM -Id $id -ErrorAction Stop
            if ($vm.State -ne 'Off') { throw 'HyperVVmMustBeOff' }
            $root=(Test-YueYuSafePath ([string]$vm.Path)).TrimEnd('\')
            # New-VM appends the VM name to -Path; YueYu's dedicated install folder
            # already has that name and holds system.vhdx beside the configuration folder.
            $parent=[IO.Path]::GetDirectoryName($root)
            if ([IO.Path]::GetFileName($root) -eq [string]$vm.Name -and [IO.Path]::GetFileName($parent) -eq [string]$vm.Name) {
                $root=Test-YueYuSafePath $parent
            }
            if ($root -eq [IO.Path]::GetPathRoot($root).TrimEnd('\')) { throw 'HyperVDeletionRootUnsafe' }
            $legacy=Join-Path $env:LOCALAPPDATA 'YueYuOrb\HyperV'
            if (([string]$vm.Notes -notlike '*YueYuOrb:managed*') -and -not (([string]$vm.Name -like '月语分身-*') -and (Test-YueYuUnder $root $legacy))) { throw 'HyperVVmOwnershipRequired' }
            $refs=Get-YueYuReferences $id
            $files=New-Object 'Collections.Generic.List[object]'
            $preserved=New-Object 'Collections.Generic.List[object]'
            $known=New-Object 'Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)
            $snapshots=@(Get-VMSnapshot -VM $vm -ErrorAction Stop)
            $ids=@($id.ToString('D'))+@($snapshots | ForEach-Object { $_.Id.ToString('D') })
            $heads=@(Get-VMHardDiskDrive -VM $vm -ErrorAction Stop)
            foreach ($snapshot in $snapshots) { $heads+=@(Get-VMHardDiskDrive -VMSnapshot $snapshot -ErrorAction Stop) }
            foreach ($head in $heads) {
                foreach ($path in @(Get-YueYuDiskChain $head.Path)) {
                    if (-not $known.Add($path)) { continue }
                    if (-not (Test-YueYuUnder $path $root)) { $preserved.Add([pscustomobject]@{Path=$path;Reason='位于虚拟机专属目录之外，保留外部磁盘或模板'}); continue }
                    if ($refs.Contains($path)) { $preserved.Add([pscustomobject]@{Path=$path;Reason='被其他虚拟机或检查点引用'}); continue }
                    $diskInfo=Get-VHD -Path $path -ErrorAction Stop
                    if ($diskInfo.Attached) { throw 'HyperVDiskStillAttached' }
                    foreach ($itemPath in @($path,($path+'.rct'),($path+'.mrt'))) {
                        if (Test-Path -LiteralPath $itemPath) {
                            $safe=Test-YueYuSafePath $itemPath
                            $item=Get-Item -LiteralPath $safe -Force -ErrorAction Stop
                            $kind=if ($itemPath -eq $path) { 'Disk' } else { 'Tracking' }
                            $files.Add([pscustomobject]@{Path=$safe;Length=[int64]$item.Length;ModifiedTicks=$item.LastWriteTimeUtc.Ticks;Kind=$kind;ParentPath=$(if ($kind -eq 'Disk') { [string]$diskInfo.ParentPath } else { $null })})
                            [void]$known.Add($safe)
                        }
                    }
                }
            }
            # Only GUID-named VM state files are owned; arbitrary files and ISO media stay untouched.
            $dirs=New-Object 'Collections.Generic.Queue[string]'; $dirs.Enqueue($root); $count=0
            while ($dirs.Count -gt 0) {
                $dir=$dirs.Dequeue(); Test-YueYuSafePath $dir | Out-Null
                foreach ($entry in @(Get-ChildItem -LiteralPath $dir -Force -ErrorAction Stop)) {
                    if (++$count -gt 10000) { throw 'HyperVStorageInventoryTooLarge' }
                    if ($entry.Attributes -band [IO.FileAttributes]::ReparsePoint) { $preserved.Add([pscustomobject]@{Path=$entry.FullName;Reason='重解析链接，未跟随'}); continue }
                    if ($entry.PSIsContainer) { $dirs.Enqueue($entry.FullName); continue }
                    if ($known.Contains($entry.FullName)) { continue }
                    if ($entry.Extension -in @('.vmcx','.vmrs','.vmgs','.bin','.vsv','.slp') -and $entry.BaseName -in $ids -and $known.Add($entry.FullName)) {
                        $files.Add([pscustomobject]@{Path=$entry.FullName;Length=[int64]$entry.Length;ModifiedTicks=$entry.LastWriteTimeUtc.Ticks;Kind='State'})
                    }
                    else {
                        $preserved.Add([pscustomobject]@{Path=$entry.FullName;Reason='非本次确认的产品文件，保留'})
                        if ($entry.Extension -in @('.vhd','.vhdx','.avhd','.avhdx')) {
                            foreach ($part in @(Get-YueYuDiskChain $entry.FullName)) { [void]$refs.Add($part) }
                        }
                    }
                }
            }
            foreach ($file in @($files.ToArray())) {
                if ($refs.Contains($file.Path) -or $refs.Contains(($file.Path -replace '\.(rct|mrt)$',''))) {
                    [void]$files.Remove($file)
                    $preserved.Add([pscustomobject]@{Path=$file.Path;Reason='被其他虚拟磁盘引用，保留'})
                }
            }
            $plan=[ordered]@{VmId=$id.ToString('D');Name=[string]$vm.Name;StorageRoot=$root;Files=@($files.ToArray() | Sort-Object Path);Preserved=@($preserved.ToArray() | Sort-Object Path)}
            $serialized=ConvertTo-Json -InputObject $plan -Depth 12 -Compress
            $sha=[Security.Cryptography.SHA256]::Create()
            try { $fingerprint=([BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($serialized)))).Replace('-','').ToLowerInvariant() } finally { $sha.Dispose() }
            $plan['Fingerprint']=$fingerprint
            return [pscustomobject]$plan
        }
        function Clear-YueYuFiles($plan) {
            $root=(Test-YueYuSafePath ([string]$plan.StorageRoot)).TrimEnd('\')
            if ($root -eq [IO.Path]::GetPathRoot($root).TrimEnd('\')) { throw 'HyperVDeletionRootUnsafe' }
            $refs=Get-YueYuReferences ([guid]$plan.VmId)
            $approved=New-Object 'Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)
            foreach ($file in @($plan.Files)) { [void]$approved.Add([string]$file.Path) }
            $dirs=New-Object 'Collections.Generic.Queue[string]'; if (Test-Path -LiteralPath $root) { $dirs.Enqueue($root) }; $count=0
            while ($dirs.Count -gt 0) {
                $dir=$dirs.Dequeue(); Test-YueYuSafePath $dir | Out-Null
                foreach ($entry in @(Get-ChildItem -LiteralPath $dir -Force -ErrorAction Stop)) {
                    if (++$count -gt 10000) { throw 'HyperVStorageInventoryTooLarge' }
                    if ($entry.Attributes -band [IO.FileAttributes]::ReparsePoint) { continue }
                    if ($entry.PSIsContainer) { $dirs.Enqueue($entry.FullName); continue }
                    if (-not $approved.Contains($entry.FullName) -and $entry.Extension -in @('.vhd','.vhdx','.avhd','.avhdx')) {
                        foreach ($part in @(Get-YueYuDiskChain $entry.FullName)) { [void]$refs.Add($part) }
                    }
                }
            }
            $remaining=New-Object 'Collections.Generic.List[string]'; [int64]$bytes=0; $deleted=0
            $diskMap=New-Object 'Collections.Generic.Dictionary[string,object]' ([StringComparer]::OrdinalIgnoreCase)
            foreach ($file in @($plan.Files)) { if ($file.Kind -eq 'Disk') { $diskMap[[string]$file.Path]=$file } }
            $ordered=@(foreach ($file in @($plan.Files)) {
                $depth=0; $parent=[string]$file.ParentPath
                while ($parent -and $diskMap.ContainsKey($parent)) {
                    if (++$depth -gt 64) { throw 'HyperVDiskChainInvalid' }
                    $parent=[string]$diskMap[$parent].ParentPath
                }
                [pscustomobject]@{File=$file;Depth=$depth}
            })
            foreach ($candidate in @($ordered | Sort-Object Depth -Descending)) {
                $file=$candidate.File
                try {
                    $path=Test-YueYuSafePath ([string]$file.Path)
                    if (-not (Test-YueYuUnder $path $root)) { throw 'HyperVDeletionPathUnsafe' }
                    if ($refs.Contains($path) -or $refs.Contains(($path -replace '\.(rct|mrt)$',''))) { throw 'HyperVSharedDiskPreserved' }
                    if (-not (Test-Path -LiteralPath $path)) { continue }
                    $item=Get-Item -LiteralPath $path -Force -ErrorAction Stop
                    if ($item.PSIsContainer -or $item.Length -ne $file.Length -or $item.LastWriteTimeUtc.Ticks -ne $file.ModifiedTicks) { throw 'HyperVDeletionFileChanged' }
                    if ($file.Kind -eq 'Disk' -and @($plan.Files | Where-Object { $_.Kind -eq 'Disk' -and $_.ParentPath -eq $path -and (Test-Path -LiteralPath $_.Path) }).Count -gt 0) { throw 'HyperVCheckpointStillExists' }
                    if ($file.Kind -eq 'Disk' -and (Get-VHD -Path $path -ErrorAction Stop).Attached) { throw 'HyperVDiskStillAttached' }
                    Remove-Item -LiteralPath $path -Force -ErrorAction Stop
                    if (Test-Path -LiteralPath $path) { throw 'HyperVDeletionFileRemains' }
                    $bytes+=[int64]$file.Length; $deleted++
                } catch { $remaining.Add([string]$file.Path) }
            }
            # Remove only empty parents; never recurse into a shared or arbitrary directory.
            foreach ($file in @($plan.Files)) {
                $directory=[IO.Path]::GetDirectoryName([string]$file.Path)
                while ($directory -and ((Test-YueYuUnder $directory $root) -or $directory -eq $root)) {
                    try {
                        Test-YueYuSafePath $directory | Out-Null
                        if (Test-Path -LiteralPath $directory) { [IO.Directory]::Delete($directory,$false) }
                    } catch { break }
                    if ($directory -eq $root) { break }; $directory=[IO.Path]::GetDirectoryName($directory)
                }
            }
            return [pscustomobject]@{status='ok';VmRemoved=$true;DeletedBytes=$bytes;DeletedFiles=$deleted;Remaining=@($remaining.ToArray())}
        }
        """;
}
