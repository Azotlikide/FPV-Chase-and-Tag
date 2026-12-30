# Diagnostics and privacy page — technical specification

## Sources

- [`SettingsWindow.xaml`](../../../src/FPVChaseAndTag.App/SettingsWindow.xaml)
- [`SettingsWindow.xaml.cs`](../../../src/FPVChaseAndTag.App/SettingsWindow.xaml.cs)
- [`MainViewModel.Diagnostics.cs`](../../../src/FPVChaseAndTag.App/ViewModels/MainViewModel.Diagnostics.cs)
- [`DiagnosticTraceExportService.cs`](../../../src/FPVChaseAndTag.App/Services/DiagnosticTraceExportService.cs)
- [`RunReportArchiveService.cs`](../../../src/FPVChaseAndTag.App/Services/RunReportArchiveService.cs)
- [`LocalSettings.cs`](../../../src/FPVChaseAndTag.App/Services/LocalSettings.cs)
- [Native dialogs](../native-dialogs/technical.md)
- [Shared technical foundation](../shared/technical-foundation.md)

## Layout

The page body is a scroll viewer with `0,18,8,0` inner margin. Settings use raised cards and shared toggles. Explanatory/status text is indented 46 DIP below its associated toggle. Diagnostic progress is 5 DIP high, spans 0–100, starts 14 DIP below status, and has a 7-DIP progress-text gap. Export is minimum 210 DIP; Cancel is minimum 120 DIP with a 10-DIP gap.

Saved runs use a 150-DIP-high ListBox with 6-DIP padding. Each row has `2,5` margin, filename ellipsis, and a caption summary. A 12-DIP gap separates it from a right action stack; Export selected is minimum 170 DIP and Refresh follows after 10 DIP.

## Preference defaults and enablement

| Preference | Default | Notes |
|---|---:|---|
| Share Steam profile with peers | True for new profiles | Keep existing choices regardless of version. Use false when a saved preference is missing, invalid or unreadable, including after quarantine. |
| Record detailed diagnostics | False | Enables bounded capture only |
| Save run reports | True | Controls future local archive writes |

Export progress is integer 0–100. Cancel is meaningful only while an export operation owns a cancellation token. Run export remains disabled until a valid `RunReportEntry` is selected.

## Bounded data contract

- Diagnostic export includes at most 4 retained sessions.
- Maximum product trace bytes considered by the export service: 192 MiB plus a 64-KiB envelope allowance.
- Output extension is `.json` or `.json.gz`; default dialog uses timestamped gzip JSON.
- A single archived run report is limited to 2,000,000 bytes.
- Diagnostic queues/traces remain bounded and expose retained/dropped counts rather than growing indefinitely.

The Save dialog is system-owned. Export writes only after explicit path selection and confirmation where required. Cancellation cleans partial temporary work according to service policy.

## Redaction and hostile input

Exports and visible summaries must omit invitation secrets, full public IPs, Steam identifiers, user names, and personal paths. Remote messages and report filenames are hostile input; archive services validate names, roots, extensions, reparse/path traversal, and size before listing/export. UI never concatenates an untrusted path into a destination.

## Persistence and failure

Preferences use bounded normalized `LocalSettings`. Capture/export I/O, cancellation, unauthorized destination, malformed archive, and missing selected report map to bounded status or the warning dialog; the page stays responsive. Raw exception text is not shown. A read-only settings profile may lose preference persistence but must not break runtime.

## Verification checklist

- Test new profiles, older choices with and without the version marker, missing preferences, quarantine and a later explicit opt-in.
- Export 1–4 sessions, cancel in each phase, exceed count/size bounds, and deny destination writes.
- Verify progress never leaves 0–100 and actions return to correct enablement.
- List no reports, one report, many bounded reports, malformed/oversized/path-traversal entries.
- Confirm 150-DIP list geometry, ellipsis, selection, Refresh, and JSON export.
- Audit visible text and output for all prohibited identifiers/secrets/paths.
- Confirm previews do not synthesize claims of real networking or game telemetry.
