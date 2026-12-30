using System.Windows.Threading;
using FPVChaseAndTag.App.Infrastructure;
using FPVChaseAndTag.App.Services;
using FPVChaseAndTag.Integration;
using FPVChaseAndTag.Networking.Protocol;
using FPVChaseAndTag.Telemetry;

namespace FPVChaseAndTag.App.ViewModels;

public sealed partial class MainViewModel
{
    internal static readonly TimeSpan DroneProfilePollingInterval = TimeSpan.FromMilliseconds(250);
    private readonly DroneThumbnailCache _droneProfileCache = new();
    private readonly Dictionary<string, DroneProfileUpdateMessage> _remoteDroneProfiles = new(StringComparer.Ordinal);
    private DispatcherTimer? _droneProfileTimer;
    private LocalDroneProfileSource? _localDroneProfileSource;
    private bool _readingLocalDroneProfile;
    private uint _droneProcessGeneration;
    private uint _localDroneGeneration;
    private byte[]? _processedDroneJpeg;
    private LocalDroneProfilePresentation? _localDroneProfile;
    private PrivateMatchSessionControl? _publishedDroneProfileControl;
    private string? _publishedDroneProfileFingerprint;

    private void StartDroneProfileMonitoring()
    {
        _droneProfileTimer = new DispatcherTimer(
            DroneProfilePollingInterval,
            DispatcherPriority.Background,
            (_, _) => _ = AppExceptionBoundary.RunAsync(
                RefreshLocalDroneProfileAsync, AppExceptionOrigin.AsyncEvent),
            Dispatcher.CurrentDispatcher);
        _droneProfileTimer.Start();
    }

    private async Task RefreshLocalDroneProfileAsync()
    {
        var source = _localDroneProfileSource;
        if (source is null || _readingLocalDroneProfile)
        {
            return;
        }

        _readingLocalDroneProfile = true;
        try
        {
            var candidate = await Task.Run(source.ReadAsync);
            if (!ReferenceEquals(source, _localDroneProfileSource))
            {
                return;
            }
            if (candidate is null)
            {
                ClearLocalDroneProfile();
                return;
            }
            await UpdateLocalDroneProfileAsync(source, candidate);
        }
        finally
        {
            _readingLocalDroneProfile = false;
        }
    }

    private async Task UpdateLocalDroneProfileAsync(LocalDroneProfileSource source, LocalDroneObservation candidate)
    {
        var identityChanged = _localDroneProfile is not { } active ||
            active.DroneId != candidate.DroneId || active.DisplayName != candidate.DisplayName;
        if (identityChanged)
        {
            _processedDroneJpeg = null;
            _localDroneGeneration = NextDroneGeneration(_localDroneGeneration);
            ApplyLocalDroneProfile(
                _droneProcessGeneration, candidate.DroneId, candidate.DisplayName, _localDroneGeneration,
                null, null, null, null);
        }

        var jpegChanged = candidate.ThumbnailJpeg is not null &&
            !ReferenceEquals(candidate.ThumbnailJpeg, _processedDroneJpeg);
        if (identityChanged || jpegChanged)
        {
            _processedDroneJpeg = candidate.ThumbnailJpeg;
            var thumbnail = await Task.Run(() => ReadOrStoreDroneThumbnail(candidate, identityChanged));
            if (!ReferenceEquals(source, _localDroneProfileSource))
            {
                return;
            }
            if (thumbnail is not null && _localDroneProfile is { } current)
            {
                ApplyLocalDroneThumbnail(current, thumbnail);
            }
        }
    }

