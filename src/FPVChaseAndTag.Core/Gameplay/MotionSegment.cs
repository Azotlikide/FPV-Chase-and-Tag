using System.Numerics;

namespace FPVChaseAndTag.Core.Gameplay;

public readonly record struct MotionSegment(
    long StartTimestamp,
    long EndTimestamp,
    Vector3 StartPositionMeters,
    Vector3 EndPositionMeters,
    long TimingUncertaintyMicroseconds = 0)
{
    public void Validate()
    {
        if (StartTimestamp < 0 || EndTimestamp <= StartTimestamp)
        {
            throw new ArgumentOutOfRangeException(nameof(EndTimestamp), "A motion segment must have positive duration.");
        }

        if (!IsFinite(StartPositionMeters) || !IsFinite(EndPositionMeters))
        {
            throw new ArgumentException("Motion segment positions must be finite.");
        }
        if (TimingUncertaintyMicroseconds < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(TimingUncertaintyMicroseconds));
        }
    }

    public Vector3 Interpolate(long timestamp)
    {
        if (timestamp < StartTimestamp || timestamp > EndTimestamp)
        {
            throw new ArgumentOutOfRangeException(nameof(timestamp));
        }

        var fraction = (double)(((decimal)timestamp - StartTimestamp) / ((decimal)EndTimestamp - StartTimestamp));
        return Vector3.Lerp(StartPositionMeters, EndPositionMeters, (float)fraction);
    }

    private static bool IsFinite(Vector3 value) =>
        float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);
}
