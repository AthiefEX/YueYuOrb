# Console viewport, NCSI and GPU-P evidence — 2026-11-08

## Implemented

- Keep the native VMConnect top-level HWND hierarchy intact. The branded shell
  owns and clips it without reparenting the RDP ActiveX control.
- Reconcile live desktop-pane insets every 150 ms. VMConnect can change toolbars,
  dimensions and its window region after enhanced-session connection completes.
  Skip native writes only when both the requested geometry and actual native
  geometry/region match. Stop the timer on disposal.
- Regression probe clears the native region and resizes/moves the native window.
  Assert exact recovered crop, unchanged desktop origin and viewport dimensions.
  Native toolbar dimensions may legitimately change during connection.

## Fresh verification

- Release app/probe build: 0 warnings, 0 errors.
- Windows Hyper-V tests: 87 passed; UI desktop-session/VMConnect tests: 42 passed.
- Real console probe passed bounds, full-size/scroll-to-end, startup concealment,
  native hierarchy, exact crop recovery, external resize recovery, icon tooltips,
  settings menu, 30-second live connection and close callback.
- An initial probe required the old outer native frame dimensions to remain
  fixed. Real enhanced-session connection removed native toolbar space, making
  that assertion invalid. The final assertion verifies desktop viewport edges
  and origin instead. This does not claim visual verification on all DPI setups.
- Self-contained x64 publish: 1.4.10, artifacts/console-health/publish/win-x64.
- No full-solution test run in this hotfix; no GitHub push or repository commit.

## Host proxy and guest networking

- Guest DNS probe returned Clash Fake-IP addresses while HTTP connectivity worked.
- repair-ncsi-proxy.ps1 validated and applied two blacklist exceptions only:
  +.msftncsi.com and +.msftconnecttest.com. It updated runtime/generated/global
  merge configs, reloaded the same-user core through its existing named pipe,
  and saved DPAPI-protected backups under artifacts/ncsi-proxy-backup-20261108.
  Those backups and proxy configuration files are not distributed in packages.
- Guest DNS cache flush, exact Microsoft DNS answer and exact HTTP content pass.
- Windows Internet profile still reported non-Internet on the latest probe.
  Do not claim the guest network icon has been restored.
- refresh-guest-connectivity.ps1 is present and running inside the guest, but
  result.json is absent. It may be awaiting the guest UAC prompt. The script
  refreshes NlaSvc and previously running dependents, and reopens Task Manager
  only if already open. No VM reboot or NIC disable is performed.
- The temporary Guest Service Interface enable was restored to disabled.

## GPU-P: verified capability versus native monitoring

- Authenticated guest identity and host/Agent transport pass.
- NVIDIA RTX 4070 SUPER is present without a device-manager problem code.
- Explicit NVIDIA hardware DXGI adapter selection and D3D11 device creation at
  feature level 11_0 or higher pass in the latest probe.
- Strict host/guest DriverVersion equality fails; this is metadata, not proof
  that hardware rendering failed.
- GPU performance-counter instance checks passed previously but failed in the
  latest run. Counter availability is not reliably verified. No synthetic zero
  or Task Manager GPU-page restoration is claimed.
- User confirms the Performance sidebar has no GPU. Microsoft documents that
  GPU-P guests have no local VidMm/VidSch; Task Manager obtains GPU graphs from
  those components. Therefore hardware acceleration does not guarantee a native
  GPU Performance page. No driver replacement or registry workaround was used.

Sources:
- https://learn.microsoft.com/en-us/windows-hardware/drivers/display/gpu-paravirtualization
- https://devblogs.microsoft.com/directx/gpus-in-the-task-manager/
- https://learn.microsoft.com/en-us/troubleshoot/windows-server/networking/troubleshoot-ncsi-guidance

Remaining: confirm guest administrator refresh completion and Internet profile;
user visual console verification; Windows 11/mixed-DPI validation; actual games
or sustained GPU workloads. Native Task Manager GPU-page support remains a
platform limitation, not an implemented application feature.
