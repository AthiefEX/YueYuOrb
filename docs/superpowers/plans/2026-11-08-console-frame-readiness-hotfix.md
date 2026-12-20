# Console frame readiness hotfix - 2026-11-08

## New evidence, distinct from the earlier native crash

The user confirmed only the console disappeared; the orb stayed alive.
Their screenshot reports "VMConnect desktop view not found".
The latest application instance was the 1.4.8 console-crash-hotfix build.
No new matching Application event was returned for this attempt; the prior
mstscax access violation event was older and is not proof of this failure.

A real invocation of "Open view" in the user's running settings window captured:

| Class | Size | Direct children |
| --- | --- | --- |
| WindowsForms10.Window.* main form | 300x300, later 656x508 | 0, then 1, 2, 5 |
| RdpClipRdrWindowClass | 256x100 | 0 |
| RDPSoundDVCWnd | 136x39 | 0 |
| WPF/IME helper windows | various | 0 |

The old selector accepted the first top-level window at least 100x100.
The clipboard helper satisfied that condition, had no desktop children, and
could be enumerated before the actual form. A fixed startup delay also did
not ensure the form's desktop was ready. On attachment failure the wrapper
called Close, explaining a disappearing console without an application crash.

## Fix

- Restrict candidates to the WinForms console-frame class and choose the largest
  matching form; reject clipboard, sound, WPF helper and IME classes.
- Require a real desktop-sized child pane and at least three direct controls.
  Wait up to 30 seconds for that structural readiness instead of sleeping a
  fixed interval. The concealment guard now ignores auxiliary windows.
- Preserve the branded window with the error text/tooltip when initialization
  fails, disable unavailable actions, and clean up only the owned native viewer.
  Keep its Process object valid until that error window closes.
- Do not alter VM/GPU/disk/power settings.

## Verification

- Five regression cases cover the observed helper/native-frame class names.
- Focused UI desktop-session/window tests: 42 passed.
- Release app/probe build: zero warnings/errors.
- Real connection soaks: 60 seconds passed, followed by 30 seconds passed after
  the final readiness/error-page changes. Both cover viewport bounds/scrollbars,
  hidden startup, top-level hierarchy, menu/tooltips and close callback.
- Separate headless-process failure probe: passed. The real WPF console stays
  visible with the initialization error. This is failure-UI evidence only,
  not a successful desktop backend test.

The real production trace identified the relevant window race. Probes and
regression tests do not guarantee every Windows/DPI/credential-dialog variation;
retain startup errors instead of closing silently if another variation occurs.
