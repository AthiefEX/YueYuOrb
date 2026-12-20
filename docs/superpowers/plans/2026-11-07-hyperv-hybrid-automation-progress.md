# Hyper-V hybrid automation progress

## 2026-11-07 resumed implementation

- Added `HyperVAutomationSettings` contract and additive `AppSettings.HyperVAutomation` property; schema stays 1. No password field.
- Added seven tests for defaults, serialization round trip, resource bounds and directory validation. Focused suite: 7 passed.
- Added creation inputs in settings for storage folder, CPU, startup memory, dynamic disk capacity and switch name; these values now feed the actual create request.
- Folder selection creates a separate per-VM subdirectory. Values currently last for the settings window lifetime; applying/persisting creation defaults is not yet wired.
- Release solution built to `artifacts/hybrid-check`: 0 warnings, 0 errors. This directory is build verification output, not a portable release payload.
- Existing running application was not stopped. No VM, network switch or guest was modified during verification.
- Task 1 partial: contract integrated into AppSettings; view-model persistence and old full-settings JSON migration evidence remain.
- Tasks 2/7 partial: creation inputs wired; discovery, free-space preflight and post-creation resource editing remain.
- Network repair, unattended installation, template workflow, production guest probe, Agent deployment/pairing, desktop reconnect and GPU detection remain unimplemented/unverified.
- Tests were added alongside the first implementation in this continuation; no RED run was recorded for these seven tests.
- No commits or GitHub pushes made in this continuation.

## Resource and network management increment

- Added structured switch discovery and a settings dropdown with refresh. The selected switch feeds VM creation; create script checks it exists before allocating a disk.
- Added offline CPU/startup-memory editing with Hyper-V readback and rollback. Running VMs are rejected; disk and network are not changed by the resource button.
- Added an explicit selected-VM network reconnect action, switch validation, single-adapter guard, readback and original-switch rollback. This does not establish DHCP/NAT or prove guest internet connectivity.
- Added 8 focused resource-manager tests; combined with existing VM-manager tests, 22 passed.
- Fixed create cleanup so a pre-existing disk is rejected and only a disk created during this invocation is eligible for rollback. Fixed JsonDocument lifetime in CreateAsync.
- Settings window probe now supports same-directory build output. The first full run failed only on its hard-coded probe search path; focused real window opening/reopening passed after repair.
- Release solution build: 0 warnings, 0 errors. `git diff --check` passed (line-ending notices only).
- Changes have not been exercised against a real guest; no guest resources or network connections were changed by this implementation run.
- Installation state machine, unattended media, production guest pairing and desktop view work remain pending. This increment is not end-to-end completion.
- Final full regression after probe fix: Core 197, Infrastructure 143, Windows 204, UI 707; total 1251 passed, zero failed.

## Unattended and template increment (black-screen work deferred by user)

- Added transient offline unattended XML builder for specialize/oobeSystem, local administrator creation and one-time auto-login. XML construction escapes credential characters. No XML is written to disk or settings by this builder. This is not a bootable installer and is not yet called by the creation UI.
- Consulted Microsoft Windows Setup automation and AutoLogon documentation. The offline answer file intentionally contains no disk wipe instruction; image application/media orchestration is still pending.
- Added four unattended tests (invalid account names, XML validity/credential escaping and single-login configuration), and observed RED before implementation.
- Added template source to VM creation and a settings entry for VHDX selection. Creates an independent copy in the chosen per-VM directory, rejects attached/differencing sources and shrinking, expands capacity if required, and selects the disk as first boot device. Existing ISO path now selects DVD as first boot device.
- Added template script regression and observed RED before implementation. Combined unattended/VM manager tests: 19 passed.
- Release solution build to hybrid-check: zero warnings/errors; diff check passed.
- Agent inspection confirmed the executable still only starts the local named-pipe agent; HyperVAgentListener is not wired to a production CLI mode. Guest identity discovery and host generation binding must be implemented together before replacing the unavailable probe.
- Pending: media/image application, credential-safe bootstrap lifecycle, Agent startup/deployment, production identity discovery and pairing, real Windows guest validation. Template path is implemented but has not been run against a real VHDX in this increment.
- Final full regression: Core 197, Infrastructure 143, Windows 209, UI 707; total 1256 passed, zero failed.

