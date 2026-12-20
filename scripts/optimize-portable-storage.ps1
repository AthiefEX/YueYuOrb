param(
    [Parameter(Mandatory = $true)][string]$PublishDirectory,
    [Parameter(Mandatory = $true)][string]$PortableZip,
    [Parameter(Mandatory = $true)][ValidatePattern('^[a-fA-F0-9]{64}$')][string]$ExpectedZipSha256,
    [switch]$Compress
)

$ErrorActionPreference = 'Stop'
$root = Get-Item -LiteralPath $PublishDirectory
if (-not $root.PSIsContainer) { throw 'The publish path must be a directory.' }
for ($directory = $root; $null -ne $directory; $directory = $directory.Parent) {
    if ($directory.Attributes -band [IO.FileAttributes]::ReparsePoint) {
        throw "The publish path contains a link: $($directory.FullName)"
    }
}
$prefix = $root.FullName.TrimEnd('\') + '\'
if ([IO.DriveInfo]::new($root.Root.FullName).DriveFormat -ne 'NTFS') {
    throw 'Storage optimization requires a local NTFS volume. Use the ordinary portable ZIP on other volumes.'
}
$archive = Get-Item -LiteralPath $PortableZip
if ($archive.FullName.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Keep the verification ZIP outside the publish directory.'
}

function Assert-Offline {
    $running = Get-CimInstance Win32_Process | Where-Object {
        $_.ExecutablePath -and $_.ExecutablePath.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase)
    } | Select-Object -First 1
    if ($running) { throw "Close processes in the publish directory before optimizing it: $($running.Name)" }
}
Assert-Offline

