# Windows component terms — technical specification

## Sources

- [Startup](../../../src/FPVChaseAndTag.App/App.xaml.cs) and [build condition](../../../src/FPVChaseAndTag.App/FPVChaseAndTag.App.csproj)
- [Window](../../../src/FPVChaseAndTag.App/WindowsComponentsWindow.xaml) and [decision store](../../../src/FPVChaseAndTag.App/Services/WindowsComponentTerms.cs)
- [Shared technical foundation](../shared/technical-foundation.md)

## Behavior

The self-contained app requests consent before constructing the main window. The 560 × 496 DIP modal has a 40 × 32 DIP close control at the top right, scrollable English text, a copyright notice and two 44-DIP buttons. Tab cycles within the dialog. Exit is the default. There is no implicit agreement on close.

The packaged text is embedded at build time. Only an explicit agreement writes its normalized SHA-256 to a bounded 128-byte JSON file using the atomic writer. Missing, stale, malformed and oversized receipts require a decision. Write failure leaves consent valid for this run only. The dialog has no network, audio, game or telemetry operations.

## Verification checklist

Check the close, decline and agree paths in the isolated preview harness. Compare 100% and 150% frames. Test the receipt using a temporary profile. Verify the ZIP copy against the source and check that no release contains a prefilled receipt.
