# Desktop session settings and GPU recovery - 2026-11-08

## Settings changes

- Default simple mode: automatic Windows installation, environment selection and
  local/Hyper-V environment options, VM inventory and hardware controls.
- Full mode also shows startup applications, task editor, Hyper-V system components,
  manual creation/template tools, Agent pairing, diagnostics and activity.
- Display mode is retained in DesktopSessionSettings.ShowAdvancedSettings when
  settings are applied. SchemaVersion remains 1; missing fields default to false.
- EnvironmentProfile.GpuSharingEnabled records per-environment configuration.
  Environment toggle performs GPU-P changes immediately with elevation, then saves
  the successful preference. A failed operation restores the previous toggle.
- Automatic ISO installation offers GPU-P before initial boot. Image deployment
  can finish without booting; the environment is registered first, then GPU setup
  runs, then initial boot and Agent readiness checks proceed. GPU setup failure is
  reported without deleting a successfully deployed Windows VM.
- CPU/memory editing for existing VMs is separate from installation defaults.

## Reported failure investigation

Real host query: VM 8f10b015-1df9-4682-8a18-a32d76d9f119 was Running, status OK,
4 GiB assigned, GPU partition present, guest-controlled cache enabled and MMIO
1 GiB / 32 GiB. Integration heartbeat was OK. No recent matching VMMS/Worker
errors were returned. This does not prove accelerated rendering works.

Actual Agent discovery timed out. Cancellation disposed its socket, resulting in
misleading socket error 10038. The connector now preserves timeout/cancellation;
discovery reports that the VM is running but Agent is unavailable.

A separate production-host defect was reproduced: once the active automation
runtime entered Reconnecting, clicking the environment always returned
"desktop not ready" without reopening the view or reauthenticating.
Hyper-V environments without an active task now disconnect stale automation and
create a new authenticated generation. This does not power off the guest or
replay tasks. Paused sessions preserve pause; other backend behavior is retained.

## Evidence

- New reconnection regression failed before the fix and passed afterwards.
- Focused UI desktop-session suite: 37 passed.
- Focused Windows Hyper-V suite: 85 passed.
- Focused Core session/Hyper-V suite: 35 passed.
- Release solution build: zero warnings, zero errors.
- Real SettingsWindow probe: simple/full visibility and repeated window lifecycle
  passed with default, configured and large-task settings.
- Agent authentication on the real running VM has NOT succeeded in this check.
- GPU-accelerated rendering, real ISO installation with the new GPU option,
  driver rollback and Windows 11/mixed-DPI behavior remain unverified.
- Earlier subtitle queue regression remains outside this change; no whole-suite
  passing claim is made.

## Follow-up real guest evidence

The user confirmed the Windows desktop was visible. A repair script was copied
to C:\Users\Public\YueYu-Agent-Repair using the temporary Guest Service Interface;
its original disabled state was restored afterwards. The script preserves pairing
and repairs only the current account's Agent login startup entry. The user ran it
and reported AgentRunning.

Subsequent real tests passed: signed guest identity (interactive session 2),
transport handshake and a harmless delay command with known successful outcome.
Guest checks also passed for RTX 4070 SUPER presence with device error code 0,
and the Agent HKCU Run entry.

A strict guest driver-version comparison to 32.0.16.2112 did not pass. This is not
evidence of a device failure, but matching driver metadata and actual Direct3D
rendering/performance are still unverified. Agent connectivity is now verified;
do not equate that with complete GPU acceleration validation.