Add-Type -AssemblyName System.IO.Compression
if (-not ('YueYu.PortableStorage' -as [type])) {
    Add-Type -TypeDefinition @"
using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace YueYu {
    public static class PortableStorage {
        [StructLayout(LayoutKind.Sequential)]
        struct FileIdentity {
            public uint Attributes, CreationLow, CreationHigh, AccessLow, AccessHigh,
                WriteLow, WriteHigh, Volume, SizeHigh, SizeLow, Links, IndexHigh, IndexLow;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct StandardInfo {
            public long Allocation, Length;
            public uint Links;
            public byte DeletePending, Directory;
        }
        public sealed class Info {
            public string Id { get; set; }
            public long Allocated { get; set; }
            public uint Links { get; set; }
        }
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool GetFileInformationByHandle(SafeFileHandle handle, out FileIdentity info);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool GetFileInformationByHandleEx(SafeFileHandle handle, int kind, out StandardInfo info, uint size);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool CreateHardLink(string newName, string existingName, IntPtr reserved);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool MoveFileEx(string existingName, string newName, uint flags);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool DeviceIoControl(SafeFileHandle handle, uint code, ref ushort input, uint inputSize,
            IntPtr output, uint outputSize, out uint returned, IntPtr overlapped);
        const FileShare Share = FileShare.Read | FileShare.Write | FileShare.Delete;

        public static Info Inspect(string path) {
            using (var file = File.Open(path, FileMode.Open, FileAccess.Read, Share)) {
                FileIdentity identity;
                StandardInfo standard;
                if (!GetFileInformationByHandle(file.SafeFileHandle, out identity) ||
                    !GetFileInformationByHandleEx(file.SafeFileHandle, 1, out standard, (uint)Marshal.SizeOf(typeof(StandardInfo))))
                    throw new Win32Exception(Marshal.GetLastWin32Error());
                return new Info {
                    Id = identity.Volume.ToString("X8") + ":" + identity.IndexHigh.ToString("X8") + identity.IndexLow.ToString("X8"),
                    Allocated = standard.Allocation, Links = identity.Links
                };
            }
        }
        public static void LinkIdenticalFile(string source, string target) {
            string stage = Path.Combine(Path.GetDirectoryName(target), ".yueyu-link-" + Guid.NewGuid().ToString("N"));
            if (!CreateHardLink(stage, source, IntPtr.Zero))
                throw new Win32Exception(Marshal.GetLastWin32Error());
            try {
                if (!MoveFileEx(stage, target, 1 | 8))
                    throw new Win32Exception(Marshal.GetLastWin32Error());
            } finally {
                File.Delete(stage);
            }
        }
        public static void CompressFile(string path) {
            using (var file = File.Open(path, FileMode.Open, FileAccess.ReadWrite, Share)) {
                ushort format = 1;
                uint returned;
                if (!DeviceIoControl(file.SafeFileHandle, 0x9c040, ref format, 2, IntPtr.Zero, 0, out returned, IntPtr.Zero))
                    throw new Win32Exception(Marshal.GetLastWin32Error());
            }
        }
    }
}
"@
}

function Measure-Allocation($items) {
    $unique = @{}
    $allocated = 0L
    foreach ($item in $items) {
        $info = [YueYu.PortableStorage]::Inspect($item.Path)
        if (-not $unique.ContainsKey($info.Id)) {
            $unique[$info.Id] = $true
            $allocated += $info.Allocated
        }
    }
    return $allocated
}

$manifest = @{}
$zipStream = [IO.File]::Open($archive.FullName, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::Read)
try {
    if ((Get-FileHash -InputStream $zipStream).Hash -ne $ExpectedZipSha256) { throw 'Portable ZIP SHA256 mismatch.' }
    $zipStream.Position = 0
    $zip = [IO.Compression.ZipArchive]::new($zipStream, [IO.Compression.ZipArchiveMode]::Read, $true)
    try {
        foreach ($entry in $zip.Entries) {
            $relative = $entry.FullName.Replace('\', '/')
            if ($relative.EndsWith('/') -and $entry.Length -eq 0) { continue }
            $segments = $relative.Split('/')
            if ($segments.Where({ $_ -in '', '.', '..' -or $_.Contains(':') -or $_.EndsWith('.') -or $_.EndsWith(' ') }).Count) {
                throw "Unexpected archive path: $relative"
            }
            if ($manifest.ContainsKey($relative)) { throw "Duplicate archive path: $relative" }
            $stream = $entry.Open()
            try { $manifest[$relative] = (Get-FileHash -InputStream $stream).Hash }
            finally { $stream.Dispose() }
        }
    } finally { $zip.Dispose() }
} finally { $zipStream.Dispose() }

if (-not $manifest.ContainsKey('YueYuOrb.exe')) { throw 'The ZIP is missing YueYuOrb.exe.' }
$paths = [Collections.Generic.List[object]]::new()
$pending = [Collections.Generic.Stack[string]]::new()
$pending.Push($root.FullName)
while ($pending.Count) {
    foreach ($file in Get-ChildItem -LiteralPath $pending.Pop() -Force) {
        if ($file.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Unexpected link: $($file.FullName)" }
        if ($file.PSIsContainer) { $pending.Push($file.FullName); continue }
        $relative = $file.FullName.Substring($prefix.Length).Replace('\', '/')
        $expected = $manifest[$relative]
        if (-not $expected -or (Get-FileHash -LiteralPath $file.FullName).Hash -ne $expected) {
            throw "Publish file differs from the verified ZIP: $relative"
        }
        $info = [YueYu.PortableStorage]::Inspect($file.FullName)
        $paths.Add([pscustomobject]@{
            Path = $file.FullName
            Name = $file.Name
            Hash = $expected
            Id = $info.Id
            LinkCount = $info.Links
            Eligible = $file.Extension -ieq '.dll' -and $file.Length -gt 0 -and
                $relative -notmatch '^desktop-sessions/(?!agent/|client/|mcp/)' -and
                -not ($file.Attributes -band [IO.FileAttributes]::ReadOnly) -and
                @(Get-Item -LiteralPath $file.FullName -Stream *).Count -eq 1
        })
    }
}
if ($paths.Count -ne $manifest.Count) { throw 'The publish directory is missing files from the verified ZIP.' }
foreach ($group in $paths | Group-Object Id) {
    if ($group.Group[0].LinkCount -ne $group.Count) { throw 'An existing hard link points outside the publish directory.' }
}

Assert-Offline
$before = Measure-Allocation $paths
$linked = 0
$linkFailures = 0
foreach ($group in $paths | Where-Object Eligible | Group-Object Name,Hash | Where-Object Count -gt 1) {
    $canonical = @{}
    foreach ($file in $group.Group) {
        $acl = (Get-Acl -LiteralPath $file.Path).Sddl
        if (-not $canonical.ContainsKey($acl)) { $canonical[$acl] = $file; continue }
        $source = $canonical[$acl]
        if ([YueYu.PortableStorage]::Inspect($file.Path).Id -eq [YueYu.PortableStorage]::Inspect($source.Path).Id) { continue }
        if ((Get-FileHash -LiteralPath $file.Path).Hash -ne $file.Hash -or
            (Get-FileHash -LiteralPath $source.Path).Hash -ne $source.Hash) {
            throw "A publish file changed during optimization: $($file.Path)"
        }
        try { [YueYu.PortableStorage]::LinkIdenticalFile($source.Path, $file.Path); $linked++ }
        catch { $linkFailures++; Write-Warning "Kept ordinary file: $($file.Path). $($_.Exception.GetBaseException().Message)" }
    }
}
$afterLinks = Measure-Allocation $paths
$compressionFailures = 0
if ($Compress) {
    $attempted = @{}
    foreach ($file in $paths | Where-Object Eligible) {
        $info = [YueYu.PortableStorage]::Inspect($file.Path)
        if ($attempted.ContainsKey($info.Id)) { continue }
        $attempted[$info.Id] = $true
        if ((Get-Item -LiteralPath $file.Path).Attributes -band [IO.FileAttributes]::Compressed) { continue }
        try { [YueYu.PortableStorage]::CompressFile($file.Path) }
        catch { $compressionFailures++; Write-Warning "Kept uncompressed file: $($file.Path). $($_.Exception.GetBaseException().Message)" }
    }
}

foreach ($file in $paths) {
    if ((Get-FileHash -LiteralPath $file.Path).Hash -ne $file.Hash) { throw "Post-check failed: $($file.Path)" }
}
[pscustomobject]@{
    PublishDirectory = $root.FullName
    VerifiedFiles = $paths.Count
    LinksCreated = $linked
    LinkFailures = $linkFailures
    CompressionFailures = $compressionFailures
    BeforeAllocatedBytes = $before
    AfterLinkedAllocatedBytes = $afterLinks
    AfterAllocatedBytes = Measure-Allocation $paths
}
