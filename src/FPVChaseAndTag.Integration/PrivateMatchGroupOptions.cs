using FPVChaseAndTag.Core.Gameplay;
using FPVChaseAndTag.Networking.Protocol;

namespace FPVChaseAndTag.Integration;

public sealed record PrivateMatchGroupParticipant(
    string ParticipantId,
    string DisplayName,
    string? AvatarBase64 = null);

/// <summary>
/// Host-authoritative configuration for one two-to-eight-player match. It is
/// transport-neutral so the deterministic group runtime can be exercised
/// without opening a listener or claiming a real multiplayer result.
/// </summary>
public sealed record PrivateMatchGroupOptions
{
    public required string SessionId { get; init; }

    public required string MatchId { get; init; }

    public string HostParticipantId { get; init; } = PrivateMatchOptions.HostParticipantId;

    public required IReadOnlyList<PrivateMatchGroupParticipant> Participants { get; init; }

    public required ChaseAndTagRules Rules { get; init; }

    public string InitialHunterId { get; init; } = PrivateMatchOptions.HostParticipantId;

    public int RematchAutoReturnSeconds { get; init; } = 10;

    public IReadOnlyList<string> RemoteParticipantIds => Participants
        .Where(participant => !string.Equals(
            participant.ParticipantId,
            HostParticipantId,
            StringComparison.Ordinal))
        .Select(participant => participant.ParticipantId)
        .ToArray();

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
        ArgumentNullException.ThrowIfNull(Participants);
        if (Participants.Count is < 2 or > 8)
        {
            throw new ArgumentOutOfRangeException(nameof(Participants));
        }

        var participantIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var participant in Participants)
        {
            ArgumentNullException.ThrowIfNull(participant);
            _ = new PlayerId(participant.ParticipantId);
            if (!participantIds.Add(participant.ParticipantId))
            {
                throw new ArgumentException("Participant identifiers must be unique.", nameof(Participants));
            }
            if (string.IsNullOrWhiteSpace(participant.DisplayName) ||
                participant.DisplayName.Length > 64 ||
                participant.DisplayName.Any(char.IsControl))
            {
                throw new ArgumentException("A participant display name is invalid.", nameof(Participants));
            }
            if (!AvatarPayload.IsValidOptional(participant.AvatarBase64))
            {
                throw new ArgumentException("A participant avatar payload is invalid.", nameof(Participants));
            }
        }

        if (!participantIds.Contains(HostParticipantId))
        {
            throw new ArgumentException("The host participant is not present in the roster.", nameof(HostParticipantId));
        }
        if (!string.Equals(InitialHunterId, PrivateMatchOptions.RandomHunterId, StringComparison.Ordinal) &&
            !participantIds.Contains(InitialHunterId))
        {
            throw new ArgumentException("The initial hunter is invalid.", nameof(InitialHunterId));
        }
        if (RematchAutoReturnSeconds is < 5 or > 30)
        {
            throw new ArgumentOutOfRangeException(nameof(RematchAutoReturnSeconds));
        }

        ArgumentNullException.ThrowIfNull(Rules);
        Rules.Validate();
        if (Rules.MaximumPlayers != Participants.Count)
        {
            throw new ArgumentException(
                "The rules player limit must equal the immutable group roster size.",
                nameof(Rules));
        }
        Rules.ValidateParticipantOverrides(participantIds.Select(id => new PlayerId(id)));
    }

    public GroupMatchConfigurationMessage ToConfiguration(string recipientParticipantId)
    {
        Validate();
        if (!Participants.Any(participant => string.Equals(
            participant.ParticipantId,
            recipientParticipantId,
            StringComparison.Ordinal)))
        {
            throw new ArgumentException("The configuration recipient is not in the roster.", nameof(recipientParticipantId));
        }

        return new GroupMatchConfigurationMessage(
            SessionId,
            MatchId,
            HostParticipantId,
            recipientParticipantId,
            Participants.Select(participant => new MatchParticipantConfiguration(
                participant.ParticipantId,
                participant.DisplayName,
                participant.AvatarBase64)).ToArray(),
            Rules.CaptureRadiusMeters,
            checked((int)Rules.RecaptureProtection.TotalMilliseconds),
            Rules.RearmDistanceMeters,
            checked((int)Rules.InitialCountdown.TotalMilliseconds),
            Rules.MatchDuration is { } duration ? checked((int)duration.TotalSeconds) : null,
            InitialHunterId,
            RequiresRealTelemetry: true,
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

    public static PrivateMatchGroupOptions FromConfiguration(GroupMatchConfigurationMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);
        if (!message.RequiresRealTelemetry)
        {
            throw new ArgumentException("The received group configuration is unsupported.", nameof(message));
        }
        if (message.Participants is null)
        {
            throw new ArgumentException("The received group roster is missing.", nameof(message));
        }

        var options = new PrivateMatchGroupOptions
        {
            SessionId = message.SessionId,
            MatchId = message.MatchId,
            HostParticipantId = message.HostParticipantId,
            Participants = message.Participants.Select(participant => new PrivateMatchGroupParticipant(
                participant.ParticipantId,
                participant.DisplayName,
                participant.AvatarBase64)).ToArray(),
            InitialHunterId = message.InitialHunterId,
            RematchAutoReturnSeconds = message.RematchAutoReturnSeconds,
            Rules = new ChaseAndTagRules
            {
                CaptureRadiusMeters = message.CaptureRadiusMeters,
                RecaptureProtection = TimeSpan.FromMilliseconds(message.RecaptureProtectionMilliseconds),
                RearmDistanceMeters = message.RearmDistanceMeters,
                InitialCountdown = TimeSpan.FromMilliseconds(message.InitialCountdownMilliseconds),
                MatchDuration = message.MatchDurationSeconds is { } seconds
                    ? TimeSpan.FromSeconds(seconds)
                    : null,
                MaximumPlayers = message.Participants.Count,
                GameMode = message.GameMode,
                InfectionRotationCount = message.InfectionRotationCount,
                EasyHunterEnabled = message.EasyHunterEnabled,
                EasyHunterMaximumRadiusMeters = message.EasyHunterMaximumRadiusMeters,
                EasyHunterRampDuration = TimeSpan.FromMilliseconds(message.EasyHunterRampMilliseconds),
                ScoreGapEasyHunterEnabled = message.ScoreGapEasyHunterEnabled,
                ScoreGapEasyHunterMaximumRadiusMeters = message.ScoreGapEasyHunterMaximumRadiusMeters,
                ScoreGapEasyHunterFullAssistGap = TimeSpan.FromMilliseconds(
                    message.ScoreGapEasyHunterFullAssistGapMilliseconds),
                PlayerCaptureRadii = (message.PlayerCaptureRadii ??
                    Array.Empty<PlayerCaptureRadiusConfiguration>())
                    .Select(value => new PlayerCaptureRadius(
                        new PlayerId(value.ParticipantId),
                        value.CaptureRadiusMeters))
                    .ToArray(),
            },
        };
        options.Validate();
        if (!options.Participants.Any(participant => string.Equals(
            participant.ParticipantId,
            message.RecipientParticipantId,
            StringComparison.Ordinal)))
        {
            throw new ArgumentException("The group configuration recipient is invalid.", nameof(message));
        }
        return options;
    }
}
