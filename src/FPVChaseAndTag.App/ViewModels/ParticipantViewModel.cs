using FPVChaseAndTag.App.Infrastructure;
using FPVChaseAndTag.App.Services;
using FPVChaseAndTag.Core.Gameplay;
using FPVChaseAndTag.Core.Profiles;
using System.Globalization;
using System.Windows.Media;

namespace FPVChaseAndTag.App.ViewModels;

public sealed class ParticipantViewModel(
    string displayName,
    bool isLocal,
    bool isHost,
    bool isReady,
    string participantId = "",
    string? avatarBase64 = null,
    double captureRadiusMeters = 1.5d,
    bool isPlaceholder = false) : ObservableObject
{
    internal static string SlotName(int zeroBasedIndex) => $"Player {(char)('A' + zeroBasedIndex)}";

    private string _displayName = displayName;
    private bool _isReady = isReady;
    private PlayerRole? _role;
    private string? _avatarBase64 = avatarBase64;
    private ImageSource? _avatarSource = AvatarImageService.TryDecodeNetworkPayload(avatarBase64);
    private string? _droneId;
    private string? _droneDisplayName;
    private uint _droneProfileGeneration;
    private string? _droneThumbnailSha256;
    private ImageSource? _droneImageSource;
    private string? _dronePreviewSha256;
    private ImageSource? _dronePreviewImageSource;
    private ParticipantLatencyPresentation _latency = ParticipantLatencyPresentation.Unknown;
    private double _captureRadiusMeters = Math.Clamp(
        double.IsFinite(captureRadiusMeters) ? captureRadiusMeters : 1.5d,
        0.1d,
        25d);
    private bool _isPlaceholder = isPlaceholder;

    public string ParticipantId { get; } = participantId;

    public string DisplayName
    {
        get => _displayName;
        private set
        {
            if (SetProperty(ref _displayName, value))
            {
                OnPropertyChanged(nameof(DisplayNameText));
            }
        }
    }

    public bool IsLocal { get; } = isLocal;

    public bool IsRemote => !IsLocal;

    public bool IsHost { get; } = isHost;

    public bool IsPlaceholder
    {
        get => _isPlaceholder;
        private set => SetProperty(ref _isPlaceholder, value);
    }

    public double CaptureRadiusMeters
    {
        get => _captureRadiusMeters;
        set => SetProperty(
            ref _captureRadiusMeters,
            Math.Clamp(double.IsFinite(value) ? value : 1.5d, 0.1d, 25d));
    }

    public ImageSource? AvatarSource
    {
        get => _avatarSource;
        private set
        {
            if (SetProperty(ref _avatarSource, value))
            {
                OnPropertyChanged(nameof(HasAvatar));
            }
        }
    }

    public bool HasAvatar => AvatarSource is not null;

    public ImageSource? DroneImageSource
    {
        get => _droneImageSource;
        private set
        {
            if (SetProperty(ref _droneImageSource, value))
            {
                OnPropertyChanged(nameof(HasDroneImage));
                OnPropertyChanged(nameof(PreviewImageSource));
                OnPropertyChanged(nameof(HasPreviewImage));
            }
        }
    }

    public bool HasDroneImage => DroneImageSource is not null;

    public ImageSource? PreviewImageSource => _dronePreviewImageSource ?? DroneImageSource;

    public bool HasPreviewImage => PreviewImageSource is not null;

    public bool HasDroneIdentity => _droneId is not null;

    public string DroneDisplayText => _droneDisplayName ?? LocalizationService.Get("DroneProfileWaiting");

    public bool IsReady
    {
        get => _isReady;
        set
        {
            if (SetProperty(ref _isReady, value))
            {
                OnPropertyChanged(nameof(ReadyStatusText));
            }
        }
    }

    public string DisplayNameText => IsLocal
        ? $"{DisplayName} ({LocalizationService.Get("You")})"
        : DisplayName;

    public string LocalLabelText => IsLocal
        ? $"({LocalizationService.Get("You")})"
        : string.Empty;

    public string ReadyStatusText => LocalizationService.Get(IsReady ? "Ready" : "NotReady");

    public bool HasLatencySample => _latency.RoundTripMilliseconds.HasValue;

    public int LatencyQualityLevel => (int)_latency.Quality;

    public bool LatencyBar1Active => _latency.ActiveBarCount >= 1;

    public bool LatencyBar2Active => _latency.ActiveBarCount >= 2;

    public bool LatencyBar3Active => _latency.ActiveBarCount >= 3;

    public string LatencyDisplayText => _latency switch
    {
        { RoundTripMilliseconds: null } => LocalizationService.Get("LatencyUnknownText"),
        { RoundTripMilliseconds: > 999 } => LocalizationService.Get("LatencyOver999Text"),
        { RoundTripMilliseconds: int milliseconds } =>
            $"{milliseconds.ToString(CultureInfo.CurrentCulture)} ms",
    };

    public string LatencyAccessibilityText
    {
        get
        {
            if (_latency.RoundTripMilliseconds is not { } milliseconds)
            {
                return LocalizationService.Get(IsHost
                    ? "LatencyHostUnknownAccessibility"
                    : "LatencyUnknownAccessibility");
            }

            return LocalizationService.Get(IsHost
                    ? "LatencyHostAccessibilityFormat"
                    : "LatencyAccessibilityFormat")
                .Replace(
                    "{0}",
                    milliseconds.ToString(CultureInfo.CurrentCulture),
                    StringComparison.Ordinal)
                .Replace(
                    "{1}",
                    LocalizationService.Get(LatencyQualityResourceKey(_latency.Quality)),
                    StringComparison.Ordinal);
        }
    }

    public PlayerRole? Role
    {
        get => _role;
        set
        {
            if (SetProperty(ref _role, value))
            {
                OnPropertyChanged(nameof(RoleText));
                OnPropertyChanged(nameof(IsHunter));
            }
        }
    }

    public string RoleText => Role switch
    {
        PlayerRole.Hunter => LocalizationService.Get("HunterRole"),
        PlayerRole.Evader => LocalizationService.Get("RunnerRole"),
        _ => LocalizationService.Get("WaitingRole"),
    };

    public bool IsHunter => Role == PlayerRole.Hunter;

    public void Apply(string displayName, bool ready, PlayerRole? role)
    {
        DisplayName = displayName;
        IsReady = ready;
        Role = role;
        IsPlaceholder = false;
    }

    internal void ApplyCaptureRadius(double captureRadiusMeters) =>
        CaptureRadiusMeters = captureRadiusMeters;

    public void ApplyAvatar(string? avatarBase64)
    {
        if (string.Equals(_avatarBase64, avatarBase64, StringComparison.Ordinal))
        {
            return;
        }
        _avatarBase64 = avatarBase64;
        AvatarSource = AvatarImageService.TryDecodeNetworkPayload(avatarBase64);
    }

    internal void ApplyDroneProfile(
        string droneId,
        string displayName,
        uint profileGeneration,
        byte[]? thumbnailPng,
        string? thumbnailSha256)
    {
        if (!DroneProfileDisplayName.IsPlausible(displayName))
        {
            ClearDroneProfile();
            return;
        }

        if (string.Equals(_droneId, droneId, StringComparison.Ordinal) &&
            string.Equals(_droneDisplayName, displayName, StringComparison.Ordinal) &&
            _droneProfileGeneration == profileGeneration &&
            string.Equals(_droneThumbnailSha256, thumbnailSha256, StringComparison.Ordinal))
        {
            return;
        }

        var identityChanged = !string.Equals(_droneId, droneId, StringComparison.Ordinal) ||
            _droneProfileGeneration != profileGeneration;
        if (identityChanged)
        {
            _dronePreviewSha256 = null;
            SetDronePreviewImageSource(null);
        }

        _droneId = droneId;
        _droneDisplayName = displayName;
        _droneProfileGeneration = profileGeneration;
        _droneThumbnailSha256 = thumbnailSha256;
        DroneImageSource = DroneThumbnailCache.TryDecodeNetworkPayload(thumbnailPng, thumbnailSha256);
        OnPropertyChanged(nameof(HasDroneIdentity));
        OnPropertyChanged(nameof(DroneDisplayText));
    }

    internal void ApplyDronePreview(byte[]? previewPng, string? previewSha256)
    {
        if (string.Equals(_dronePreviewSha256, previewSha256, StringComparison.Ordinal) &&
            (_dronePreviewImageSource is not null || previewPng is null))
        {
            return;
        }

        _dronePreviewSha256 = previewSha256;
        SetDronePreviewImageSource(DroneThumbnailCache.TryDecodeLocalPreview(previewPng, previewSha256));
    }

    internal void ClearDroneProfile()
    {
        if (_droneId is null && _droneDisplayName is null && DroneImageSource is null &&
            _dronePreviewImageSource is null)
        {
            return;
        }
        _droneId = null;
        _droneDisplayName = null;
        _droneProfileGeneration = 0;
        _droneThumbnailSha256 = null;
        _dronePreviewSha256 = null;
        SetDronePreviewImageSource(null);
        DroneImageSource = null;
        OnPropertyChanged(nameof(HasDroneIdentity));
        OnPropertyChanged(nameof(DroneDisplayText));
    }

    internal void ApplyLatency(ParticipantLatencyPresentation latency)
    {
        if (_latency == latency)
        {
            return;
        }

        _latency = latency;
        OnPropertyChanged(nameof(HasLatencySample));
        OnPropertyChanged(nameof(LatencyQualityLevel));
        OnPropertyChanged(nameof(LatencyBar1Active));
        OnPropertyChanged(nameof(LatencyBar2Active));
        OnPropertyChanged(nameof(LatencyBar3Active));
        OnPropertyChanged(nameof(LatencyDisplayText));
        OnPropertyChanged(nameof(LatencyAccessibilityText));
        OnPropertyChanged(nameof(DroneDisplayText));
    }

    public void RefreshLocalization()
    {
        OnPropertyChanged(nameof(RoleText));
        OnPropertyChanged(nameof(DisplayNameText));
        OnPropertyChanged(nameof(LocalLabelText));
        OnPropertyChanged(nameof(ReadyStatusText));
        OnPropertyChanged(nameof(LatencyDisplayText));
        OnPropertyChanged(nameof(LatencyAccessibilityText));
        OnPropertyChanged(nameof(DroneDisplayText));
    }

    private void SetDronePreviewImageSource(ImageSource? imageSource)
    {
        if (SetProperty(ref _dronePreviewImageSource, imageSource, nameof(PreviewImageSource)))
        {
            OnPropertyChanged(nameof(HasPreviewImage));
        }
    }

    private static string LatencyQualityResourceKey(LatencyQuality quality) => quality switch
    {
        LatencyQuality.Excellent => "LatencyExcellent",
        LatencyQuality.Good => "LatencyGood",
        LatencyQuality.Fair => "LatencyFair",
        LatencyQuality.Poor => "LatencyPoor",
        LatencyQuality.Critical => "LatencyCritical",
        _ => "LatencyUnknown",
    };
}
