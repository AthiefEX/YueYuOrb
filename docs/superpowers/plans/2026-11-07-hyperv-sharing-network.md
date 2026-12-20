# Hyper-V network and host-file sharing

Request: per-environment host disk/folder selection and usable guest internet.

Design: reuse enhanced-session drive redirection. Whole roots redirect directly; folders receive temporary DOS drive letters owned by the console lifetime. Never redirect `*`, never create public SMB shares, and never grant guest access to unselected roots. Sharing is opt-in, read/write, saved per environment, and requires reconnecting an existing console. Guest apps still require their own runtime, drivers, licensing and GPU support. Folder reparse points retain normal Windows behavior.

Network investigation: current VM 8f10b015-1df9-4682-8a18-a32d76d9f119 was Saved. Default Switch connected, HNS/SharedAccess running, host gateway 172.21.96.1/20. After resume it obtained 172.21.103.205 and authenticated Agent proof succeeded. This proves DHCP and Agent connectivity, not internet access.

Implementation sequence:
1. Add failing regression tests for explicit redirection, unsafe input, temporary folder mapping cleanup and saved preferences.
2. Implement scoped mapping leases, console redirection and settings controls.
3. Add authenticated guest network checks (route, DNS, web), without exposing guest text or credentials.
4. Run focused/full tests, Release build and actual mapping/guest probes; publish separate testing output.
5. Record observed evidence and remaining manual checks. No GitHub push.

Verification completed:
- Release build: 0 warnings, 0 errors.
- Full solution tests: Core 202, Infrastructure 143, Windows 226, UI 707; total 1278 passed.
- Host folder aliases: actual temporary-folder reads and writes, rollback on missing second path, and disposal cleanup passed.
- Actual VMConnect RdpOptions saved a temporary folder drive selection and independently read it back; previous resource selection restored after probe, alias removed.
- Guest authenticated route, DNS and HTTP probes all passed after resume. No host firewall, proxy or NAT reset performed.
- Test executable: `D:\FloatDesk\artifacts\sharing-network-test\publish\win-x64\YueYuOrb.exe`. Existing validated Broker/Agent/SessionClient/MCP payload retained; guest Agent does not require redeployment for this host-only sharing change.
- Existing running user instance left intact. Published-app startup smoke was not rerun against it. Full UI suite includes real settings-window lifecycle regression.

Limits: actual enhanced-session guest redirected-file access, interactive folder picker, third-party apps/games and Windows 11 still require manual checks. Host configuration roundtrip and mapping tests do not establish these results. Folder aliases are Windows-session scoped; reconnect VMConnect in the same user/elevation context as YueYu.
