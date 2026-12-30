namespace FPVChaseAndTag.Core.Gameplay;

public readonly record struct CaptureRadiusContext(
    PlayerId Evader,
    TimeSpan HunterTenure,
    TimeSpan HunterTotalActiveEscape,
    TimeSpan EvaderTotalActiveEscape);

public sealed record ChaseAndTagRules
{
    public ChaseAndTagGameMode GameMode { get; init; } = ChaseAndTagGameMode.Classic;

    public float CaptureRadiusMeters { get; init; } = 1.5f;

    public IReadOnlyList<PlayerCaptureRadius> PlayerCaptureRadii { get; init; } =
        Array.Empty<PlayerCaptureRadius>();

    public bool EasyHunterEnabled { get; init; }

    public float EasyHunterMaximumRadiusMeters { get; init; } = 1.5f;

    public TimeSpan EasyHunterRampDuration { get; init; } = TimeSpan.FromSeconds(30);

    public bool ScoreGapEasyHunterEnabled { get; init; }

    public float ScoreGapEasyHunterMaximumRadiusMeters { get; init; } = 4f;

    public TimeSpan ScoreGapEasyHunterFullAssistGap { get; init; } = TimeSpan.FromSeconds(120);

    public TimeSpan RecaptureProtection { get; init; } = TimeSpan.FromSeconds(2);

    public float RearmDistanceMeters { get; init; } = 2f;

    public TimeSpan InitialCountdown { get; init; } = TimeSpan.FromSeconds(5);

    public TimeSpan? MatchDuration { get; init; } = TimeSpan.FromMinutes(5);

    public int InfectionRotationCount { get; init; } = 1;

    public int MaximumPlayers { get; init; } = 8;

    public float MaximumEffectiveCaptureRadiusMeters
    {
        get
        {
            var maximum = MaximumConfiguredBaseRadiusMeters;
            if (EasyHunterEnabled)
            {
                maximum = Math.Max(maximum, EasyHunterMaximumRadiusMeters);
            }
            if (ScoreGapEasyHunterEnabled)
            {
                maximum = Math.Max(maximum, ScoreGapEasyHunterMaximumRadiusMeters);
            }
            return maximum;
        }
    }

    public float GetCaptureRadius(PlayerId evader, TimeSpan hunterTenure)
        => GetCaptureRadius(new CaptureRadiusContext(
            evader,
            hunterTenure,
            TimeSpan.Zero,
            TimeSpan.Zero));

