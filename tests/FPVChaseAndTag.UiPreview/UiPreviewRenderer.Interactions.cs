using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using FPVChaseAndTag.App.ViewModels;
using FPVChaseAndTag.Installation;

namespace FPVChaseAndTag.App.Services;

// SIMULATION / DEMO. Only compiled into the standalone UiPreview harness.
internal static partial class UiPreviewRenderer
{
    public static async Task<bool> RenderInteractionsAsync(string directory)
    {
        Directory.CreateDirectory(directory);
        if (Directory.EnumerateFileSystemEntries(directory).Any())
        {
            return false;
        }

        using var trace = new StreamWriter(Path.Combine(directory, "interaction-evidence.txt"));
        trace.WriteLine("SIMULATION / DEMO | WPF test harness | no physical input");
        try
        {
            using var main = new MainWindow(persistSettings: false, enforceTelemetrySetup: false);
            var model = (MainViewModel)main.DataContext;
            model.SetConnectedSessionForPreview();
            main.Show();
            await IdleAsync();
            var gear = main.SettingsButton;
            var content = (FrameworkElement)main.Content;
            var scale = VisualTreeHelper.GetDpi(content).DpiScaleX;
            trace.WriteLine(FormattableString.Invariant($"Main layout DPI {scale * 96:F0}"));
            VerifyVerticalRhythm(main);
            CaptureButtonStates(main.MainCloseCaptionButton, content, "main-close");
            RenderElement(content, FileName("menu-closed"), scale * 96d);
            await OpenMenuAsync("menu-normal");
            if (!main.DismissSettingsPopupForPointer(settingsButtonPressed: true))
            {
                throw new InvalidOperationException("Second gear press was not consumed.");
            }
            await SettleGearAsync(0);
            main.ShowAvailableUpdateForPreview();
            main.UpdateLayout();
            foreach (var dpi in new[] { 96, 120, 144, 168, 192, 240, 288, 384 })
            {
                RenderMainDesignAtDpi(main, dpi, design =>
                {
                    var factor = dpi / 96d;
                    var button = gear.TransformToAncestor(design).TransformBounds(new Rect(gear.RenderSize));
                    var dot = main.UpdateNotificationDot;
                    var badge = dot.TransformToAncestor(design).TransformBounds(new Rect(dot.RenderSize));
                    trace.WriteLine(FormattableString.Invariant(
                        $"dpi={dpi} button={button.Width * factor:F2} badge={badge.Width * factor:F2} top={(button.Top - badge.Top) * factor:F2} right={(badge.Right - button.Right) * factor:F2}"));
                    if (Math.Abs(badge.Width - 13) * factor > 0.51 || badge.Width != badge.Height ||
                        badge.Top >= button.Top || badge.Right <= button.Right || dot.IsHitTestVisible)
                    {
                        throw new InvalidOperationException("Badge geometry or hit testing changed.");
                    }
                    RenderElementRegion(design, gear, FileName($"badge-{dpi}"), 10, dpi);
                    if (dpi == 144)
                    {
                        CaptureButtonStates(gear, design, "gear");
                    }
                }, trace);
            }
            await OpenMenuAsync("menu-update");
            if (main.DismissSettingsPopupForPointer(settingsButtonPressed: false))
            {
                throw new InvalidOperationException("Outside dismissal consumed the next action.");
            }
            await SettleGearAsync(0);
            RenderElement(content, FileName("menu-dismissed"), scale * 96d);
            trace.WriteLine("PASS Settings toggle, outside dismissal, open and closed angles");
            foreach (var failure in new[]
            {
                "ice-direct-timeout-no-turn", "room-expired", "room-unavailable", "local-telemetry-timeout",
                "clock-sync-timeout", "signaling-closed", "signal-replay", "unauthorized", "peer-already-connected",
                "rate-limited", "connection-stale", "unknown",
            })
            {
                model.SetConnectionFailureForPreview(failure);
                await IdleAsync();
                var label = FindVisualDescendants<TextBlock>(main.FooterSection)
                    .Single(block => string.Equals(block.Text, model.ConnectionSummary, StringComparison.Ordinal));
                var text = new FormattedText(label.Text, label.Language.GetSpecificCulture(), label.FlowDirection,
                    new Typeface(label.FontFamily, label.FontStyle, label.FontWeight, label.FontStretch),
                    label.FontSize, label.Foreground, VisualTreeHelper.GetDpi(label).PixelsPerDip);
                trace.WriteLine(FormattableString.Invariant($"error={failure} textWidth={text.Width:F2} allocated={label.ActualWidth:F2}"));
                if (text.Width - label.ActualWidth > 1)
                {
                    throw new InvalidOperationException("An actionable connection message was truncated.");
                }
                RenderElement(content, FileName("error-" + failure));
            }

            var settings = new SettingsWindow(model, static () => { },
                currentApplicationVersion: ApplicationUpdateService.CurrentApplicationVersion, previewMode: true);
            settings.Show();
            await IdleAsync();
            settings.InterfaceNav.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, settings.InterfaceNav));
            await IdleAsync();
            var combo = settings.ScaleCombo;
            if (!combo.IsVisible || !Equals(settings.InterfaceNav.Tag, "selected"))
            {
                throw new InvalidOperationException("The Interface page did not open.");
            }
            RenderElement((FrameworkElement)settings.Content, FileName("scale-closed"));
            combo.IsDropDownOpen = true;
            await IdleAsync();
            if (combo.Template.FindName("PART_Popup", combo) is not Popup { IsOpen: true, Child: FrameworkElement choices })
            {
                throw new InvalidOperationException("The application scale menu did not open.");
            }
            trace.WriteLine(FormattableString.Invariant($"Scale trigger={combo.ActualWidth:F2} popup={choices.ActualWidth:F2} DIP"));
            RenderElement(choices, FileName("scale-open"));
            RenderPopupContext((FrameworkElement)settings.Content, choices, FileName("scale-open-context"));
            if (choices.ActualWidth < combo.ActualWidth - 1)
            {
                throw new InvalidOperationException("The scale menu is narrower than its trigger.");
            }
            combo.IsDropDownOpen = false;
            await IdleAsync();
            // The native popup root can remain connected until its fade ends.
            for (var attempt = 0; attempt < 50 && choices.IsVisible; attempt++)
            {
                await Task.Delay(20);
            }
            if (combo.IsDropDownOpen || choices.IsVisible)
            {
                throw new InvalidOperationException("Scale choices still visible after dismissal.");
            }
            RenderElement((FrameworkElement)settings.Content, FileName("scale-dismissed"));
            trace.WriteLine("PASS Settings navigation and scale menu");
            settings.Close();

