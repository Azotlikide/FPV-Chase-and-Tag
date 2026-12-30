using System.Diagnostics;
using System.Windows.Threading;
using FPVChaseAndTag.App.Infrastructure;
using FPVChaseAndTag.App.Services;
using FPVChaseAndTag.Core.Timing;

namespace FPVChaseAndTag.App.ViewModels;

public sealed partial class MainViewModel
{
    private readonly DispatcherTimer? _gameProcessTimer;
    private readonly AsyncRelayCommand _restartUncrashedCommand;
    private bool _isUncrashedRunning;
    private int _droneProfileProcessId;

    public bool CanControlUncrashed => _enableNetwork;

    public bool IsUncrashedRunning
    {
        get => _isUncrashedRunning;
        private set
        {
            if (SetProperty(ref _isUncrashedRunning, value))
            {
                OnPropertyChanged(nameof(UncrashedActionText));
                OnPropertyChanged(nameof(UncrashedActionHelp));
                OnPropertyChanged(nameof(MatchGuidanceText));
                _restartUncrashedCommand.NotifyCanExecuteChanged();
            }
        }
    }

    public string UncrashedActionText => LocalizationService.Get(IsUncrashedRunning
        ? "StopUncrashed"
        : "LaunchUncrashed");

    public string UncrashedActionHelp => LocalizationService.Get(IsUncrashedRunning
        ? "StopUncrashedHelp"
        : "LaunchUncrashedHelp");

    private void ToggleUncrashed()
    {
        if (IsUncrashedRunning)
        {
            RequestUncrashedClose();
            return;
        }

        LaunchUncrashed();
    }

    private void LaunchUncrashed()
    {
        try
        {
            _ = Process.Start(new ProcessStartInfo
            {
                FileName = "steam://rungameid/1682970",
                UseShellExecute = true,
            });
            SetStatus("GameLaunchStatus");
            _ = AppExceptionBoundary.RunAsync(
                RefreshGameStateAfterLaunchAsync,
                AppExceptionOrigin.AsyncEvent);
        }
        catch (Exception exception) when (exception is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            SetStatus("GameLaunchFailedStatus");
        }
    }

    private void RequestUncrashedClose()
    {
        var requested = false;
        foreach (var process in GetUncrashedProcesses())
        {
            using (process)
            {
                try
                {
                    requested |= process.CloseMainWindow();
                }
                catch (Exception exception) when (exception is InvalidOperationException or
                                                   System.ComponentModel.Win32Exception or NotSupportedException)
                {
                }
            }
        }

        SetStatus(requested ? "GameCloseRequestedStatus" : "GameCloseFailedStatus");
        RefreshUncrashedProcessState();
    }

    private async Task RestartUncrashedAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        RequestUncrashedClose();
        var waitStartedAt = _clock.GetTimestamp();
        while (!HasMonotonicElapsed(_clock, waitStartedAt, TimeSpan.FromSeconds(12)))
        {
            await Task.Delay(250, cancellationToken).ConfigureAwait(true);
            RefreshUncrashedProcessState();
            if (!IsUncrashedRunning)
            {
                LaunchUncrashed();
                return;
            }
        }

        SetStatus("GameRestartFailedStatus");
    }

    internal static bool HasMonotonicElapsed(
        IMonotonicClock clock,
        long startedAt,
        TimeSpan duration)
    {
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentOutOfRangeException.ThrowIfLessThan(duration, TimeSpan.Zero);
        return clock.GetElapsedTime(startedAt, clock.GetTimestamp()) >= duration;
    }

    private async Task RefreshGameStateAfterLaunchAsync()
    {
        await Task.Delay(1500).ConfigureAwait(true);
        RefreshUncrashedProcessState();
    }

    private void RefreshUncrashedProcessState()
    {
        var processes = GetUncrashedProcesses();
        try
        {
            var processId = processes.Length == 1 ? processes[0].Id : 0;
            if (_droneProfileProcessId != processId)
            {
                _droneProfileProcessId = processId;
                ResetLocalDroneProfileSource(processId);
            }
            IsUncrashedRunning = processes.Length > 0;
        }
        finally
        {
            foreach (var process in processes)
            {
                process.Dispose();
            }
        }
    }

    private static Process[] GetUncrashedProcesses()
    {
        try
        {
            return Process.GetProcessesByName("Uncrashed-Win64-Shipping");
        }
        catch (Exception exception) when (exception is InvalidOperationException or
                                           System.ComponentModel.Win32Exception or NotSupportedException)
        {
            return [];
        }
    }
}
