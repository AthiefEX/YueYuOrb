using System.Text.Json;
using System.Text.RegularExpressions;

namespace FloatDesk.Windows.DesktopSessions;

public sealed record HyperVNetworkAdapterOption(Guid Id, string Name, string Description, bool Physical, bool Up, long? DefaultMetric)
{
    public bool ManualAddress { get; init; }
}
public sealed record HyperVNetworkSetupResult(string Code, HyperVSwitch? Switch = null,
    IReadOnlyList<HyperVNetworkAdapterOption>? Candidates = null, IReadOnlyList<HyperVSwitch>? Switches = null,
    string? ErrorType = null, int HResult = 0, bool RollbackFailed = false)
{
    public bool Success => !RollbackFailed && (Code is "Created" or "Reused") && Switch is not null;
    public string Description => RollbackFailed ? "网络准备未完成，自动回退也未确认成功。请检查 Hyper-V 管理器中的网络状态，避免重复创建。" : Code switch
    {
        "Created" => "已自动创建网络交换机并保留宿主共享网卡。已选中该交换机；来宾联网仍取决于网络的 DHCP、路由和访问策略。",
        "Reused" => "已找到并选中现有交换机，无需重复创建。",
        "AdapterChoiceRequired" => "检测到多个活动物理网卡，无法唯一确定联网网卡，请选择要共享的网卡。",
        "SwitchChoiceRequired" => "检测到多个现有外部交换机，请在列表中选择要使用的网络。",
        "NoAdapter" => "未检测到可用于共享的活动物理网卡，请检查网线、Wi-Fi、驱动和网络连接。",
        "AdapterChanged" => "所选网卡已改变或不可用，请重新检查网络。",
        "ManualNetworkRequired" => "联网网卡使用手动配置的 IP 地址。为保留现有网络，请在 Hyper-V 管理器中手动配置交换机并核对宿主地址后刷新。",
        "ModuleUnavailable" => new HyperVSwitchInventory(Code, []).Description,
        "VmmsUnavailable" or "VmmsNotRunning" => new HyperVSwitchInventory(Code, []).Description,
        "Cancelled" => "已取消管理员授权，未开始准备网络。",
        _ => "网络准备未完成，请查看环境修复或导出诊断日志；未确认成功的交换机不会用于安装。"
    };
}

public sealed class HyperVNetworkSetup
{
    private readonly Func<string, CancellationToken, Task<string>> _query;
    public HyperVNetworkSetup(Func<string, CancellationToken, Task<string>>? query = null) =>
        _query = query ?? new PowerShellHyperVHost().RunScriptForManagementAsyncCore;

    public static HyperVNetworkAdapterOption? SelectAdapter(IReadOnlyList<HyperVNetworkAdapterOption> adapters, Guid? requested)
    {
        var active = adapters.Where(item => item.Physical && item.Up && item.Id != Guid.Empty).ToArray();
        if (requested is { } id) return active.SingleOrDefault(item => item.Id == id);
        if (active.Length == 1) return active[0];
        var routed = active.Where(item => item.DefaultMetric.HasValue).OrderBy(item => item.DefaultMetric).ToArray();
        return routed.Length > 0 && (routed.Length == 1 || routed[0].DefaultMetric < routed[1].DefaultMetric) ? routed[0] : null;
    }

