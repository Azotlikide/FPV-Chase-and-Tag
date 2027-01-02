# Visual C++ for rooms — technical specification

## Sources

- [Main window](../../../src/FPVChaseAndTag.App/MainWindow.xaml.cs) and [session commands](../../../src/FPVChaseAndTag.App/ViewModels/MainViewModel.cs)
- [Runtime probe](../../../src/FPVChaseAndTag.App/Services/NetworkRuntime.cs), [dialog](../../../src/FPVChaseAndTag.App/NetworkRuntimeWindow.xaml) and [interaction handlers](../../../src/FPVChaseAndTag.App/NetworkRuntimeWindow.xaml.cs)
- [Shared technical foundation](../shared/technical-foundation.md) and [deployment decision](../../decisions/0073-system-visual-cpp-runtime.md)

## Behavior

Run the system file check for an explicit network room request. The native transport still applies its regular validation. The modal is owned by the lobby. Its 550 × 266 DIP layout has the shared 40 × 32 caption close control, two 44-DIP buttons and a read-only fallback field. No button defaults to a download. The retry checks the system directory again, independent of any prior browser result.

## Verification checklist

- With the system files present, confirm no prompt. Omit each file in isolation and verify the probe reports a missing dependency.
- Exercise download, browser failure, unsuccessful retry, successful retry and close in the isolated UI harness. Only the injected test delegate may receive download actions.
- Inspect both 100% and 150% renders. Check caption placement, visible instructions, selectable address and absence of overlap.
- Check that cancellation happens before an invitation attempt or room creation and that no network connection is made by the prompt.
