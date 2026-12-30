namespace FPVChaseAndTag.Core.Gameplay;

public enum CaptureDecisionReason
{
    Accepted = 0,
    OutsideRadius,
    RecaptureProtection,
    TimingAmbiguous,
}

/// <summary>
/// Structured, identifier-minimal evidence for an evaluated capture segment.
/// It intentionally contains no display names, map paths or network addresses.
/// </summary>
public readonly record struct CaptureDecision(
    PlayerId Hunter,
    PlayerId Evader,
    long SegmentStartTimestamp,
    long SegmentEndTimestamp,
    TimeSpan SegmentDuration,
    float? ClosestDistanceMeters,
    float CaptureRadiusMeters,
    CaptureDecisionReason Reason);

public interface ICaptureDecisionSink
{
    void Record(CaptureDecision decision);
}
