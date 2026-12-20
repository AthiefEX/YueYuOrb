# Hyper-V network repair and automatic desktop entry

User approved the combined approach on 2026-11-08. Implementation and review use
the current model, existing checkout and WPF styling. No GitHub push or commit.

Add repair actions to selected VM settings and the branded console menu. Check
guest route, DNS, exact Microsoft HTTP probe and actual Internet profile through
the paired Agent. Attempt guest DNS flush and one VM-scoped adapter reconnect
only when checks fail. Restore the exact original switch even on cancellation;
never power-cycle the VM. Report independent network reachability and Windows
status. Proxy configuration changes require a separate explicit action and must
not silently change shared host settings.

Provide per-VM local-account credentials through a PasswordBox. Store passwords
only in Windows Credential Manager, scoped to current user and VM GUID. Use
PowerShell Direct over VMBus with credentials through stdin, never arguments,
logs, tasks, plain settings or files. Test credentials before replacing saved
ones. Configure guest auto-logon using LSA DefaultPassword and Winlogon metadata;
do not write a plaintext registry password or change account passwords. Disabling
auto-logon deletes only product-owned auto-logon configuration. Keep existing
console close/save/reconnect policy and all other environment fields.

Cold-boot auto-logon and enhanced-session reauthentication are separate acceptance
criteria. Investigate VMConnect's actual credential support. Preserve enhanced
mode and file redirection; do not guess a credential target, inject keyboard
input, weaken host policy or silently replace the transport. If unsupported,
report enhanced reconnect as unimplemented, not proven by package/test success.

New fields default off and SchemaVersion remains 1. All VM operations bind to
explicit VM identity; busy operations cannot switch targets or overlap. Network
repair remains usable without saved admin credentials when Agent is reachable.
User knows the existing guest password and will enter it locally; no password in
chat. Real auto-logon acceptance therefore requires that local setup.

## Approved authenticated-RDP extension (2026-11-08)

User approved network-based authenticated RDP and first-use Windows certificate
confirmation. Keep AuthenticationLevel=2 and system validation, never install roots
or substitute a TLS parser. Native VMConnect remains an explicit fallback.
UseAuthenticatedRdp defaults true but takes effect only with locally tested/saved
per-VM credentials. Missing credentials preserve original behavior; schema stays 1.

Verify Default Switch management adapter MAC and host IPv4, then allow guest TCP
3389 only from that host to the exact guest address. Do not guess a gateway, widen
scope or modify foreign rules. Configure via authenticated PowerShell Direct.
Separate Windows RDP ActiveX helper reads protected credentials directly in memory;
VM-bound loopback relay forwards encrypted traffic without decrypting it. Windows
owns certificate confirmation/cache. Preserve folder sharing, resolution, scrolling
and branded chrome. Unexpected client failure must not power off VM or crash app.
