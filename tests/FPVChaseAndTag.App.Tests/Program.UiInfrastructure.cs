using FPVChaseAndTag.App;
using FPVChaseAndTag.App.Gameplay;
using FPVChaseAndTag.App.Infrastructure;
using FPVChaseAndTag.App.Services;
using FPVChaseAndTag.App.ViewModels;
using FPVChaseAndTag.Core.Gameplay;
using FPVChaseAndTag.Core.Timing;
using FPVChaseAndTag.Installation;
using FPVChaseAndTag.Integration;
using FPVChaseAndTag.Networking.Protocol;
using FPVChaseAndTag.Persistence;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Media.Imaging;

partial class Program
{
    static void WindowViewportUsesScrollingAcrossDpiRange()
    {
        var dpis = new[] { 100d, 125d, 150d, 200d, 300d, 400d };
        AppearanceService.WindowViewport? first = null;
        AppearanceService.WindowViewport? last = null;
        foreach (var dpi in dpis)
        {
            var dpiScale = dpi / 100d;
            var available = new Size(1920d / dpiScale, 1040d / dpiScale);
            var viewport = AppearanceService.CalculateViewport(available, 760d, 780d, 100);
            first ??= viewport;
            last = viewport;
            Equal(1d, viewport.Scale);
            Equal(true, viewport.Width <= Math.Max(1d, available.Width - 32d));
            Equal(true, viewport.Height <= Math.Max(1d, available.Height - 32d));
        }

        Equal(false, first!.Value.IsScrollable);
        Equal(true, last!.Value.IsScrollable);

        var bars = new Size(17, 17);
        var shortScreen = AppearanceService.CalculateViewport(new Size(1024, 728), 760, 780, 100, scrollBars: bars);
        Equal(new AppearanceService.WindowViewport(1, 777, 696, true), shortScreen);
        var narrowScreen = AppearanceService.CalculateViewport(new Size(720, 1024), 760, 780, 100, scrollBars: bars);
        Equal(new AppearanceService.WindowViewport(1, 688, 797, true), narrowScreen);
        var tightScreen = AppearanceService.CalculateViewport(new Size(800, 728), 760, 780, 100, scrollBars: bars);
        Equal(new AppearanceService.WindowViewport(1, 768, 696, true), tightScreen);
        var exactFit = AppearanceService.CalculateViewport(new Size(792, 812), 760, 780, 100, scrollBars: bars);
        Equal(new AppearanceService.WindowViewport(1, 760, 780, false), exactFit);

        var enlarged = AppearanceService.CalculateViewport(
            new Size(1920d, 1040d),
            760d,
            780d,
            150,
            constrainToWorkArea: false);
        Equal(1.5d, enlarged.Scale);
        Equal(false, enlarged.IsScrollable);
    }

    static void HighContrastPaletteUsesWindowsColors()
    {
        var standard = AppearanceService.PaletteFor(highContrast: false);
        var highContrast = AppearanceService.PaletteFor(highContrast: true);

        Equal(System.Windows.Media.Color.FromRgb(0x11, 0x12, 0x14), standard["WindowColor"]);
        Equal(SystemColors.WindowColor, highContrast["WindowColor"]);
        Equal(SystemColors.WindowTextColor, highContrast["TextColor"]);
        Equal(SystemColors.HighlightColor, highContrast["AccentColor"]);
        Equal(SystemColors.HighlightTextColor, highContrast["OnAccentColor"]);
        Equal(System.Windows.Media.Color.FromRgb(0x00, 0xCF, 0x65), standard["LatencyExcellentColor"]);
        Equal(System.Windows.Media.Color.FromRgb(0xC5, 0x31, 0x45), standard["LatencyCriticalColor"]);
        Equal(SystemColors.HighlightColor, highContrast["LatencyExcellentColor"]);
        Equal(SystemColors.HighlightColor, highContrast["LatencyCriticalColor"]);
        Equal(SystemColors.GrayTextColor, highContrast["LatencyUnknownColor"]);
        Equal(standard.Count, highContrast.Count);
    }

    static void ClipboardFeedbackUsesOneSecondMonotonicWindow()
    {
        Equal(false, MainViewModel.ClipboardFeedbackIsActive(TimeSpan.FromMilliseconds(-1)));
        Equal(true, MainViewModel.ClipboardFeedbackIsActive(TimeSpan.Zero));
        Equal(true, MainViewModel.ClipboardFeedbackIsActive(TimeSpan.FromMilliseconds(999)));
        Equal(false, MainViewModel.ClipboardFeedbackIsActive(TimeSpan.FromSeconds(1)));
    }

