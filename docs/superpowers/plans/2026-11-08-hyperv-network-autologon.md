# Hyper-V Network Repair and Automatic Desktop Entry Implementation Plan

> **For agentic workers:** Use executing-plans inline. Current model implements,
> verifies and reviews; no subagents. Steps use checkbox syntax for evidence.

**Goal:** VM-scoped network repair and protected automatic guest login.
**Architecture:** Paired Agent for read-only network checks; host reconnect for
repair. Windows Credential Manager and PowerShell Direct for guest LSA setup.
**Tech Stack:** WPF, .NET 10, WinCred/LSA, Hyper-V PowerShell/PowerShell Direct.
**Spec:** ../specs/2026-11-08-hyperv-network-autologon.md

## Constraints and review focus
- Preserve dirty work, settings schema 1 and Windows 10 22H2/11 x64.
- Never save or log credentials outside protected credential stores.
- No VM shutdown/restart without an explicit test request; no automatic push.
- Wrong VM, cancellation during reconnect, missing Agent, invalid credentials,
  preexisting foreign auto-logon and unavailable enhanced credentials must fail
  visibly without touching unrelated environments.

### Task 1 — Network repair
- [x] Add failing tests for healthy no-op, stale status/reconnect, partial failure,
  target binding and cancellation restoration.
- [x] Implement HyperVGuestChecks, HyperVNetworkRepair and injectable host adapter.
- [x] Add selected-VM and console-menu actions with progress, busy guard and errors.
- [x] Run tests and real guest checks; record actual Internet state.

### Task 2 — Protected login configuration
- [ ] Add failing tests for VM-scoped credential store lifecycle and validated
  local usernames, script selection, missing credential, owned cleanup, secret
  stdin only and preserving unrelated environment configuration.
- [x] Implement WindowsGuestCredentialStore, HyperVGuestAdministration runner and
  guest LSA auto-logon scripts. Add local PasswordBox, test/save, enable/disable
  and forget actions. Empty password fields must never overwrite saved values.
- [x] Verify builds and tests; leave real credential-dependent tests pending until
  user enters the password in software. Never extract installation passwords.

### Task 3 — Native reconnect capability and delivery
- [ ] Verify native VMConnect credential reuse separately from cold-boot login.
- [x] Preserve enhanced mode if not supported; record exact capability gap.
- [x] Run focused regressions and Release build, self-review failure/cleanup paths.
- [x] Publish a full portable test package, run real settings smoke, update evidence.
- [ ] Record cold boot, saved-state restore and view-only reconnect acceptance as
  passed only after real tests; do not infer success from mocked tests or packaging.

## Evidence and current completion

- RED: new network and credential tests initially failed for absent types.
- GREEN: 6 network orchestration tests, 6 native credential/script tests.
  Windows credential round-trip uses random test VM IDs and a synthetic password;
  checks content, VM isolation and idempotent deletion, then cleans up.
- Real production network entry on VM 8f10b015-1df9-4682-8a18-a32d76d9f119
  passed route, DNS, HTTP, Windows Internet and NCSI DNS checks without reconnect.
- Explicitly exercised production reconnect on that VM: exact adapter/switch
  identity was restored and the subsequent guest check returned healthy=True.
- Real settings probe passes lifecycle, simple/full settings and password target
  isolation (retain during status polling, clear when changing VM).
- Guest PowerShell script parsed and its LSA helper compiled under Windows
  PowerShell 5.1 without executing any LSA operation on the host.
- Full Release suite: Core 202 + Infrastructure 143 + Windows 245 + UI 714 =
  1304 passed. Full Release build: 0 warnings, 0 errors.
- Published 1.4.12 app smoke: startup.complete, settings opened, primary alive,
  second instance exited 0. Artifacts: artifacts/network-login.
- Portable SHA256: 8260b4c93fb302da279f1b1169f8255d99de5b8eef10713b0a4517a436087bcf.

Rulings / limitations:
- Existing dirty checkout preserved; no commits, no subagents and no push.
- Host proxy configuration is not silently rewritten by repair. Fake-IP mismatch
  is diagnosed with exact exception guidance. The separate one-click proxy
  compatibility action remains unimplemented.
- Host credentials are scoped to VM and usable for PowerShell Direct. They are
  NOT currently injected into VMConnect or claimed to authenticate its guest RDP
  session. RdpOptions has no guest credential property in the inspected installed
  version. Host-management credentials in VMConnect metadata are not evidence
  of guest login support. No guessed TERMSRV credential target or weakened host
  policy was introduced. Enhanced reconnect remains unimplemented/unverified.
