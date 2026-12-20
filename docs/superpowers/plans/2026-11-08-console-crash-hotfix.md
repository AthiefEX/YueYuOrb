# Console connection crash hotfix - 2026-11-08

## Report and evidence

The user reported the new console disappearing after opening. Windows Application
events 1000/1026 identified vmconnect.exe terminating in mstscax.dll with access
violation 0xc0000005. The managed stack entered IMsRdpClient9.Connect from the
InteractiveSessionForm.OnShown callback. The floating-orb process was not the
faulting application in that report.

An unwrapped native VMConnect connection remained alive for 20 seconds.
The previous wrapper changed the native form into WS_CHILD with SetParent during
startup. Short probes only checked initial layout and could miss deferred RDP
initialization. This risky parenting path has been removed.

## Changes

- Preserve VMConnect as a top-level form with its original RDP control hierarchy.
- Assign the branded shell as native owner, position its desktop at the shell
  viewport and crop native chrome with SetWindowRgn. No SetParent or WS_CHILD.
- Preserve fixed desktop resolution, themed scrollbars, maximum-size bounds,
  icon actions, settings popup and native startup concealment.
- Wait for owned viewport initialization before revealing the native window.
- Dispose event subscriptions and region resources through the window lifecycle.
- If the native connection exits abnormally, keep the branded window visible
  with the exit code rather than silently closing it. The existing policy
  continues to skip VM power actions for an abnormal connection-process exit.

## Verification

- First new real connection soak: 30 seconds, passed; close callback passed.
- Second new real connection soak: 45 seconds, passed; close callback passed.
  It also checks native WS_CHILD is absent, resizing, scroll ranges,
  full-resolution scrollbar hiding, maximum bounds, menu and icon tooltips.
- Release app/probe builds have zero warnings/errors.
- Desktop-session/settings focused UI tests: 37 passed.
- Hyper-V Windows focused tests: 87 passed.

The native stack does not by itself prove the complete internal mstscax cause.
Removing cross-process reparenting and passing live soak tests supports this
hotfix, but Windows 11, mixed DPI, native modal dialogs and extended reconnect
cycles still need hands-on verification. No GPU, guest disk or power configuration
was changed by these tests.