    static void MatchGuidanceExplainsEachStartPrerequisite()
    {
        Equal("MatchGuidanceLaunchGame", MainViewModel.MatchGuidanceResourceKey(
            false, false, 1, null, false, false));
        Equal("MatchGuidanceConnectPeer", MainViewModel.MatchGuidanceResourceKey(
            true, false, 1, MatchPhase.Lobby, false, false));
        Equal("MatchGuidanceReady", MainViewModel.MatchGuidanceResourceKey(
            true, true, 2, MatchPhase.Ready, false, false));
        Equal("MatchGuidanceLoadSameMap", MainViewModel.MatchGuidanceResourceKey(
            true, true, 2, MatchPhase.Ready, false, true));
        Equal("MatchGuidanceStart", MainViewModel.MatchGuidanceResourceKey(
            true, true, 2, MatchPhase.Ready, true, true));
        Equal("RealMatchRunning", MainViewModel.MatchGuidanceResourceKey(
            true, true, 2, MatchPhase.Running, false, true));
    }

    static void AsyncRelayCommandRejectsDuplicateActivation()
    {
        using var started = new ManualResetEventSlim();
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var executions = 0;
        var command = new AsyncRelayCommand(async () =>
        {
            Interlocked.Increment(ref executions);
            started.Set();
            await release.Task;
        });

        command.Execute(parameter: null);
        Equal(true, started.Wait(TimeSpan.FromSeconds(2)));
        Equal(false, command.CanExecute(parameter: null));
        command.Execute(parameter: null);
        Equal(1, Volatile.Read(ref executions));

        release.SetResult();
        Equal(true, SpinWait.SpinUntil(() => command.CanExecute(parameter: null), TimeSpan.FromSeconds(2)));
        Equal(1, Volatile.Read(ref executions));
    }

    static void AsyncRelayCommandExposesTaskAndCancellation()
    {
        using var started = new ManualResetEventSlim();
        var command = new AsyncRelayCommand(async cancellationToken =>
        {
            started.Set();
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
        });

        var execution = command.ExecuteAsync();
        Equal(true, started.Wait(TimeSpan.FromSeconds(2)));
        Equal(true, ReferenceEquals(execution, command.ExecutionTask));
        Equal(true, command.IsRunning);
        Equal(true, command.CanBeCanceled);
        Equal(false, command.IsCancellationRequested);

        command.Cancel();
        execution.GetAwaiter().GetResult();

        Equal(false, command.IsRunning);
        Equal(false, command.CanBeCanceled);
        Equal(false, command.IsCancellationRequested);
        Equal<Exception?>(null, command.LastException);
    }

    static void AsyncRelayCommandSurfacesFailures()
    {
        var expected = new InvalidOperationException("deterministic-command-failure");
        Exception? observed = null;
        Exception? handled = null;
        var command = new AsyncRelayCommand(
            () => Task.FromException(expected),
            onError: exception => handled = exception);
        command.ExecutionFailed += (_, args) => observed = args.Exception;

        var thrown = false;
        try
        {
            command.ExecuteAsync().GetAwaiter().GetResult();
        }
        catch (InvalidOperationException exception)
        {
            thrown = ReferenceEquals(expected, exception);
        }

        Equal(true, thrown);
        Equal(true, ReferenceEquals(expected, command.LastException));
        Equal(true, ReferenceEquals(expected, observed));
        Equal(true, ReferenceEquals(expected, handled));
        Equal(false, command.IsRunning);
        Equal(true, command.CanExecute(parameter: null));
    }

    static void AppExceptionBoundaryRedactsFailures()
    {
        var hostile = new IOException(
            @"C:\Users\Example\private\settings.json \\server\share\secret 203.0.113.42 SteamUser");
        var report = AppExceptionBoundary.CreateReport(hostile, AppExceptionOrigin.Dispatcher);
        Equal("local-io-failed", report.Code);
        Equal(AppExceptionOrigin.Dispatcher, report.Origin);
        Equal(false, report.Fatal);
        Equal(false, report.ToString().Contains("Example", StringComparison.Ordinal));
        Equal(false, report.ToString().Contains("203.0.113.42", StringComparison.Ordinal));

        AppExceptionReport? observed = null;
        var completed = AppExceptionBoundary.RunAsync(
            () => Task.FromException(new UnauthorizedAccessException(@"C:\private\token")),
            AppExceptionOrigin.AsyncEvent,
            captured => observed = captured).GetAwaiter().GetResult();
        Equal(false, completed);
        Equal("access-denied", observed?.Code);
        Equal(AppExceptionOrigin.AsyncEvent, observed!.Origin);
    }

}
