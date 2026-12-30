using System.Numerics;

namespace FPVChaseAndTag.Core.Gameplay;

public enum CaptureDetectionOutcome
{
    Captured = 0,
    OutsideRadius,
    TimingAmbiguous,
}

public static class SynchronizedCaptureDetector
{
    private const double RelativeMotionEpsilon = 1e-12;

    public static bool TryDetect(
        MotionSegment first,
        MotionSegment second,
        float captureRadiusMeters,
        out CaptureDetection detection) =>
        Evaluate(first, second, captureRadiusMeters, out detection) ==
            CaptureDetectionOutcome.Captured;

    public static CaptureDetectionOutcome Evaluate(
        MotionSegment first,
        MotionSegment second,
        float captureRadiusMeters,
        out CaptureDetection detection) => Evaluate(
            first,
            second,
            captureRadiusMeters,
            captureRadiusMeters,
            out detection);

    /// <summary>
    /// Evaluates contact against a radius that changes linearly over the
    /// synchronized interval. This keeps Easy Hunter deterministic and
    /// partition-independent instead of sampling an enlarged radius only at
    /// the end of a telemetry frame.
    /// </summary>
    public static CaptureDetectionOutcome Evaluate(
        MotionSegment first,
        MotionSegment second,
        float captureRadiusAtStartMeters,
        float captureRadiusAtEndMeters,
        out CaptureDetection detection)
    {
        first.Validate();
        second.Validate();
        if (!float.IsFinite(captureRadiusAtStartMeters) || captureRadiusAtStartMeters <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(captureRadiusAtStartMeters));
        }
        if (!float.IsFinite(captureRadiusAtEndMeters) || captureRadiusAtEndMeters <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(captureRadiusAtEndMeters));
        }

        var overlapStart = Math.Max(first.StartTimestamp, second.StartTimestamp);
        var overlapEnd = Math.Min(first.EndTimestamp, second.EndTimestamp);
        if (overlapEnd <= overlapStart)
        {
            detection = default;
            return CaptureDetectionOutcome.OutsideRadius;
        }

        long combinedUncertainty;
        try
        {
            combinedUncertainty = checked(
                first.TimingUncertaintyMicroseconds + second.TimingUncertaintyMicroseconds);
        }
        catch (OverflowException)
        {
            detection = new CaptureDetection(overlapStart, 0, float.MaxValue);
            return CaptureDetectionOutcome.TimingAmbiguous;
        }

        var overlapDuration = overlapEnd - overlapStart;
        var fullFirstStart = first.Interpolate(overlapStart);
        var fullFirstEnd = first.Interpolate(overlapEnd);
        var fullSecondStart = second.Interpolate(overlapStart);
        var fullSecondEnd = second.Interpolate(overlapEnd);
        var fullRelativeStart = fullFirstStart - fullSecondStart;
        var fullRelativeDelta = (fullFirstEnd - fullSecondEnd) - fullRelativeStart;
        var fullDenominator = Vector3.Dot(fullRelativeDelta, fullRelativeDelta);
        var fullClosestFraction = fullDenominator <= RelativeMotionEpsilon
            ? 0d
            : Math.Clamp(
                -Vector3.Dot(fullRelativeStart, fullRelativeDelta) / fullDenominator,
                0d,
                1d);
        var fullClosestDistance =
            (fullRelativeStart + ((float)fullClosestFraction * fullRelativeDelta)).Length();
        var firstDurationSeconds = (first.EndTimestamp - first.StartTimestamp) / 1_000_000d;
        var secondDurationSeconds = (second.EndTimestamp - second.StartTimestamp) / 1_000_000d;
        var firstSpeed = Vector3.Distance(first.StartPositionMeters, first.EndPositionMeters) /
            firstDurationSeconds;
        var secondSpeed = Vector3.Distance(second.StartPositionMeters, second.EndPositionMeters) /
            secondDurationSeconds;
        var uncertaintyMargin = combinedUncertainty == 0
            ? 0d
            : Math.Max(firstSpeed, secondSpeed) * (combinedUncertainty / 1_000_000d);
        if (!float.IsFinite(fullClosestDistance) || !double.IsFinite(uncertaintyMargin))
        {
            detection = new CaptureDetection(overlapStart, 0, float.MaxValue);
            return CaptureDetectionOutcome.TimingAmbiguous;
        }

        // When the clock-offset envelope consumes this small grid interval,
        // contact is ambiguous only if the spatial envelope can still reach
        // the capture radius. A wide separation remains a proved miss. Marking
        // every short interval ambiguous would otherwise pause and resume the
        // match at the telemetry cadence even while pilots are far apart.
        if (combinedUncertainty >= overlapDuration)
        {
            var uncertainOffset = decimal.Round(
                (decimal)overlapDuration * (decimal)fullClosestFraction,
                0,
                MidpointRounding.ToEven);
            var uncertainTimestamp = checked(overlapStart + (long)uncertainOffset);
            detection = new CaptureDetection(
                uncertainTimestamp,
                fullClosestFraction,
                (float)Math.Min(float.MaxValue, fullClosestDistance + uncertaintyMargin));
            var shortIntervalMinimumDistance = Math.Max(0d, fullClosestDistance - uncertaintyMargin);
            var shortIntervalMaximumRadius = Math.Max(captureRadiusAtStartMeters, captureRadiusAtEndMeters);
            return shortIntervalMinimumDistance <= shortIntervalMaximumRadius
                ? CaptureDetectionOutcome.TimingAmbiguous
                : CaptureDetectionOutcome.OutsideRadius;
        }

        // The synchronized frame grid is the union of both source timelines,
        // so one continuous telemetry chord is commonly split into intervals
        // shorter than the clock uncertainty. Trimming that uncertainty from
        // both ends of every interval creates a fresh blind band at every
        // source sample and makes the result depend on frame partitioning.
        // Evaluate the complete piecewise-linear interval instead and pay the
        // uncertainty once as a participant-neutral spatial margin.
        var relativeStart = fullRelativeStart;
        var relativeDelta = fullRelativeDelta;
        var closestFraction = fullClosestFraction;
        var conservativeClosestDistance = Math.Min(
            float.MaxValue,
            fullClosestDistance + uncertaintyMargin);
        var safeRadiusStart = captureRadiusAtStartMeters - uncertaintyMargin;
        var safeRadiusEnd = captureRadiusAtEndMeters - uncertaintyMargin;
        var captureFraction = closestFraction;
        var accepted = TryFindFirstContact(
            relativeStart,
            relativeDelta,
            safeRadiusStart,
            safeRadiusEnd,
            out captureFraction);

        var offset = decimal.Round(
            (decimal)overlapDuration * (decimal)captureFraction,
            0,
            MidpointRounding.ToEven);
        var timestamp = checked(overlapStart + (long)offset);
        var fullFraction = (double)(((decimal)timestamp - overlapStart) / overlapDuration);

        var chosenDistance = accepted
            ? (relativeStart + ((float)captureFraction * relativeDelta)).Length() + uncertaintyMargin
            : conservativeClosestDistance;
        detection = new CaptureDetection(
            timestamp,
            fullFraction,
            (float)Math.Min(float.MaxValue, chosenDistance));
        if (accepted)
        {
            return CaptureDetectionOutcome.Captured;
        }

        // A failed conservative test is not necessarily proof that the two
        // trajectories stayed outside the radius. When the uncertainty band
        // still intersects the radius, continuing to score would favor the
        // participant whose clock defines the authoritative timeline. Freeze
        // the interval instead and wait for a new clean baseline.
        var minimumPossibleDistance = Math.Max(0d, fullClosestDistance - uncertaintyMargin);
        var maximumCaptureRadius = Math.Max(captureRadiusAtStartMeters, captureRadiusAtEndMeters);
        return minimumPossibleDistance <= maximumCaptureRadius
            ? CaptureDetectionOutcome.TimingAmbiguous
            : CaptureDetectionOutcome.OutsideRadius;
    }

    private static bool TryFindFirstContact(
        Vector3 relativeStart,
        Vector3 relativeDelta,
        double safeRadiusStart,
        double safeRadiusEnd,
        out double fraction)
    {
        fraction = 0;
        var radiusDelta = safeRadiusEnd - safeRadiusStart;
        var domainStart = 0d;
        var domainEnd = 1d;
        if (safeRadiusStart < 0)
        {
            if (safeRadiusEnd < 0 || radiusDelta <= 0)
            {
                return false;
            }
            domainStart = Math.Clamp(-safeRadiusStart / radiusDelta, 0d, 1d);
        }
        else if (safeRadiusEnd < 0)
        {
            if (radiusDelta >= 0)
            {
                return false;
            }
            domainEnd = Math.Clamp(-safeRadiusStart / radiusDelta, 0d, 1d);
        }

        if (domainEnd < domainStart)
        {
            return false;
        }

        var quadratic = Vector3.Dot(relativeDelta, relativeDelta) - (radiusDelta * radiusDelta);
        var linear = 2d * (Vector3.Dot(relativeStart, relativeDelta) -
            (safeRadiusStart * radiusDelta));
        var constant = Vector3.Dot(relativeStart, relativeStart) -
            (safeRadiusStart * safeRadiusStart);
        static double Evaluate(double a, double b, double c, double value) =>
            ((a * value) + b) * value + c;

        if (Evaluate(quadratic, linear, constant, domainStart) <= 0)
        {
            fraction = domainStart;
            return true;
        }

        Span<double> roots = stackalloc double[2];
        var rootCount = 0;
        if (Math.Abs(quadratic) <= RelativeMotionEpsilon)
        {
            if (Math.Abs(linear) <= RelativeMotionEpsilon)
            {
                return false;
            }
            roots[rootCount++] = -constant / linear;
        }
        else
        {
            var discriminant = (linear * linear) - (4d * quadratic * constant);
            if (discriminant < 0)
            {
                return false;
            }
            var squareRoot = Math.Sqrt(discriminant);
            roots[rootCount++] = (-linear - squareRoot) / (2d * quadratic);
            roots[rootCount++] = (-linear + squareRoot) / (2d * quadratic);
        }

        if (rootCount == 2 && roots[1] < roots[0])
        {
            (roots[0], roots[1]) = (roots[1], roots[0]);
        }
        for (var index = 0; index < rootCount; index++)
        {
            var root = roots[index];
            if (double.IsFinite(root) && root >= domainStart && root <= domainEnd)
            {
                fraction = Math.Clamp(root, domainStart, domainEnd);
                return true;
            }
        }
        return false;
    }
}