    private DroneThumbnailCacheEntry? ReadOrStoreDroneThumbnail(LocalDroneObservation candidate, bool checkCache)
    {
        if (candidate.ThumbnailJpeg is { } jpeg &&
            DroneThumbnailExtractor.TryNormalizeJpeg(jpeg) is { } capture)
        {
            _ = _droneProfileCache.TryStore(candidate.DroneId, candidate.DisplayName, capture);
            return new(
                candidate.DroneId, candidate.DisplayName, capture.PngBytes!, capture.PixelWidth, capture.PixelHeight,
                capture.Sha256!, capture.PreviewPngBytes, capture.PreviewPixelWidth,
                capture.PreviewPixelHeight, capture.PreviewSha256);
        }

        if (!checkCache)
        {
            return null;
        }
        return _droneProfileCache.LoadImageForCurrentDrone(
            candidate.DroneId, candidate.DisplayName, candidate.AllowsNameOnlyImageReuse);
    }

    internal static bool HasUsableDroneProfileIdentity(TelemetryFrame frame) =>
        LocalDroneProfileSource.HasUsableTelemetryIdentity(frame);

    private static uint NextDroneGeneration(uint generation) => generation == uint.MaxValue ? 1 : generation + 1;

    private void ResetLocalDroneProfileSource(int processId)
    {
        _localDroneProfileSource = processId != 0 ? new LocalDroneProfileSource(_clock, processId) : null;
        _droneProcessGeneration = NextDroneGeneration(_droneProcessGeneration);
        ClearLocalDroneProfile();
    }

    internal bool ApplyDroneProfileForPreview(
        TelemetryFrame frame,
        byte[]? thumbnailPng = null,
        string? thumbnailSha256 = null,
        byte[]? previewPng = null,
        string? previewSha256 = null)
    {
        if (!HasUsableDroneProfileIdentity(frame))
        {
            ClearLocalDroneProfile();
            return false;
        }

        ApplyLocalDroneProfile(
            frame.SessionEpoch,
            frame.DroneId!,
            frame.DroneDisplayName!,
            frame.DroneProfileGeneration,
            thumbnailPng,
            thumbnailSha256,
            previewPng,
            previewSha256);
        return true;
    }

    private void ApplyLocalDroneThumbnail(LocalDroneProfilePresentation current, DroneThumbnailCacheEntry image) =>
        ApplyLocalDroneProfile(
            current.SessionEpoch, current.DroneId, current.DisplayName, current.ProfileGeneration,
            image.PngBytes, image.Sha256, image.PreviewPngBytes, image.PreviewSha256);

    private void ApplyLocalDroneProfile(
        uint sessionEpoch,
        string droneId,
        string displayName,
        uint profileGeneration,
        byte[]? thumbnailPng,
        string? thumbnailSha256,
        byte[]? previewPng,
        string? previewSha256)
    {
        var next = new LocalDroneProfilePresentation(
            sessionEpoch,
            droneId,
            displayName,
            profileGeneration,
            thumbnailPng?.ToArray(),
            thumbnailSha256,
            previewPng?.ToArray(),
            previewSha256);
        var fingerprint = next.Fingerprint;
        if (!string.Equals(_localDroneProfile?.Fingerprint, fingerprint, StringComparison.Ordinal))
        {
            _localDroneProfile = next;
            var localParticipant = Participants.FirstOrDefault(participant => participant.IsLocal);
            localParticipant?.ApplyDroneProfile(
                next.DroneId,
                next.DisplayName,
                next.ProfileGeneration,
                next.ThumbnailPng,
                next.ThumbnailSha256);
            localParticipant?.ApplyDronePreview(next.PreviewPng, next.PreviewSha256);
        }
        PublishLocalDroneProfile();
    }

    private PrivateMatchSessionControl InitializeSessionControl()
    {
        var control = new PrivateMatchSessionControl
        {
            KeepConnectionOpenAfterMatch = true,
        };
        _sessionControl = control;
        // The selection may already be stable before this room exists.
        PublishLocalDroneProfile();
        return control;
    }

