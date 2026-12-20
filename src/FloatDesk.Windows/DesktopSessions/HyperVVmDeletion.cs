using System.Text;
using System.Text.Json;

namespace FloatDesk.Windows.DesktopSessions;

public sealed record HyperVDeletionFile(string Path, long Length, long ModifiedTicks, string Kind)
{
    public string? ParentPath { get; init; }
}
public sealed record HyperVPreservedFile(string Path, string Reason);
public sealed record HyperVVmDeletionPlan(Guid VmId, string Name, string StorageRoot,
    IReadOnlyList<HyperVDeletionFile> Files, IReadOnlyList<HyperVPreservedFile> Preserved, string Fingerprint)
{
    public long FileBytes => Files.Sum(file => file.Length);
}
public sealed record HyperVVmDeletionResult(bool VmRemoved, long DeletedBytes, int DeletedFiles, IReadOnlyList<string> Remaining);

public static class HyperVVmDeletion
{
    internal static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true, MaxDepth = 16 };
    private static readonly string[] KnownFailures = ["HyperVVmMustBeOff", "HyperVDeletionPlanChanged", "HyperVVmOwnershipRequired",
        "HyperVDiskStillAttached", "HyperVDeletionReparsePoint", "HyperVDeletionRootUnsafe", "HyperVDeletionPathUnsafe",
        "HyperVVmStillRegistered", "HyperVStorageInventoryTooLarge", "HyperVDiskChainInvalid"];
    public static string FailureCode(Exception error) => KnownFailures.FirstOrDefault(code => error.Message.Contains(code, StringComparison.Ordinal)) ?? "HyperVDeletionFailed";
    public static void Validate(HyperVVmDeletionPlan plan)
    {
        if (plan is not { VmId: var id, StorageRoot: not null, Files: not null, Preserved: not null, Fingerprint: not null } || id == Guid.Empty ||
            plan.Files.Count > 10000 || plan.Preserved.Count > 10000 || plan.Fingerprint.Length != 64 || !plan.Fingerprint.All(Uri.IsHexDigit))
            throw new InvalidOperationException("HyperVDeletionPlanInvalid");
        var root = FullLocalPath(plan.StorageRoot).TrimEnd(Path.DirectorySeparatorChar);
        if (root.Equals(Path.GetPathRoot(root)?.TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("HyperVDeletionRootUnsafe");
        foreach (var file in plan.Files)
        {
            if (file is null || file.Length < 0 || file.ModifiedTicks < 0) throw new InvalidOperationException("HyperVDeletionFileInvalid");
            var path = FullLocalPath(file.Path);
            if (!path.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
                !AllowedFile(path, file.Kind)) throw new InvalidOperationException("HyperVDeletionPathUnsafe");
        }
    }

    private static string FullLocalPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path) || path.StartsWith(@"\\", StringComparison.Ordinal) ||
            path.AsSpan(2).Contains(':')) throw new InvalidOperationException("HyperVDeletionPathUnsafe");
        return Path.GetFullPath(path);
    }
    private static bool AllowedFile(string path, string kind) => kind switch
    {
        "Disk" => Path.GetExtension(path).ToLowerInvariant() is ".vhd" or ".vhdx" or ".avhd" or ".avhdx",
        "Tracking" => path.EndsWith(".vhdx.rct", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".vhdx.mrt", StringComparison.OrdinalIgnoreCase) ||
            path.EndsWith(".avhdx.rct", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".avhdx.mrt", StringComparison.OrdinalIgnoreCase),
        "State" => Guid.TryParse(Path.GetFileNameWithoutExtension(path), out _) &&
            Path.GetExtension(path).ToLowerInvariant() is ".vmcx" or ".vmrs" or ".vmgs" or ".bin" or ".vsv" or ".slp",
        _ => false
    };

    public static string BuildPreviewScript(Guid id) => HyperVVmDeletionScripts.Functions + $"\nGet-YueYuDeletePlan ([guid]'{id:D}') | ConvertTo-Json -Depth 12 -Compress";
    public static string BuildDeleteScript(Guid id, bool deleteDisk, string? expectedFingerprint = null)
    {
        if (id == Guid.Empty || expectedFingerprint is not null && (expectedFingerprint.Length != 64 || !expectedFingerprint.All(Uri.IsHexDigit)))
            throw new ArgumentException("HyperVDeletionIdentityInvalid");
        return HyperVVmDeletionScripts.Functions + $$"""

            $plan=Get-YueYuDeletePlan ([guid]'{{id:D}}')
            {{(expectedFingerprint is null ? "" : $"if ($plan.Fingerprint -ne '{expectedFingerprint}') {{ throw 'HyperVDeletionPlanChanged' }}")}}
            $vm=Get-VM -Id ([guid]'{{id:D}}') -ErrorAction Stop
            if ($vm.State -ne 'Off') { throw 'HyperVVmMustBeOff' }
            Remove-VM -VM $vm -Force -Confirm:$false -ErrorAction Stop
            if (@(Get-VM | Where-Object { $_.Id -eq [guid]'{{id:D}}' }).Count -ne 0) { throw 'HyperVVmStillRegistered' }
            if ({{(deleteDisk ? "$true" : "$false")}}) { Clear-YueYuFiles $plan | ConvertTo-Json -Depth 8 -Compress }
            else { [pscustomobject]@{ status='ok'; VmRemoved=$true; DeletedBytes=0; DeletedFiles=0; Remaining=@() } | ConvertTo-Json -Compress }
            """;
    }
    public static string BuildRetryScript(HyperVVmDeletionPlan plan)
    {
        Validate(plan);
        var encoded = Convert.ToBase64String(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(plan, Json)));
        return HyperVVmDeletionScripts.Functions + $$"""

            $plan=[Text.Encoding]::UTF8.GetString([Convert]::FromBase64String('{{encoded}}')) | ConvertFrom-Json
            if (@(Get-VM | Where-Object { $_.Id -eq [guid]$plan.VmId }).Count -ne 0) { throw 'HyperVVmStillRegistered' }
            Clear-YueYuFiles $plan | ConvertTo-Json -Depth 8 -Compress
            """;
    }
    public static HyperVVmDeletionPlan ParsePlan(string json)
    {
        var plan = JsonSerializer.Deserialize<HyperVVmDeletionPlan>(json, Json) ?? throw new InvalidOperationException("HyperVDeletionPlanMissing");
        Validate(plan); return plan;
    }
    public static HyperVVmDeletionResult ParseResult(string json) => JsonSerializer.Deserialize<HyperVVmDeletionResult>(json, Json)
        ?? throw new InvalidOperationException("HyperVDeletionResultMissing");
}