    public float GetCaptureRadius(CaptureRadiusContext context)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(context.HunterTenure, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfLessThan(context.HunterTotalActiveEscape, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfLessThan(context.EvaderTotalActiveEscape, TimeSpan.Zero);

        var minimum = PlayerCaptureRadii
            .Where(value => value.PlayerId == context.Evader)
            .Select(value => value.CaptureRadiusMeters)
            .DefaultIfEmpty(CaptureRadiusMeters)
            .Single();
        var effective = minimum;
        if (EasyHunterEnabled)
        {
            var tenureProgress = Math.Clamp(
                context.HunterTenure.TotalSeconds / EasyHunterRampDuration.TotalSeconds,
                0d,
                1d);
            effective = Math.Max(
                effective,
                (float)(minimum + ((EasyHunterMaximumRadiusMeters - minimum) * tenureProgress)));
        }

        if (ScoreGapEasyHunterEnabled)
        {
            var scoreGap = context.EvaderTotalActiveEscape - context.HunterTotalActiveEscape;
            var scoreGapProgress = Math.Clamp(
                scoreGap.TotalSeconds / ScoreGapEasyHunterFullAssistGap.TotalSeconds,
                0d,
                1d);
            effective = Math.Max(
                effective,
                (float)(minimum + ((ScoreGapEasyHunterMaximumRadiusMeters - minimum) * scoreGapProgress)));
        }

        return effective;
    }

    public void Validate()
    {
        if (!Enum.IsDefined(GameMode))
        {
            throw new ArgumentOutOfRangeException(nameof(GameMode));
        }

        if (!float.IsFinite(CaptureRadiusMeters) || CaptureRadiusMeters is < 0.1f or > 25f)
        {
            throw new ArgumentOutOfRangeException(nameof(CaptureRadiusMeters));
        }

        ArgumentNullException.ThrowIfNull(PlayerCaptureRadii);
        if (PlayerCaptureRadii.Count > 8 ||
            PlayerCaptureRadii.Any(value =>
                !float.IsFinite(value.CaptureRadiusMeters) ||
                value.CaptureRadiusMeters is < 0.1f or > 25f) ||
            PlayerCaptureRadii.Select(value => value.PlayerId).Distinct().Count() != PlayerCaptureRadii.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(PlayerCaptureRadii));
        }

        var maximumConfiguredBaseRadius = MaximumConfiguredBaseRadiusMeters;
        if (!float.IsFinite(EasyHunterMaximumRadiusMeters) ||
            EasyHunterMaximumRadiusMeters is < 0.1f or > 25f ||
            EasyHunterRampDuration < TimeSpan.FromSeconds(1) ||
            EasyHunterRampDuration > TimeSpan.FromHours(1) ||
            EasyHunterEnabled && EasyHunterMaximumRadiusMeters < maximumConfiguredBaseRadius)
        {
            throw new ArgumentOutOfRangeException(nameof(EasyHunterMaximumRadiusMeters));
        }

        if (!float.IsFinite(ScoreGapEasyHunterMaximumRadiusMeters) ||
            ScoreGapEasyHunterMaximumRadiusMeters is < 0.1f or > 25f ||
            ScoreGapEasyHunterFullAssistGap < TimeSpan.FromSeconds(1) ||
            ScoreGapEasyHunterFullAssistGap > TimeSpan.FromHours(1) ||
            ScoreGapEasyHunterEnabled &&
            ScoreGapEasyHunterMaximumRadiusMeters < maximumConfiguredBaseRadius)
        {
            throw new ArgumentOutOfRangeException(nameof(ScoreGapEasyHunterMaximumRadiusMeters));
        }

        if (!float.IsFinite(RearmDistanceMeters) ||
            RearmDistanceMeters <= MaximumEffectiveCaptureRadiusMeters || RearmDistanceMeters > 100f)
        {
            throw new ArgumentOutOfRangeException(nameof(RearmDistanceMeters), "Rearm distance must exceed capture radius.");
        }

        if (RecaptureProtection < TimeSpan.Zero || RecaptureProtection > TimeSpan.FromMinutes(1))
        {
            throw new ArgumentOutOfRangeException(nameof(RecaptureProtection));
        }

        if (InitialCountdown < TimeSpan.Zero || InitialCountdown > TimeSpan.FromMinutes(1))
        {
            throw new ArgumentOutOfRangeException(nameof(InitialCountdown));
        }
        if (MatchDuration is { } duration &&
            (duration < TimeSpan.FromSeconds(1) || duration > TimeSpan.FromDays(1)))
        {
            throw new ArgumentOutOfRangeException(nameof(MatchDuration));
        }

        if (InfectionRotationCount is < 1 or > 3)
        {
            throw new ArgumentOutOfRangeException(nameof(InfectionRotationCount));
        }
        if (GameMode == ChaseAndTagGameMode.Infection && MatchDuration is null)
        {
            throw new ArgumentException("Infection rounds require a finite duration.", nameof(MatchDuration));
        }

        if (MaximumPlayers is < 2 or > 8)
        {
            throw new ArgumentOutOfRangeException(nameof(MaximumPlayers), "The tested rules support two to eight players.");
        }
    }

    public void ValidateParticipantOverrides(IEnumerable<PlayerId> participants)
    {
        ArgumentNullException.ThrowIfNull(participants);
        var participantSet = participants.ToHashSet();
        if (PlayerCaptureRadii.Any(value => !participantSet.Contains(value.PlayerId)))
        {
            throw new InvalidOperationException("Every player-specific capture radius must target a participant in the lobby.");
        }
    }

    private float MaximumConfiguredBaseRadiusMeters => Math.Max(
        CaptureRadiusMeters,
        PlayerCaptureRadii.Count == 0
            ? CaptureRadiusMeters
            : PlayerCaptureRadii.Max(value => value.CaptureRadiusMeters));
}