    private void PublishLocalDroneProfile()
    {
        var control = _sessionControl;
        var profile = _localDroneProfile;
        if (control is null || profile is null ||
            ReferenceEquals(control, _publishedDroneProfileControl) &&
            string.Equals(profile.WireFingerprint, _publishedDroneProfileFingerprint, StringComparison.Ordinal))
        {
            return;
        }
        try
        {
            control.SetLocalDroneProfile(
                profile.DroneId,
                profile.DisplayName,
                profile.ProfileGeneration,
                profile.ThumbnailPng,
                profile.ThumbnailSha256,
                sourceEpoch: profile.SessionEpoch);
            _publishedDroneProfileControl = control;
            _publishedDroneProfileFingerprint = profile.WireFingerprint;
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or OverflowException)
        {
        }
    }

    private void ClearLocalDroneProfile()
    {
        _processedDroneJpeg = null;
        if (_localDroneProfile is null)
        {
            return;
        }
        _localDroneProfile = null;
        Participants.FirstOrDefault(participant => participant.IsLocal)?.ClearDroneProfile();
        _sessionControl?.ClearLocalDroneProfile();
        _publishedDroneProfileControl = null;
        _publishedDroneProfileFingerprint = null;
    }

    internal void ApplyReceivedDroneProfile(DroneProfileUpdateMessage profile)
    {
        var participant = Participants.FirstOrDefault(item => string.Equals(
            item.ParticipantId,
            profile.ParticipantId,
            StringComparison.Ordinal));
        if (participant?.IsLocal == true)
        {
            return;
        }
        if (!_remoteDroneProfiles.ContainsKey(profile.ParticipantId) &&
            _remoteDroneProfiles.Count >= TelemetryActorSet.MaximumActors)
        {
            return;
        }
        var retained = profile with { ThumbnailPng = profile.ThumbnailPng?.ToArray() };
        _remoteDroneProfiles[profile.ParticipantId] = retained;
        if (participant is not null)
        {
            ApplyRemoteDroneProfile(participant, retained);
        }
    }

    private void ApplyStoredDroneProfile(ParticipantViewModel participant)
    {
        if (participant.IsLocal)
        {
            if (_localDroneProfile is { } local)
            {
                participant.ApplyDroneProfile(
                    local.DroneId,
                    local.DisplayName,
                    local.ProfileGeneration,
                    local.ThumbnailPng,
                    local.ThumbnailSha256);
                participant.ApplyDronePreview(local.PreviewPng, local.PreviewSha256);
            }
            return;
        }
        if (_remoteDroneProfiles.TryGetValue(participant.ParticipantId, out var remote))
        {
            ApplyRemoteDroneProfile(participant, remote);
        }
    }

    private static void ApplyRemoteDroneProfile(ParticipantViewModel participant, DroneProfileUpdateMessage profile)
    {
        if (!profile.HasIdentity)
        {
            participant.ClearDroneProfile();
            return;
        }
        participant.ApplyDroneProfile(
            profile.DroneId, profile.DisplayName, profile.ProfileGeneration, profile.ThumbnailPng, profile.ThumbnailSha256);
    }

    private void ResetRemoteDroneProfiles()
    {
        _remoteDroneProfiles.Clear();
        foreach (var participant in Participants)
        {
            if (participant.IsLocal)
            {
                ApplyStoredDroneProfile(participant);
            }
            else
            {
                participant.ClearDroneProfile();
            }
        }
    }

    private sealed record LocalDroneProfilePresentation(
        uint SessionEpoch,
        string DroneId,
        string DisplayName,
        uint ProfileGeneration,
        byte[]? ThumbnailPng,
        string? ThumbnailSha256,
        byte[]? PreviewPng,
        string? PreviewSha256)
    {
        public string WireFingerprint => string.Join(
            '|',
            SessionEpoch.ToString(System.Globalization.CultureInfo.InvariantCulture),
            DroneId,
            DisplayName,
            ProfileGeneration.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ThumbnailSha256 ?? string.Empty);

        public string Fingerprint => string.Join(
            '|',
            WireFingerprint,
            PreviewSha256 ?? string.Empty);
    }
}
