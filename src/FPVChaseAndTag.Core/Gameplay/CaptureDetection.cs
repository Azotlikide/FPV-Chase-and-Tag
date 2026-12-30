namespace FPVChaseAndTag.Core.Gameplay;

public readonly record struct CaptureDetection(
    long ClosestTimestamp,
    double ClosestFraction,
    float DistanceMeters);