            using var setup = new TelemetryWindow(requiredSetup: true, displayNameOverride: ParticipantViewModel.SlotName(0), previewMode: true);
            setup.Show();
            await IdleAsync();
            var setupContent = (FrameworkElement)setup.Content;
            var close = FindVisualDescendants<Button>(setupContent).Single(button => Equals(button.Content, "\uE8BB"));
            CaptureButtonStates(close, setupContent, "setup-close");
            RenderElement(setupContent, FileName("setup-150"), 144);
            foreach (var repair in new[] { false, true })
            {
                foreach (var allow in new[] { false, true })
                {
                    VerifyConsentDialog(setup, repair, allow, directory);
                }
            }
            trace.WriteLine("PASS install and repair consent, Cancel by default, explicit approval, no installer invoked");
            setup.OperationProgress.Visibility = Visibility.Visible;
            setup.OperationProgress.Value = 32;
            setup.OperationText.Text = LocalizationService.Get("TelemetryProgress_downloading");
            setup.AuthorizeButton.IsEnabled = false;
            setup.QuitButton.Content = LocalizationService.Get("CancelOperation");
            RenderElement(setupContent, FileName("setup-download"));
            setup.OperationProgress.Visibility = Visibility.Collapsed;
            setup.OperationText.Text = TelemetryWindow.FriendlyFailure(new InvalidOperationException("ue4ss-download-failed"));
            setup.AuthorizeButton.IsEnabled = true;
            setup.QuitButton.Content = LocalizationService.Get("Quit");
            if (!string.Equals(setup.OperationText.Text, LocalizationService.Get("TelemetryErrorDownload"), StringComparison.Ordinal))
            {
                throw new InvalidOperationException("UE4SS download failure did not use the safe retry message.");
            }
            RenderElement(setupContent, FileName("setup-download-failed"));
            setup.OperationText.Text = string.Empty;
            foreach (var state in new[] { TelemetryInstallationState.NeedsRepair, TelemetryInstallationState.CompatibilityReviewRequired })
            {
                setup.ApplyInstallationStatus(new TelemetryInstallationStatus(state, null, null, false));
                await IdleAsync();
                if (setup.AuthorizeButton.IsEnabled || setup.OnboardingButtons.IsVisible ||
                    setup.UpdateButton.IsEnabled != (state == TelemetryInstallationState.NeedsRepair))
                {
                    throw new InvalidOperationException("Setup exposed an invalid installation action.");
                }
                RenderElement(setupContent, FileName("setup-" + state));
            }
            trace.WriteLine("PASS repair and compatibility review actions");
            setup.Close();
            main.Close();
            return true;