- User has been asked to enter the existing guest password locally in the new
  settings UI. No real guest credential test or LSA enable/disable/cold boot has
  been performed yet. Owner-check script guards exist; real rollback/foreign
  configuration tests remain pending. Do not mark Task 2's acceptance complete.
- Saved-state and view-only reconnect still use the existing implementation;
  new automatic-entry acceptance is pending real credential setup and tests.
- Windows 11/mixed DPI not hands-on tested in this feature.

## Follow-up evidence — authenticated desktop entry, 1.4.13

This section supersedes the earlier 1.4.12 capability/status limitations above.
Current model implements, verifies and self-reviews; no subagents, commit or push.
User approved authenticated RDP and standard first-use certificate confirmation.

- [x] Real locally saved credential validation and owned guest LSA setup succeeded;
  no plaintext Winlogon password, no restart, no password in chat/logs/arguments.
- [x] Discard WTSConnectSession solution: API success did not unlock the desktop.
- [x] Verified Default Switch host scope, guest host-only firewall with restore,
  raw encrypted loopback relay and separate standard Windows RDP ActiveX helper.
- [x] AuthenticationLevel=2, Windows certificate confirmation/cache. User confirmed
  fingerprint; subsequent two real openings needed no password input.
- [x] Real RdpLoginComplete and authenticated WTS active/unlocked identity.
- [x] Exact folder share readback. RED: native drive BSTR has trailing NUL; added
  six regression cases. GREEN: normalize terminators and match exact root only.
- [x] Real branded-console openings with 30s and 60s stability, bounds, scrollbars,
  hidden startup, caption removal/reset recovery, crop, menu and close callback.
- [x] PS5.1 parses script and compiles fixed WTS/LSA helpers, no host LSA actions.
  Short stdin bootstrap avoids Windows command-line length limit.
- [x] Full serial Release: Core 204 + Infrastructure 143 + UI 714 + Windows 255 =
  **1316 passed**; solution build **0 warnings, 0 errors**.
- [ ] Real cold boot, saved-state recovery, certificate change, Windows 11 and
  mixed DPI acceptance. Do not substitute packaging or unit tests for these.

Rulings:
- Auto-review rejected gateway-derived firewall scope; replaced with verified
  host switch/interface/MAC scope, accepted and executed on real guest.
- Auto-review rejected AuthenticationLevel=0/custom TLS parser; abandoned entirely.
  Shipped path retains Windows certificate validation and user confirmation.
- Earlier window disappearance came from the test harness intentionally closing
  after validation; production contains no such timeout. VM remained Running.
- Windows GAC RdpClientInterop supplies COM metadata, never copied into package.
  Missing metadata yields visible failure; original console remains available.
- Preserve unrelated dirty work/configuration, schema 1, existing close policies.

Late lifecycle regression:
- The second 60s run passed desktop/sharing/stability, but its close callback
  timed out. Thread-stack evidence showed WinForms' default exception dialog in
  AxHost.InPlaceDeactivate during teardown, leaving the isolated helper alive.
- Registered a safe UI exception handler: during close log only exception type
  and continue teardown; live failures close only the client with failure status.
  No raw COM message, password or modal framework dialog. Real repeat after fix
  passed desktop/share/15s soak/close callback and left no client process.
- Final self-contained SessionClient repeated real desktop/share/30s soak/close
  callback successfully. Published main app smoke passed startup, settings and
  single-instance behavior. Portable output is artifacts/authenticated-rdp,
  version 1.4.13, includes WindowsDesktop runtime for the new helper; Agent hash
  manifest matches the unchanged compatible Agent payload.
- One final test run overlapped native desktop/smoke probes and failed the
  foreground-sensitive outside-click test. No production popup code changed;
  rerun with all other interactive probes stopped, recording results separately.
- Clean serial final rerun: 204 Core + 143 Infrastructure + 714 UI + 255 Windows
  = 1316/1316 passed; Release build 0 warnings/0 errors. No popup test/code changes.
- Final portable ZIP: artifacts/authenticated-rdp/YueYuOrb-1.4.13-authenticated-rdp-win-x64-portable.zip
  (294824931 bytes, 1400 entries); required app/client/runtime/docs entries match
  publish-directory content hashes. SHA256:
  0976d79e697536f3ddb742fcbb64c42c033cb7ba6a89af56066872a24b99db6b.