## Production guest connection increment

- Replaced the AppRuntime factory's always-unavailable probe with a Hyper-V socket guest probe. Without a saved pairing key it still correctly rejects startup.
- Added nonce-bound HMAC guest discovery over the existing Hyper-V socket service. Proof binds identity, VM, service and fresh challenge; test rejects wrong key, changed session and replayed challenge.
- Added Agent `--hyperv-provision` (configuration received through stdin) and `--hyperv-guest` (DPAPI-protected per-user configuration) entries. Both validate guest registry VM ID and require an interactive session before starting the listener/executor.
- Added authenticated host generation acceptance to guest listener for production mode; legacy fixed-generation behavior remains the default. Pairing key buffers are cleared in finally on rejection/discovery/disconnect paths.
- Existing anonymous-pipe protocol integration now tests both fixed and host-generated generation bindings. These are protocol tests, not evidence of live Hyper-V socket or guest execution.
- Focused discovery/transport/backend tests: 10 passed. Release solution build: 0 warnings, 0 errors.
- Read-only real host probe: VM `3c5cf65e-880e-46df-b0bf-627f2fd7f2cf` / `月语分身-20261107-1644`, generation 2, Off. No VM started or changed.
- Pending production provisioning: trusted Agent payload delivery, host-side key creation and guest bootstrap, guest logon registration, Hyper-V socket service registration, unattended image/media orchestration, deployment wizard, real guest handshake, desktop view and final reconnect. No claim of all-features usability.
- User asked about guest readiness via asynchronous input; no passwords requested in chat. Existing guest credentials, if available, must be entered through an appropriate local UI, not logged or embedded in command arguments.
- Final full suite: Core 197, Infrastructure 143, Windows 211, UI 707; total 1258 passed, zero failed.

## Passwordless guest bootstrap increment

- Added settings actions to export a per-VM initialization directory, register the fixed Hyper-V socket service with UAC, and test signed Agent discovery.
- Export validates the published Agent executable hash, copies the self-contained payload, emits a per-file SHA256 manifest and one-time bootstrap JSON, and stores the host pairing key with DPAPI. Existing pairing keys are reused rather than silently rotated.
- Initialization package deliberately contains a pairing credential for transfer to this VM; export requires an explicit confirmation. No package generated automatically during development.
- Guest Install.cmd/Install.ps1 verifies the copied payload, installs under guest LOCALAPPDATA, passes configuration through redirected stdin to --hyperv-configure, checks exit status, registers HKCU logon startup, deletes bootstrap JSON after successful configuration and starts --hyperv-guest.
- Added configure-only mode to Agent. Manual transfer/run inside the existing passwordless guest is still necessary; no guest password is requested or changed.
- Installer test passed; complete regression: Core 197, Infrastructure 143, Windows 212, UI 707; total 1259 passed. Release solution: 0 warnings/errors.
- Published test app and self-contained Agent to artifacts/guest-bootstrap-test/publish/win-x64. Production guest bootstrap, live socket connectivity and guest task execution remain unverified; installer completion is not live handshake evidence.
- Unattended media orchestration, own Hyper-V desktop view and final black-screen reconnect remain pending.

## Real guest file delivery

- User supplied export directory F:/BaiduNetdiskDownload/YueYu-Guest-08f45b3cbf0b422d883b55ef96de095d and authorized completion.
- Read-only check found target VM 3c5cf65e-880e-46df-b0bf-627f2fd7f2cf Off and Guest Service Interface disabled.
- Enabled only the target VM Guest Service Interface (integration ID 6C09BB55-D683-4DA0-8931-C9BF705F6480) and started the target VM successfully.
- Validated bootstrap VM ID and all manifest payload hashes without printing credentials.
- Copy-VMFile delivered all 411 files to guest C:/Users/Public/YueYuGuest-08f45b3c. Command completed successfully.
- Registered host service 901aa695-6edb-4ec7-b30b-e8d29b10c321 in GuestCommunicationServices and read back ElementName YueYu Guest Agent.
- Guest interactive installer has not been executed: existing account is passwordless and no guest remote-execution credential is available. User must run C:/Users/Public/YueYuGuest-08f45b3c/Install.cmd inside the guest. No live Agent handshake claimed.

