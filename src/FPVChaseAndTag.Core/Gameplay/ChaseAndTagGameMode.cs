namespace FPVChaseAndTag.Core.Gameplay;

public enum ChaseAndTagGameMode
{
    Classic = 0,
    Infection,
}

/// <summary>
/// Overrides the minimum capture radius for one evader. The rule follows the
/// participant rather than the current hunter, so a stronger evader can be
/// made consistently easier to catch without changing drone physics.
/// </summary>
public readonly record struct PlayerCaptureRadius(
    PlayerId PlayerId,
    float CaptureRadiusMeters);
