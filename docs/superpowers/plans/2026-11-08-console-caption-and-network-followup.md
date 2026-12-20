# Console native caption and guest Internet state — 2026-11-08

This follow-up supersedes the unresolved network status in the 1.4.10 hotfix.

## Native caption

The previous approach clipped the native window while retaining its caption,
thick frame, system menu and caption buttons. A real native-style assertion
failed before this change. Clipping and geometry tests alone were insufficient.

VmConnectSurface now removes those chrome styles and disables native DWM
non-client rendering. It preserves the top-level HWND/owner relationship and
RDP child hierarchy. Frame-change notification is issued only when styles
change. The existing reconciliation timer also removes chrome if VMConnect
reintroduces it. Original styles and rendering policy are retained for cleanup.
Periodic style-update failure skips the tick instead of throwing on Dispatcher.

Fresh evidence:
- App/probe Release build: 0 warnings, 0 errors.
- 87 Windows Hyper-V tests and 42 UI desktop-session/VMConnect tests pass.
- Real probe: native caption absent; deliberately restored caption removed
  again; crop and external resize recover; fixed resolution, both scrollbars,
  max bounds, menus/tooltips and close callback pass.
- Real 30-second connection soak passes; native window remains revealed.
- Actual window capture shows the guest login screen inside the branded frame,
  without the native VMConnect title bar. Unlike earlier geometry-only evidence,
  this checks the native caption state and an actual rendered connection.

## Network repair

The previous administrator refresh script finished without a successful network
refresh. It is not used as evidence of a successful repair.

The current VM has exactly one network adapter connected to Default Switch.
After verifying VM ID and switch identity, disconnected that adapter for two
seconds and reconnected it to the original switch in a finally block. No VM
power operation, host network change or driver installation occurred.

Two subsequent authenticated guest probes passed all of:
- exact expected Microsoft NCSI DNS response;
- exact expected NCSI HTTP content;
- Windows Get-NetConnectionProfile reports Internet.

The host Clash Fake-IP exceptions are persisted in runtime, generated and
global merge configuration. This is a repair to this host's proxy environment,
not a bundled global proxy modification or an unconditional promise for all
future VMs. No new VM was created for validation. Replacement proxy configs,
disabled guest NCSI policy/services and restricted networks can still cause
incorrect icons. Future installations need their own connectivity checks.

## GPU status remains unresolved

NVIDIA hardware D3D11 device creation was verified in the prior probe; the native
Task Manager Performance GPU sidebar is still absent. Counter availability was
inconsistent. No driver reinstall, GPU registry patch or fake metric was used.

Microsoft documents that GPU-P guests have no local VidMm/VidSch and that Task
Manager GPU graphs obtain their data from these components. This supports a
platform limitation explanation; it does not demonstrate that every GPU-P driver
combination behaves identically or that the requested native page was restored.

Sources:
- https://learn.microsoft.com/en-us/windows-hardware/drivers/display/gpu-paravirtualization
- https://devblogs.microsoft.com/directx/gpus-in-the-task-manager/
- https://learn.microsoft.com/en-us/windows/win32/api/dwmapi/ne-dwmapi-dwmncrenderingpolicy

## Delivery

- Self-contained x64 app: artifacts/console-chrome/publish/win-x64/YueYuOrb.exe
- Portable version: 1.4.11. Existing Agent/Broker/Client/MCP payloads retained.
- No GitHub push or commit. Full solution tests not rerun for this hotfix.
- Remaining manual coverage: Windows 11, mixed DPI, native tray icon appearance
  after interactive guest login, games and sustained GPU workloads.
