# Console viewport and GPU evidence - 2026-11-08

## Console changes

- Embedded VMConnect starts without ShellExecute and requests hidden startup.
  VMConnect can call Show itself; a process-scoped native creation/show guard
  uses DWM cloaking and offscreen placement while initializing, then reveals
  the initialized HWND offscreen immediately before embedding.
- Preserve the whole VMConnect HWND hierarchy. Its desktop pane alone did not
  repaint reliably when reparented in earlier real probes.
- Fixed desktop raster at configured pixel resolution, clipped by a native host.
  The WPF horizontal and vertical scrollbars use existing SettingsScrollBarStyle.
  Resizing only changes the viewport, not the guest desktop dimensions.
- Maximum outer dimensions equal desktop pixels converted to current DPI plus
  the actual shell allowance (16 DIP width; 94 DIP height). Minimum dimensions
  follow the local session window. DPI changes recalculate bounds.
- Remove the inner 10 DIP gutter; remove native client/window edge styles.
  Apply frame-change notification once, not on every resize/scroll, and skip
  unchanged native positions to reduce border repaint/flicker.
- Closing during startup also cleans up the owned connection process.

## Evidence

- Release app/probe build: zero warnings/errors.
- Focused Windows Hyper-V tests: 87 passed.
- Focused UI desktop session/settings tests: 37 passed.
- Real VMConnect probes pass window visibility, reduced viewport scroll ranges,
  scroll-to-end, no scrollbars at full configured resolution, maximum window
  constraints, hidden/offscreen native state before embedding, icon tooltips,
  settings popup and process-close callback.
- Repeated final real probes passed. The state probe checks concealment before
  attachment; it is not a high-frame-rate recording proving no transient frame
  on every Windows/GPU/DPI combination. User visual verification remains useful.

## GPU investigation

Real authenticated guest probe:
- Guest identity and transport handshake passed.
- RTX 4070 SUPER device present with ConfigManagerErrorCode 0.
- Explicitly enumerate DXGI adapters, select NVIDIA hardware (not software),
  and create a D3D11 hardware device at feature level 11_0 or above: PASSED.
- Strict metadata version comparison to host 32.0.16.2112 did not pass.
- GPU performance counter query did not complete successfully; no claim that
  the Task Manager GPU page has been restored.

Task Manager visibility depends on WDDM/driver performance data and is separate
from successfully creating a hardware D3D11 device:
https://devblogs.microsoft.com/directx/gpus-in-the-task-manager/

No graphics drivers were replaced and no guest restart/power operation was
performed during these probes. Game performance and Task Manager GPU graphs
remain unverified. Windows 10/11 client GPU-P remains experimental.