    public async Task<HyperVNetworkSetupResult> PrepareAsync(Guid? requested, CancellationToken token)
    {
        var output = await _query(ReadStateScript, token).ConfigureAwait(false);
        if (output.Length > 1024 * 1024) throw new InvalidDataException("NetworkSetupReplyTooLarge");
        using var document = JsonDocument.Parse(output);
        var root = document.RootElement;
        var code = root.GetProperty("code").GetString() ?? "QueryFailed";
        if (code != "Ready") return new(code, ErrorType: ErrorType(root), HResult: ErrorNumber(root));
        var switches = HyperVResourceManager.ParseSwitches(root.GetProperty("switches").GetRawText());
        var preferred = switches.FirstOrDefault(item => item.Name.Equals("Default Switch", StringComparison.OrdinalIgnoreCase) && item.Type == "Internal");
        var external = root.TryGetProperty("usableExternalSwitches", out var usable)
            ? HyperVResourceManager.ParseSwitches(usable.GetRawText()).ToArray() : [];
        if (preferred is not null) return new("Reused", preferred);
        if (requested is null && external.Length == 1) return new("Reused", external[0]);
        if (requested is null && external.Length > 1) return new("SwitchChoiceRequired", Switches: external);
        var adapters = root.GetProperty("adapters").EnumerateArray().Take(129).Select(item => new HyperVNetworkAdapterOption(
            item.GetProperty("id").GetGuid(), item.GetProperty("name").GetString() ?? "", item.GetProperty("description").GetString() ?? "",
            item.GetProperty("physical").GetBoolean(), item.GetProperty("up").GetBoolean(),
            item.TryGetProperty("metric", out var metric) && metric.ValueKind == JsonValueKind.Number ? metric.GetInt64() : null)
            { ManualAddress = item.TryGetProperty("manualAddress", out var manual) && manual.ValueKind == JsonValueKind.True }).ToArray();
        if (adapters.Length > 128) throw new InvalidDataException("NetworkAdapterLimit");
        var selected = SelectAdapter(adapters, requested);
        if (selected is null) return new(requested.HasValue ? "AdapterChanged" : adapters.Any(item => item.Physical && item.Up && item.Id != Guid.Empty) ? "AdapterChoiceRequired" : "NoAdapter",
            Candidates: adapters.Where(item => item.Physical && item.Up && item.Id != Guid.Empty).ToArray());
        if (selected.ManualAddress) return new("ManualNetworkRequired");
        var name = "月语联网-" + Guid.NewGuid().ToString("N")[..8];
        output = await _query(BuildCreateScript(selected.Id, name), token).ConfigureAwait(false);
        if (output.Length > 65536) throw new InvalidDataException("NetworkSetupReplyTooLarge");
        using var created = JsonDocument.Parse(output);
        root = created.RootElement;
        code = root.GetProperty("code").GetString() ?? "CreationFailed";
        var resultSwitch = root.TryGetProperty("switch", out var data) && data.ValueKind == JsonValueKind.Object
            ? HyperVResourceManager.ParseSwitches(data.GetRawText()).Single() : null;
        if (code is "Created" or "Reused" && resultSwitch?.Type != "External") throw new InvalidDataException("NetworkReadbackInvalid");
        return new(code, resultSwitch, ErrorType: ErrorType(root), HResult: ErrorNumber(root),
            RollbackFailed: root.TryGetProperty("rollbackFailed", out var rollback) && rollback.ValueKind == JsonValueKind.True);
    }

    private static string? ErrorType(JsonElement root) => root.TryGetProperty("errorType", out var field) && field.ValueKind == JsonValueKind.String ? field.GetString() : null;
    private static int ErrorNumber(JsonElement root) => root.TryGetProperty("hresult", out var field) && field.ValueKind == JsonValueKind.Number ? field.GetInt32() : 0;

    public static string ReadStateScript => """
        $ErrorActionPreference='Stop'
        $reply=@{code='QueryFailed';switches=@();adapters=@();usableExternalSwitches=@()}
        try {
          if($null -eq (Get-Module -ListAvailable Hyper-V | Select-Object -First 1)) { $reply.code='ModuleUnavailable' }
          else {
            Import-Module Hyper-V -ErrorAction Stop
            $vmms=Get-Service vmms -ErrorAction SilentlyContinue
            if($null -eq $vmms) { $reply.code='VmmsUnavailable' }
            else {
              if($vmms.Status -ne 'Running') { Start-Service vmms -ErrorAction Stop }
              $reply.code='Ready'
              $allSwitches=@(Get-VMSwitch -ErrorAction Stop)
              $reply.switches=@($allSwitches | ForEach-Object { @{name=$_.Name;type=[string]$_.SwitchType} })
              $default=@($reply.switches | Where-Object { $_.name -eq 'Default Switch' -and $_.type -eq 'Internal' })
              if($default.Count -eq 0) {
                $active=@(Get-NetAdapter -Physical -ErrorAction Stop | Where-Object { $_.Status -eq 'Up' -and $_.HardwareInterface -and -not $_.Virtual })
                $reply.usableExternalSwitches=@($allSwitches | Where-Object SwitchType -eq 'External' | Where-Object {
                  $switch=$_;@($active | Where-Object InterfaceGuid -eq $switch.NetAdapterInterfaceGuid).Count -eq 1
                } | ForEach-Object { @{name=$_.Name;type=[string]$_.SwitchType} })
              }
              if($default.Count -eq 0 -and $reply.usableExternalSwitches.Count -ne 1) {
                $routes=@(Get-NetRoute -DestinationPrefix '0.0.0.0/0' -ErrorAction SilentlyContinue)
                $family='IPv4'
                if($routes.Count -eq 0) { $routes=@(Get-NetRoute -DestinationPrefix '::/0' -ErrorAction SilentlyContinue);$family='IPv6' }
                $reply.adapters=@($active | ForEach-Object {
                  $adapter=$_
                  $route=@($routes | Where-Object InterfaceIndex -eq $adapter.ifIndex | Sort-Object RouteMetric)
                  $ip=Get-NetIPInterface -InterfaceIndex $adapter.ifIndex -AddressFamily $family -ErrorAction SilentlyContinue | Select-Object -First 1
                  $metric=$null
                  if($route.Count -gt 0 -and $null -ne $ip) { $metric=[long]$route[0].RouteMetric+[long]$ip.InterfaceMetric }
                  $manual=@(Get-NetIPAddress -InterfaceIndex $adapter.ifIndex -ErrorAction Stop | Where-Object PrefixOrigin -eq 'Manual')
                  @{id=[string]$adapter.InterfaceGuid;name=$adapter.Name;description=$adapter.InterfaceDescription;physical=[bool]$adapter.HardwareInterface;up=$true;metric=$metric;manualAddress=($manual.Count -gt 0)}
                })
              }
            }
          }
        } catch { $reply.code='QueryFailed';$reply.errorType=$_.Exception.GetBaseException().GetType().Name;$reply.hresult=$_.Exception.GetBaseException().HResult }
        $reply | ConvertTo-Json -Depth 5 -Compress
        """;

