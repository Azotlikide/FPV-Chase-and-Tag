using FPVChaseAndTag.Core.Gameplay;
using FPVChaseAndTag.Networking.Protocol;

namespace FPVChaseAndTag.Integration;

public sealed record PrivateMatchOptions
{
    public const string HostParticipantId = "HOST";
    public const string ClientParticipantId = "CLIENT";
    public const string RandomHunterId = MatchConfigurationSelections.RandomInitialHunter;

    public required string SessionId { get; init; }

    public required string MatchId { get; init; }

    public required string HostDisplayName { get; init; }

    public required string ClientDisplayName { get; init; }

    public string? HostAvatarBase64 { get; init; }

    public string? ClientAvatarBase64 { get; init; }

    public required ChaseAndTagRules Rules { get; init; }

    public string InitialHunterId { get; init; } = HostParticipantId;

    public int RematchAutoReturnSeconds { get; init; } = 10;

    public void Validate()
    {
        if (SessionId.Length != 32 || SessionId.Any(character => !Uri.IsHexDigit(character)))
        {
            throw new ArgumentException("The private-match session identifier is invalid.", nameof(SessionId));
        }
        if (string.IsNullOrWhiteSpace(MatchId) || MatchId.Length > 64)
        {
            throw new ArgumentException("The private-match identifier is invalid.", nameof(MatchId));
        }
        ValidateDisplayName(HostDisplayName, nameof(HostDisplayName));
        ValidateDisplayName(ClientDisplayName, nameof(ClientDisplayName));
        ValidateAvatar(HostAvatarBase64, nameof(HostAvatarBase64));
        ValidateAvatar(ClientAvatarBase64, nameof(ClientAvatarBase64));
        ArgumentNullException.ThrowIfNull(Rules);
        Rules.Validate();
        Rules.ValidateParticipantOverrides([
            new PlayerId(HostParticipantId),
            new PlayerId(ClientParticipantId),
        ]);
        if (!IsValidInitialHunterId(InitialHunterId))
        {
            throw new ArgumentException("The initial hunter is invalid.", nameof(InitialHunterId));
        }
        if (RematchAutoReturnSeconds is < 5 or > 30)
        {
            throw new ArgumentOutOfRangeException(nameof(RematchAutoReturnSeconds));
        }
    }

    public MatchConfigurationMessage ToConfiguration()
    {
        Validate();
        return new MatchConfigurationMessage(
            SessionId,
            MatchId,
            HostParticipantId,
            ClientParticipantId,
            HostDisplayName,
            ClientDisplayName,
            Rules.CaptureRadiusMeters,
            checked((int)Rules.RecaptureProtection.TotalMilliseconds),
            Rules.RearmDistanceMeters,
            checked((int)Rules.InitialCountdown.TotalMilliseconds),
            Rules.MatchDuration is { } duration ? checked((int)duration.TotalSeconds) : null,
            InitialHunterId,
            RequiresRealTelemetry: true,
            HostAvatarBase64,
            ClientAvatarBase64,
            RematchAutoReturnSeconds,
            Rules.GameMode,
            Rules.EasyHunterEnabled,
            Rules.EasyHunterMaximumRadiusMeters,
            checked((int)Rules.EasyHunterRampDuration.TotalMilliseconds),
            Rules.PlayerCaptureRadii.Select(value => new PlayerCaptureRadiusConfiguration(
                value.PlayerId.Value,
                value.CaptureRadiusMeters)).ToArray())
        {
            InfectionRotationCount = Rules.InfectionRotationCount,
            ScoreGapEasyHunterEnabled = Rules.ScoreGapEasyHunterEnabled,
            ScoreGapEasyHunterMaximumRadiusMeters = Rules.ScoreGapEasyHunterMaximumRadiusMeters,
            ScoreGapEasyHunterFullAssistGapMilliseconds = checked(
                (int)Rules.ScoreGapEasyHunterFullAssistGap.TotalMilliseconds),
        };
    }

    public static PrivateMatchOptions FromConfiguration(MatchConfigurationMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);
        if (!message.RequiresRealTelemetry || message.HostParticipantId != HostParticipantId ||
            message.ClientParticipantId != ClientParticipantId)
        {
            throw new ArgumentException("The received private-match configuration is unsupported.", nameof(message));
        }

        var options = new PrivateMatchOptions
        {
            SessionId = message.SessionId,
            MatchId = message.MatchId,
            HostDisplayName = message.HostDisplayName,
            ClientDisplayName = message.ClientDisplayName,
            HostAvatarBase64 = message.HostAvatarBase64,
            ClientAvatarBase64 = message.ClientAvatarBase64,
            InitialHunterId = message.InitialHunterId,
            RematchAutoReturnSeconds = message.RematchAutoReturnSeconds,
            Rules = new ChaseAndTagRules
            {
                CaptureRadiusMeters = message.CaptureRadiusMeters,
                RecaptureProtection = TimeSpan.FromMilliseconds(message.RecaptureProtectionMilliseconds),
                RearmDistanceMeters = message.RearmDistanceMeters,
                InitialCountdown = TimeSpan.FromMilliseconds(message.InitialCountdownMilliseconds),
                MatchDuration = message.MatchDurationSeconds is { } seconds ? TimeSpan.FromSeconds(seconds) : null,
                MaximumPlayers = 2,
                GameMode = message.GameMode,
                InfectionRotationCount = message.InfectionRotationCount,
                EasyHunterEnabled = message.EasyHunterEnabled,
                EasyHunterMaximumRadiusMeters = message.EasyHunterMaximumRadiusMeters,
                EasyHunterRampDuration = TimeSpan.FromMilliseconds(message.EasyHunterRampMilliseconds),
                ScoreGapEasyHunterEnabled = message.ScoreGapEasyHunterEnabled,
                ScoreGapEasyHunterMaximumRadiusMeters = message.ScoreGapEasyHunterMaximumRadiusMeters,
                ScoreGapEasyHunterFullAssistGap = TimeSpan.FromMilliseconds(
                    message.ScoreGapEasyHunterFullAssistGapMilliseconds),
                PlayerCaptureRadii = (message.PlayerCaptureRadii ?? Array.Empty<PlayerCaptureRadiusConfiguration>())
                    .Select(value => new PlayerCaptureRadius(
                        new PlayerId(value.ParticipantId),
                        value.CaptureRadiusMeters))
                    .ToArray(),
            },
        };
        options.Validate();
        return options;
    }

    private static void ValidateDisplayName(string value, string parameterName)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > 64 || value.Any(char.IsControl))
        {
            throw new ArgumentException("The display name is invalid.", parameterName);
        }
    }

    private static void ValidateAvatar(string? value, string parameterName)
    {
        if (!AvatarPayload.IsValidOptional(value))
        {
            throw new ArgumentException("The avatar payload is invalid.", parameterName);
        }
    }

    public static bool IsValidInitialHunterId(string? value) =>
        value is HostParticipantId or ClientParticipantId or RandomHunterId;
}
