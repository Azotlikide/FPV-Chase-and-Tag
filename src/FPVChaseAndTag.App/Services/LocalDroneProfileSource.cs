using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using FPVChaseAndTag.Core.Profiles;
using FPVChaseAndTag.Core.Timing;
using FPVChaseAndTag.Installation;
using FPVChaseAndTag.Telemetry;

namespace FPVChaseAndTag.App.Services;

internal sealed record LocalDroneObservation(
    string DroneId,
    string DisplayName,
    byte[]? ThumbnailJpeg,
    bool AllowsNameOnlyImageReuse);

internal sealed class LocalDroneProfileSource(IMonotonicClock clock, int processId)
{
    private static readonly TimeSpan TelemetryFreshness = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan BuildApprovalRetryDelay = TimeSpan.FromSeconds(1);
    private readonly UncrashedSelectedDroneReader _savedSelection = new();
    private bool? _isApprovedBuild;
    private long? _lastApprovalCheckAt;
    private bool _hasSavedSelection;
    private bool _hasAdvancingTelemetry;
    private TelemetryFrame? _lastTelemetry;
    private long _lastTelemetryAt;

    internal async Task<LocalDroneObservation?> ReadAsync()
    {
        if (_isApprovedBuild is null &&
            (_lastApprovalCheckAt is not { } attemptedAt ||
             clock.GetElapsedTime(attemptedAt, clock.GetTimestamp()) >= BuildApprovalRetryDelay))
        {
            _lastApprovalCheckAt = clock.GetTimestamp();
            _isApprovedBuild = await ConfirmGameBuildAsync().ConfigureAwait(false);
        }
        if (_isApprovedBuild != true)
        {
            return null;
        }

        return Observe(_savedSelection.Read(), ReadLegacyTelemetry);
    }

    private async Task<bool?> ConfirmGameBuildAsync()
    {
        try
        {
            using var process = Process.GetProcessById(processId);
            var path = process.MainModule?.FileName;
            if (string.IsNullOrWhiteSpace(path))
            {
                return null;
            }
            var file = new FileInfo(path);
            if (!file.Exists || file.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                return false;
            }
            await using var stream = new FileStream(
                file.FullName,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                bufferSize: 64 * 1024,
                FileOptions.Asynchronous | FileOptions.SequentialScan);
            var actual = await SHA256.HashDataAsync(stream).ConfigureAwait(false);
            return CryptographicOperations.FixedTimeEquals(
                actual, Convert.FromHexString(TelemetryInstallationManager.ApprovedGameExecutableSha256));
        }
        catch (Exception exception) when (exception is ArgumentException or IOException or
                                           UnauthorizedAccessException or InvalidOperationException or
                                           System.ComponentModel.Win32Exception or NotSupportedException)
        {
            return null;
        }
    }

    internal LocalDroneObservation? Observe(
        UncrashedSelectedDroneObservation? saved,
        Func<TelemetryFrame?> readLegacyTelemetry)
    {
        if (saved is not null)
        {
            _hasSavedSelection = true;
            return new(saved.DroneId, saved.DisplayName, saved.ThumbnailJpeg, AllowsNameOnlyImageReuse: false);
        }
        if (_hasSavedSelection)
        {
            return null;
        }

        var frame = readLegacyTelemetry();
        var now = clock.GetTimestamp();
        if (frame is not null)
        {
            if (_lastTelemetry is null || _lastTelemetry.SessionEpoch != frame.SessionEpoch)
            {
                _hasAdvancingTelemetry = false;
                _lastTelemetry = frame;
                _lastTelemetryAt = now;
            }
            else if (unchecked((int)(frame.Sequence - _lastTelemetry.Sequence)) > 0)
            {
                _hasAdvancingTelemetry = true;
                _lastTelemetry = frame;
                _lastTelemetryAt = now;
            }
        }
        var fresh = _hasAdvancingTelemetry &&
            clock.GetElapsedTime(_lastTelemetryAt, now) <= TelemetryFreshness &&
            _lastTelemetry is { } telemetry && HasUsableTelemetryIdentity(telemetry)
            ? telemetry
            : null;

        return fresh is not null
            ? new(fresh.DroneId!, fresh.DroneDisplayName!, ThumbnailJpeg: null, AllowsNameOnlyImageReuse: true)
            : null;
    }

    private static TelemetryFrame? ReadLegacyTelemetry() =>
        UncrashedTelemetryFileReader.TryReadLatest(
            TelemetryPaths.GetUncrashedTelemetryFile(), out var frame, out _) ? frame : null;

    internal static bool HasUsableTelemetryIdentity(TelemetryFrame frame) =>
        frame.State.HasFlag(TelemetryState.DroneIdentityKnown) &&
        !string.IsNullOrWhiteSpace(frame.DroneId) &&
        DroneProfileDisplayName.IsPlausible(frame.DroneDisplayName) &&
        frame.DroneProfileGeneration != 0;
}
