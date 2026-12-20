# Hyper-V console UI - 2026-11-08

## Delivered

- Reuse local desktop session window brushes, border, caption and toolbar styles.
- Left power, save-state and resume/start icons, with 600 ms delayed tooltips and
  accessible names. Serialize power actions and prevent close during an action.
- Right vertical-ellipsis popup: resolution presets, pin/unpin, repaint and more
  desktop session settings. Resolution preferences are saved for the next connection.
- Preserve VMConnect's internal HWND hierarchy while clipping its native command
  strips. Reparenting the desktop subpane alone stopped painting in real probes.
- Settings fallback consoles and registered environment views use the same wrapper.
- Retain the existing configured console-close policy and shared-drive lease.
- Preserve Chinese VM names across the Windows PowerShell process using explicit
  UTF-8 output and stream decoding.

## Evidence

- App/probe Release build: 0 warnings, 0 errors.
- Windows focused console/sharing/encoding tests: 11 passed.
- UI desktop-session and settings-window tests: 35 passed.
- Real VMConnect probe: window visible, resizing, icon/tooltip contracts, popup
  expansion and process-close callback checked. No VM power commands were invoked.
- Real screenshot inspected: native toolbars clipped; branded icons and popup
  rendered. Native dialogs/active desktop input, live power commands and mixed DPI
  are not end-to-end verified in this change.
- Earlier full-suite subtitle queue test failure remains unresolved; no claim of
  a fully passing whole-project suite is made for this build.

## Implementation review

Native VMConnect remains the transport; it is not replaced by a mock desktop.
The window waits for VMConnect startup before taking ownership of its HWND.
Closing the wrapper posts a normal native close and releases temporary sharing
only after the process exits. Failure to attach releases the lease and requests
native close. Reopening while close policy is running returns a clear status.

## Manual follow-up

Verify live guest keyboard/mouse, enhanced-session reconnect, clipboard and sharing;
check dark/light themes and mixed-DPI monitors; test shutdown/save/resume on a
disposable guest. Native modal connection dialogs may need further integration.