            string FileName(string name) => Path.Combine(directory, name + ".png");

            Task IdleAsync() => main.Dispatcher.InvokeAsync(static () => { }, DispatcherPriority.ApplicationIdle).Task;

            async Task OpenMenuAsync(string name)
            {
                gear.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, gear));
                await SettleGearAsync(120);
                RenderElement(content, FileName(name + "-owner"), scale * 96d);
                RenderElement(main.SettingsPopupContentForPreview, FileName(name + "-open"), scale * 96d);
                RenderPopupContext(content, main.SettingsPopupContentForPreview, FileName(name + "-context"));
            }

            async Task SettleGearAsync(double angle)
            {
                await IdleAsync();
                for (var attempt = 0; attempt < 50 && Math.Abs(main.SettingsGearRotation.Angle - angle) > 0.01; attempt++)
                {
                    await Task.Delay(20);
                }
                if (main.IsSettingsPopupOpenForPreview != (angle != 0) ||
                    Math.Abs(main.SettingsGearRotation.Angle - angle) > 0.01)
                {
                    throw new InvalidOperationException("Unexpected Settings gear angle or popup state.");
                }
            }

            void CaptureButtonStates(Button button, FrameworkElement root, string name)
            {
                // Exercise the original WPF template triggers without a mouse, capture or input injection.
                var hover = ButtonStateKey(typeof(UIElement), "IsMouseOverPropertyKey");
                var pressed = ButtonStateKey(typeof(ButtonBase), "IsPressedPropertyKey");
                var bounds = button.TransformToAncestor(root).TransformBounds(new Rect(button.RenderSize));
                trace.WriteLine(FormattableString.Invariant(
                    $"{name} left={bounds.Left:F3} top={bounds.Top:F3} rightInset={root.ActualWidth - bounds.Right:F3} width={bounds.Width:F3} height={bounds.Height:F3}"));
                try
                {
                    Capture("normal");
                    button.SetValue(hover, true);
                    Capture("hover");
                    button.SetValue(pressed, true);
                    Capture("pressed");
                }
                finally
                {
                    button.ClearValue(pressed);
                    button.ClearValue(hover);
                }
                Capture("released");

                void Capture(string state) =>
                    RenderElementRegion(root, button, FileName(name + "-" + state), padding: 10d, dpi: 144d);
            }
        }
        catch (Exception exception)
        {
            trace.WriteLine($"FAIL {exception.GetType().Name} at {exception.TargetSite?.Name}");
            return false;
        }
    }

    private static void VerifyNetworkRuntime(Window owner, string directory)
    {
        // SIMULATION / DEMO. This harness cannot open a browser or change the installed runtime.
        foreach (var cancel in new[] { true, false })
        {
            var ready = false;
            var downloads = 0;
            var dialog = new NetworkRuntimeWindow(() => ready, () => ++downloads == 1)
            {
                Owner = owner,
                ShowInTaskbar = false,
                ShowActivated = false,
                Opacity = 0,
            };
            AppearanceService.ApplyPreviewScale(dialog, 550, 266, 100);
            var action = dialog.Dispatcher.InvokeAsync(() =>
            {
                try
                {
                    VerifyCaptionPlacement(dialog);
                    var root = (FrameworkElement)dialog.Content;
                    void Click(Button button)
                    {
                        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, button));
                        if (dialog.IsVisible) dialog.UpdateLayout();
                    }
                    void Capture(string name, string hint, bool addressVisible)
                    {
                        if (!dialog.IsVisible || dialog.Hint.Text != LocalizationService.Get(hint) ||
                            dialog.Address.IsVisible != addressVisible || !dialog.Address.IsReadOnly ||
                            dialog.Address.Text != NetworkRuntime.DownloadUrl || dialog.DownloadButton.IsDefault)
                        {
                            throw new InvalidOperationException($"Invalid runtime prompt state: {name}.");
                        }
                        RenderElement(root, Path.Combine(directory, $"network-runtime-{name}.png"));
                    }
                    if (cancel)
                    {
                        Click(dialog.ExitButton);
                        if (downloads != 0 || dialog.IsVisible) throw new InvalidOperationException("Runtime prompt did not cancel.");
                        return;
                    }
                    Capture("initial", "NetworkRuntimeHint", false);
                    RenderElement(root, Path.Combine(directory, "network-runtime-150.png"), 144);
                    Click(dialog.DownloadButton);
                    Capture("opened", "NetworkRuntimeOpened", false);
                    Click(dialog.RetryButton);
                    Capture("missing", "NetworkRuntimeMissing", false);
                    Click(dialog.DownloadButton);
                    Capture("fallback", "NetworkRuntimeBrowserError", true);
                    ready = true;
                    Click(dialog.RetryButton);
                    if (downloads != 2 || dialog.IsVisible) throw new InvalidOperationException("Unexpected retry result.");
                }
                finally
                {
                    if (dialog.IsVisible) dialog.Close();
                }
            }, DispatcherPriority.ApplicationIdle);
            var confirmed = dialog.ShowDialog() == true;
            action.Task.GetAwaiter().GetResult();
            if (confirmed == cancel) throw new InvalidOperationException("Unexpected network prerequisite result.");
        }
    }

    private static void VerifyWindowsComponents(Window owner, string directory)
    {
        // Drive only this isolated dialog. No real receipt or game files are touched.
        foreach (var action in new[] { "decline", "close", "agree" })
        {
            var dialog = new WindowsComponentsWindow
            {
                Owner = owner,
                ShowInTaskbar = false,
                ShowActivated = false,
                Opacity = 0,
            };
            AppearanceService.ApplyPreviewScale(dialog, 560, 496, 100);
            var click = dialog.Dispatcher.InvokeAsync(() =>
            {
                try
                {
                    if (!dialog.IsVisible || !dialog.ExitButton.IsDefault || !dialog.ExitButton.IsCancel ||
                        dialog.AgreeButton.IsDefault || dialog.TermsText.Text != WindowsComponentTerms.Text)
                    {
                        throw new InvalidOperationException("Component terms must require explicit agreement.");
                    }
                    VerifyCaptionPlacement(dialog);
                    if (action == "decline")
                    {
                        var root = (FrameworkElement)dialog.Content;
                        RenderElement(root, Path.Combine(directory, "windows-components.png"));
                        RenderElement(root, Path.Combine(directory, "windows-components-150.png"), 144);
                    }
                    if (action == "close")
                    {
                        dialog.Close();
                    }
                    else
                    {
                        var button = action == "agree" ? dialog.AgreeButton : dialog.ExitButton;
                        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, button));
                    }
                }
                finally
                {
                    if (dialog.IsVisible) dialog.Close();
                }
            }, DispatcherPriority.ApplicationIdle);
            var accepted = dialog.ShowDialog() == true;
            click.Task.GetAwaiter().GetResult();
            if (accepted != (action == "agree"))
            {
                throw new InvalidOperationException("Unexpected component agreement result.");
            }
        }
    }

    private static void VerifyConsentDialog(Window owner, bool repair, bool allow, string directory)
    {
        // No application operation is wired to this dialog. Only inspect its return value.
        var dialog = new TelemetryConsentWindow(repair) { Owner = owner };
        var name = repair ? "repair" : "install";
        var click = dialog.Dispatcher.InvokeAsync(() =>
        {
            try
            {
                if (!dialog.IsVisible || !dialog.DeclineButton.IsDefault || dialog.AllowButton.IsDefault)
                {
                    throw new InvalidOperationException("Package consent must require explicit approval.");
                }
                if (!allow)
                {
                    VerifyCaptionPlacement(dialog);
                    var root = (FrameworkElement)dialog.Content;
                    RenderElement(root, Path.Combine(directory, $"consent-{name}.png"));
                    RenderElement(root, Path.Combine(directory, $"consent-{name}-150.png"), 144);
                }
                var button = allow ? dialog.AllowButton : dialog.DeclineButton;
                button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, button));
            }
            finally
            {
                if (dialog.IsVisible)
                {
                    dialog.Close();
                }
            }
        }, DispatcherPriority.ApplicationIdle);
        var result = dialog.ShowDialog();
        click.Task.GetAwaiter().GetResult();
        if (result != allow)
        {
            throw new InvalidOperationException("Unexpected telemetry consent result.");
        }
    }

    private static void VerifyCaptionPlacement(Window window)
    {
        var surface = window.Content is ScrollViewer { Content: FrameworkElement design }
            ? design
            : (FrameworkElement)window.Content;
        var close = FindVisualDescendants<Button>(surface).Single(button => Equals(button.Content, "\uE8BB"));
        var bounds = close.TransformToAncestor(surface).TransformBounds(new Rect(close.RenderSize));
        if (Math.Abs(bounds.Top) > 0.01 || Math.Abs(surface.ActualWidth - bounds.Right) > 0.01 ||
            Math.Abs(bounds.Width - 40) > 0.5 || Math.Abs(bounds.Height - 32) > 0.5)
        {
            throw new InvalidOperationException($"Caption misaligned on {window.GetType().Name}.");
        }
    }

    private static void RenderPopupContext(FrameworkElement owner, FrameworkElement popup, string path)
    {
        // The two WPF roots have separate HWNDs. Render only their visual trees,
        // using their relative origin so no pixels from the desktop are sampled.
        var offset = owner.PointFromScreen(popup.PointToScreen(new Point()));
        var bounds = Rect.Union(new Rect(owner.RenderSize), new Rect(offset, popup.RenderSize));
        var context = new DrawingVisual();
        using (var drawing = context.RenderOpen())
        {
            drawing.PushTransform(new TranslateTransform(-bounds.Left, -bounds.Top));
            drawing.DrawRectangle(new VisualBrush(owner), null, new Rect(owner.RenderSize));
            drawing.DrawRectangle(new VisualBrush(popup), null, new Rect(offset, popup.RenderSize));
            drawing.Pop();
        }
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(bounds.Width), (int)Math.Ceiling(bounds.Height),
            96, 96, PixelFormats.Pbgra32);
        bitmap.Render(context);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        encoder.Save(stream);
    }

    private static DependencyPropertyKey ButtonStateKey(Type owner, string fieldName) =>
        owner.GetField(fieldName, BindingFlags.Static | BindingFlags.NonPublic)?.GetValue(null) as DependencyPropertyKey
        ?? throw new MissingFieldException(owner.Name, fieldName);
}
