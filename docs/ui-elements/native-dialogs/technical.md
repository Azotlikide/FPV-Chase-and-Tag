# Native confirmation and error dialogs — technical specification

## Sources

- [`SettingsWindow.xaml.cs`](../../../src/FPVChaseAndTag.App/SettingsWindow.xaml.cs)
- [`TelemetryWindow.xaml.cs`](../../../src/FPVChaseAndTag.App/TelemetryWindow.xaml.cs)
- [`ApplicationUpdateWindow.xaml.cs`](../../../src/FPVChaseAndTag.App/ApplicationUpdateWindow.xaml.cs)
- [`DiagnosticTraceExportService.cs`](../../../src/FPVChaseAndTag.App/Services/DiagnosticTraceExportService.cs)
- [Shared technical foundation](../shared/technical-foundation.md)

## Ownership boundary

Confirmations/warnings use WPF `MessageBox` with the product window as owner where possible. File destinations use Microsoft/Windows Save dialogs. Windows owns frame, title-bar controls, font metrics, button order, icon rendering, minimum/maximum size, wrapping, shadows, focus ring, high contrast, and physical pixel behavior. Consequently no exact color, corner-radius, or DIP guarantee is valid across supported Windows builds.

Product code owns:

- localized title/body and selected standard icon category;
- owner/modality and which buttons are offered;
- default/cancel interpretation;
- whether the requested operation proceeds;
- file filter, extension, safe suggested filename, and post-selection validation;
- safe error mapping after the dialog closes.

## Interaction contract

Cancel/Close must be non-destructive. Confirmation is specific to the named operation and must not be reused as consent for broader installation, firewall, port, public-service, URI-scheme, or game modification actions. Dialogs are modal only for their owner and must not leave it disabled on exceptions.

Save dialogs constrain expected extensions (for example run reports `.json`, diagnostics `.json`/`.json.gz`) but extension UI is not the security boundary; destination and content are validated again. User-selected files may overwrite only through standard explicit dialog behavior.

## Content and privacy

Bodies must be bounded/localized and must not contain invitation secrets, full public IPs, Steam IDs, user names, personal paths, raw stack traces, arbitrary remote text, or update reason dumps. If a path is essential for a user-chosen destination, prefer the native dialog field rather than echoing it into logs/messages.

## Verification checklist

- Owner missing/closing: fall back safely or suppress; never orphan a modal loop.
- User Cancel: no mutation and a cancelled result.
- Unauthorized/I/O failure after confirmation: safe warning, owner restored.
- Unsupported extension/invalid selected target: reject without writing.
- Test keyboard default/Escape, screen reader labels, localization, high contrast, 100–400% DPI, and multi-monitor placement.
- Verify each destructive confirmation against the exact scoped operation and repository consent rules.

Native appearance screenshots are illustrative for one OS configuration only.