    public static string BuildCreateScript(Guid adapterId, string ownedName)
    {
        if (adapterId == Guid.Empty || !Regex.IsMatch(ownedName, "\\A月语联网-[a-f0-9]{8}\\z", RegexOptions.CultureInvariant)) throw new ArgumentException("InvalidNetworkCreationIdentity");
        return $$$"""
            $ErrorActionPreference='Stop'
            $ownedName='{{{ownedName}}}'
            $adapterId=[guid]'{{{adapterId:D}}}'
            $created=$null
            $creationAttempted=$false
            $reply=@{code='CreationFailed'}
            try {
              Import-Module Hyper-V -ErrorAction Stop
              $adapter=@(Get-NetAdapter -Physical -ErrorAction Stop | Where-Object InterfaceGuid -eq $adapterId)
              if($adapter.Count -ne 1 -or $adapter[0].Status -ne 'Up' -or -not $adapter[0].HardwareInterface -or $adapter[0].Virtual) { throw 'NetworkAdapterChanged' }
              $adapter=$adapter[0]
              $existing=@(Get-VMSwitch -SwitchType External -ErrorAction Stop | Where-Object NetAdapterInterfaceGuid -eq $adapterId)
              if($existing.Count -eq 1) { $reply=@{code='Reused';switch=@{name=$existing[0].Name;type=[string]$existing[0].SwitchType}} }
              else {
                if($existing.Count -gt 1 -or $null -ne (Get-VMSwitch -Name $ownedName -ErrorAction SilentlyContinue)) { throw 'NetworkIdentityConflict' }
                $manual=@(Get-NetIPAddress -InterfaceIndex $adapter.ifIndex -ErrorAction Stop | Where-Object PrefixOrigin -eq 'Manual')
                if($manual.Count -gt 0) { throw 'ManualNetworkConfiguration' }
                $creationAttempted=$true
                $created=New-VMSwitch -Name $ownedName -NetAdapterName $adapter.Name -AllowManagementOS $true -Confirm:$false -ErrorAction Stop
                $current=Get-VMSwitch -Id $created.Id -ErrorAction Stop
                if($current.Name -ne $ownedName -or [string]$current.SwitchType -ne 'External' -or $current.NetAdapterInterfaceGuid -ne $adapterId) { throw 'NetworkReadbackMismatch' }
                $management=@(Get-VMNetworkAdapter -ManagementOS -ErrorAction Stop | Where-Object SwitchId -eq $created.Id)
                if($management.Count -lt 1) { throw 'HostNetworkAdapterMissing' }
                $reply=@{code='Created';switch=@{name=$current.Name;type=[string]$current.SwitchType}}
              }
            } catch {
              $failure=$_.Exception.GetBaseException()
              $reply=@{code='CreationFailed';errorType=$failure.GetType().Name;hresult=$failure.HResult}
              if($failure.Message -eq 'ManualNetworkConfiguration') { $reply.code='ManualNetworkRequired' }
              elseif($failure.Message -eq 'NetworkAdapterChanged') { $reply.code='AdapterChanged' }
              if($null -ne $created) {
                try {
                  $current=Get-VMSwitch -Id $created.Id -ErrorAction Stop
                  $inUse=@(Get-VM -ErrorAction Stop | Get-VMNetworkAdapter -ErrorAction Stop | Where-Object SwitchId -eq $created.Id)
                  if($current.Name -eq $ownedName -and $current.NetAdapterInterfaceGuid -eq $adapterId -and $inUse.Count -eq 0) { Remove-VMSwitch -VMSwitch $current -Force -Confirm:$false -ErrorAction Stop }
                  else { $reply.rollbackFailed=$true }
                } catch { $reply.rollbackFailed=$true }
              } elseif($creationAttempted) {
                try { if($null -ne (Get-VMSwitch -Name $ownedName -ErrorAction SilentlyContinue)) { $reply.rollbackFailed=$true } }
                catch { $reply.rollbackFailed=$true }
              }
            }
            $reply | ConvertTo-Json -Depth 4 -Compress
            """;
    }
}