## Repeat installer and real transport repair

- User reported first run with no visible progress and second run failing to overwrite guest LOCALAPPDATA agent/clrjit.dll because another process holds it. The prior installer overwrote all files unconditionally.
- Added installer progress messages, a per-session installation mutex, hash-based skipping of identical installed files, exact executable-path matching before stopping a managed Agent for an update, and re-entry when bootstrap has already been consumed.
- Added HyperVGuestProbe diagnostic tool. Actual initial host probe failed at Socket.ConnectAsync with WSAEINVAL 10022. Ordinary Socket.Connect executed off the UI thread with disposal on cancellation established the connection; the next error was aborted receive, not a valid identity proof.
- Fixed Hyper-V endpoint Create(SocketAddress) implementations in connector/listener to deserialize the returned address instead of unconditionally throwing NotSupportedException. Real post-update handshake still requires user to run the guest repair installer.
- Generated updated Agent repair payload and PowerShell installer, validated PowerShell parse, reused original VM bootstrap, and copied all 410 repair files to C:/Users/Public/YueYuGuest-Repair.
- Targeted installer/transport/listener/discovery tests: 6 passed. Release solution build: 0 warnings/errors.
- Next user action: close old installer windows and run C:/Users/Public/YueYuGuest-Repair/Install.cmd in guest. Do not claim pairing is successful until the live probe verifies a proof.

## Real guest proof and task round trip

- User ran repaired installer; screenshot reports all four stages completed.
- Host HyperVGuestProbe returned valid proof for VM 3c5cf65e-880e-46df-b0bf-627f2fd7f2cf, interactive Windows session 1.
- Real Hyper-V socket transport handshake succeeded with a newly generated host run generation, no error.
- Acquired a five-second guest input lease, sent a 125ms Delay command, received succeeded=True, unknown=False, error=none, then released the lease. No keyboard/mouse/application operation sent.
- Repeated fresh connection/identity/handshake succeeded; this is actual guest evidence, not an anonymous-pipe simulation.
- Published a separate updated host directory under artifacts/guest-connected-test/publish/win-x64 with Broker/Client/MCP and repaired Agent payload.
- Remaining: own Hyper-V desktop view is not implemented (ShowAsync still has no view), end-to-end unattended Windows install/media orchestration and requested final black-screen reconnect remain pending. Guest proof/task success does not imply these are complete.

## Automatic offline deployment and live VM management

- Added ISO-to-new-VHD offline Windows deployment using Expand-WindowsImage, GPT EFI/MSR/OS partitions scoped exclusively to the disk returned from this invocation's Mount-VHD, UEFI boot files, Panther answer file, first-logon Agent initialization and managed VM creation/start.
- New install UI accepts image index, local account and transient PasswordBox credentials. Passwords/answer XML travel via redirected UTF-8 stdin, not process arguments or settings. Generated guest bootstrap reuses the tested installer; first-logon cleanup removes answer files and AutoAdminLogon password.
- Failure cleanup dismounts only media mounted by this invocation and removes only newly created VM/VHD; existing paths are rejected. No automatic install was executed against a real ISO during this increment.
- Important outstanding validation: correct ISO edition/index/locale, real DISM deployment and UEFI first boot, secure boot/Windows 11 requirements, guest OOBE and first-logon success, rollback after partial DISM or host interruption, and account credential lifecycle. Automatic installation is implemented but not end-to-end verified.
- UI adds automatic install progress stages. Existing styled VM list now polls actual state/CPU usage/assigned memory every 3 seconds, preserves selection, avoids overlapping refreshes and stops on hidden/unloaded panel. Native vmconnect remains separate and unmodified.
- Added automatic deployment script-scope test and live CPU/memory parsing regression. PowerShell script parsed successfully without executing disk operations.
- Full Release regression before final explicit UTF-8 adjustment: Core 197, Infrastructure 143, Windows 214, UI 707 = 1261 passed. Build: 0 warnings/errors. Focused tests/script parse rerun after UTF-8 adjustment.
- Published independent test directory: artifacts/automatic-install-test/publish/win-x64, including Agent/Broker/Client/MCP payloads.
- Still pending: production-hardening of auto installation based on real run evidence; own Hyper-V desktop view and final black-screen reconnect. Do not mark the full design complete.

