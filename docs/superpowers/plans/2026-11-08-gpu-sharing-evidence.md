# GPU sharing test build - 2026-11-08

## Implementation

- Settings: one-click GPU-P enable and disable on selected VM.
- UAC elevation; offline Windows driver deployment without assigning host drive letters.
- Match the single partitionable GPU by PCI vendor/device ID, resolve its installed INF,
  copy the driver package into guest HostDriverStore and verify file hashes.
- NVIDIA nvapi files are copied when present.
- Record original MMIO/cache configuration and adapter identity for disable/rollback.
- Reject running/saved VMs, ambiguous GPUs/disks, existing external adapters and attached disks.
- Windows 10 legacy partitionable-GPU command is supported.
- Dedicated device assignment is not performed; host display GPU remains available.

## Evidence

- Host enumerated NVIDIA RTX 4070 SUPER with Get-VMPartitionableGpu.
- New tests: 3 passed, including real Windows PowerShell parsing and rejection
  of running guests before mutations for both enable and disable.
- Release solution build after warning fixes: zero warnings/errors.
- Full suite: Core 202, Infrastructure 143, Windows 230 passed.
- UI suite has an unresolved failure:
  SubtitleTranslationControllerTests.PausingDiscardsQueuedOcrWorkBeforeResume
  expected 192, actual 224. Reproduced twice; subtitle code was not modified.
- Real setup attempt rejected current non-Off VM before any GPU/disk mutations.
  Subsequent readback: Saved, no GPU partition assigned.
- Actual offline driver deployment, rollback and accelerated guest rendering are
  NOT yet verified. Package availability is not evidence of hardware success.

## User validation

Restore the saved VM and shut down guest Windows normally. Select it in settings,
enable GPU sharing, accept UAC, then boot and inspect Device Manager and GPU activity.
Disable sharing while shut down to restore the original VM MMIO/cache settings.
After host driver upgrades, disable/re-enable to refresh driver files.

Windows 10/11 GPU-P is experimental and not officially supported by Microsoft:
https://learn.microsoft.com/en-us/troubleshoot/windows-server/virtualization/troubleshoot-hyper-v-gpu-assignment-partitioning-passthrough-issues

## Remaining limitations

Only a single partitionable GPU and single unlocked Windows guest disk are supported.
Multiple GPUs need a selection UI. Guest driver files may remain after disabling;
only the partition adapter and VM memory mapping are restored. Interrupted setup
may leave a recovery record; disable sharing before retrying.