## Silent installation and host format-prompt repair

- User confirmed format prompts appeared on the host and reported I/J disk letters and an H DVD drive during automatic installation.
- Read-only storage probe found no I/J/H by the time of inspection; only existing physical disks and C/D/E/F remained. No existing drive formatted, removed or detached.
- RED regression reproduced early letter assignment. VHD now mounts with NoDriveLetter; partitions are formatted before any access path is exposed. Windows volume uses a directory mount throughout deployment; ISO mounts with NoDriveLetter and uses its volume path.
- EFI still needs a temporary formatted drive letter for BCDBoot, removed immediately afterward. Do not claim absolutely no transient drive-letter appearance. Two disposable-VHD experiments with directory/GUID BCDBoot targets failed (183/123); no unsupported alternative shipped.
- Independent disposable 1GB VHD test verified NoDriveLetter=True and directory-mounted NTFS read/write=True. Test VHD and mount directories were dismounted/removed successfully; physical disks were not formatted.
- Replaced non-reporting image apply with DISM /Apply-Image percentage parsing. Settings progress bar displays actual image-application percent; other phases use indeterminate progress. This is phase progress, not a fabricated total install percent.
- First-logon initialization runs hidden. New environment saves automatically, communication channel registers during preflight, and UI waits up to 15 minutes for signed guest discovery, reporting timeout separately from disk deployment failure.
- Final generated PowerShell syntax check passed. Release solution build: 0 warnings/errors. Full suite: Core 197, Infrastructure 143, Windows 215, UI 707 = 1262 passed.
- Published artifacts/silent-install-test/publish/win-x64 with necessary session payloads. Whole new-VM unattended install remains unverified end-to-end; real format/mount sub-step evidence does not establish OOBE/Agent success for a new image.

## Real ISO path failure fix

- User reported the generic automatic-install failure. Latest relevant DISM log identified Get-WindowsImage failing with 0x80070057 on a volume-GUID path to sources/install.wim, before image application.
- Added a regression, observed RED, then mounted the ISO into a temporary ordinary directory with mountvol. DISM now receives a conventional directory image path while the optical volume remains without a drive letter. The mapping is removed in finally; only ISO mounts owned by the operation are detached.
- Real read-only validation on user's Windows 10 22H2 October 2025 business ISO: Get-WindowsImage index 1 succeeded, name Windows 10 Education, architecture 9 (amd64). Temporary directory mapping and operation-owned ISO mount were removed successfully.
- Added structured failure output carrying last stage, error identifier and script line; UI no longer discards all errors behind a generic permissions/index/space message. Passwords, pairing keys and answer XML are not included in that output.
- Focused automatic-install tests: 3 passed. Release solution build: 0 warnings/errors. Full suite Core 197, Infrastructure 143, Windows 216, UI 707 = 1263 passed.
- Published artifacts/iso-path-fix-test/publish/win-x64. Final script parse validated separately. Full application of the image and first-login workflow remains unverified; this fixes the observed ISO metadata failure only.

## Hyper-V open-view wiring

- User confirmed automatic installation succeeded and Windows runs normally. This is user-provided end-to-end installation evidence, distinct from automated test results.
- Root causes of wheel/settings no-op: initial production start did not call Backend.ShowAsync; HyperVSessionBackend.ShowAsync returned CompletedTask without showing a window.
- Added optional VM-view callback to Hyper-V backend, wired to production console controller. Initial start opens the console after VM reaches Running and before guest identity discovery so login is possible; authenticated task transport is still required for automation.
- Production host explicitly shows a newly started session after startup coordination. Controller reuses/restores tracked VM console processes, resolves VM ID to current name, and reports console launch failures. Repeat clicks no longer succeed silently.
- Windows regression added (RED missing showView interface, then GREEN); initial production-start UI regression observed RED ShowCalls=0, then GREEN ShowCalls=1.
- Full final suite: Core 197, Infrastructure 143, Windows 217, UI 707 = 1264 passed. Release build: 0 warnings/errors.
- Real host check found user's automatic VM 8f10b015-1df9-4682-8a18-a32d76d9f119 Off. Started it and launched native VMConnect. Verified Running state and responsive session-1 window handle 603090, title localhost / 月语自动分身-20261107-192741 / 虚拟机连接. This proves actual native view creation, not an automated click on the wheel.
- Published artifacts/hyperv-view-fix-test/publish/win-x64. This repair uses native VMConnect; own embedded guest display and black-screen reconnect are still separate pending work.

## Console resolution and close policy

- Added per-environment ConsoleCloseAction with safe default CloseView, plus settings selection for CloseView, SaveState and explicit power-off Shutdown. Existing resolution field supplies console dimensions. Manual management-console entry now routes registered environments through the same controller.
- Used Windows VMConnect RdpOptions to save desktop size, full-screen=false and all-monitors=false before launch. Real Win10 readback: saved=True, desktop size=1280x720, saved-option/skip-dialog state=True. Initial attempt assigning SaveButtonChecked failed because the property is read-only; production code now only uses Save(). Win11 native configuration API remains unverified.
- Controller observes tracked normal console exits (only after seeing a main-console title), ignores cancellation/error-only windows and host shutdown, applies latest saved close policy, disconnects environment task runtime before changing VM power, and restores stale sessions on next start through normal startup.
- SaveState uses Stop-VM -Save (not Suspend-VM); Shutdown is explicitly TurnOff and labeled as losing unsaved changes. CloseView has no power operation. Rapid reopen while close processing reports retry instead of awaiting a lifecycle deadlock.
- Real Save/restore probe on target VM: Saved with MemoryAssigned=0 and CPUUsage=0, then Start-VM returned Running with assigned memory restored. Guest was restored after the probe. No power-off test performed against user's guest.
- Release solution build: 0 warnings/errors. Full suite: Core 197, Infrastructure 143, Windows 220, UI 707 = 1267 passed. Four additional close-policy/default serialization tests run separately after that suite.
- Published artifacts/console-behavior-test/publish/win-x64 with required payloads. Close-X policy trigger and dialog suppression still need manual verification in the published application; script/API save/restore evidence is not a full UI automation test.
# Host sharing and network follow-up

- User confirmed resolution / close-policy functionality works.
- Current VM `8f10b015-1df9-4682-8a18-a32d76d9f119` was Saved at initial inspection; connected to Default Switch, HNS and SharedAccess running. Resumed without reinstalling or resetting host networking.
- Actual DHCP address after resume: `172.21.103.205`, host Default Switch gateway `172.21.96.1/20`.
- Authenticated guest Agent probe and transport handshake succeeded. Three actual guest-side commands independently passed: default IPv4 route exists, DNS resolution of `www.msftconnecttest.com`, and HTTP 200 from its connectivity endpoint. Earlier probes rejected missing/overlong leases; corrected to protocol-compliant five-second leases before each check. No policy bypass or guest network reset used.
- Sharing implemented as per-environment opt-in read/write redirection, up to 16 explicit local paths. Folder aliases use available DOS drive letters; root selections redirect directly. No wildcard drive sharing / SMB server / firewall change. Mapping reads/writes and rollback/cleanup tested on actual host temporary folders.
- Guest-side redirected-file access and third-party game compatibility still require interactive enhanced-session validation. Passing host mapping tests does not establish these.

