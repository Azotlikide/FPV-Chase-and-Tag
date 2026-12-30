namespace FPVChaseAndTag.Networking.Timing;

public readonly record struct ClockSyncSample(long RoundTripMicroseconds, long HostMinusClientMicroseconds);

public sealed class ClockSyncEstimator
{
    public const int MaximumSamples = 16;
    public const long MaximumRoundTripMicroseconds = 5_000_000;
    public const long MaximumMappingShiftPerSampleMicroseconds = 20_000;
    public const int MaximumAssumedClockDriftPartsPerMillion = 100;
    private readonly Queue<ClockSyncSample> _samples = [];
    private long _latestHostSampleTimestampMicroseconds = -1;

    public int SampleCount => _samples.Count;

    public long EstimatedHostMinusClientMicroseconds => _samples.Count == 0
        ? throw new InvalidOperationException("No accepted clock sample is available.")
        : MedianOffset(_samples);

    public long BestRoundTripMicroseconds =>
        _samples.Count == 0
            ? throw new InvalidOperationException("No accepted clock sample is available.")
            : _samples.Min(sample => sample.RoundTripMicroseconds);

    public long LatestRoundTripMicroseconds =>
        _samples.Count == 0
            ? throw new InvalidOperationException("No accepted clock sample is available.")
            : _samples.Last().RoundTripMicroseconds;

    public long LatestHostSampleTimestampMicroseconds =>
        _latestHostSampleTimestampMicroseconds < 0
            ? throw new InvalidOperationException("No accepted clock sample is available.")
            : _latestHostSampleTimestampMicroseconds;

    /// <summary>
    /// Conservative error around the current median mapping. The latest
    /// four-timestamp sample bounds path asymmetry by one half RTT; the
    /// distance from that sample's midpoint to the retained median is added.
    /// </summary>
    public long LatestOffsetUncertaintyMicroseconds
    {
        get
        {
            if (_samples.Count == 0)
            {
                throw new InvalidOperationException("No accepted clock sample is available.");
            }
            var latest = _samples.Last();
            var halfRoundTrip = (latest.RoundTripMicroseconds + 1) / 2;
            return SaturatingAdd(
                halfRoundTrip,
                AbsoluteDifferenceAsLong(
                    latest.HostMinusClientMicroseconds,
                    EstimatedHostMinusClientMicroseconds));
        }
    }

    public bool TryAddSample(
        long clientSendMicroseconds,
        long hostReceiveMicroseconds,
        long hostSendMicroseconds,
        long clientReceiveMicroseconds,
        out ClockSyncSample sample)
    {
        sample = default;
        if (clientSendMicroseconds < 0 || hostReceiveMicroseconds < 0 || hostSendMicroseconds < hostReceiveMicroseconds ||
            clientReceiveMicroseconds < clientSendMicroseconds)
        {
            return false;
        }

        long roundTrip;
        long offset;
        try
        {
            checked
            {
                roundTrip = (clientReceiveMicroseconds - clientSendMicroseconds) -
                    (hostSendMicroseconds - hostReceiveMicroseconds);
                offset = ((hostReceiveMicroseconds - clientSendMicroseconds) +
                    (hostSendMicroseconds - clientReceiveMicroseconds)) / 2;
            }
        }
        catch (OverflowException)
        {
            return false;
        }

        if (roundTrip is < 0 or > MaximumRoundTripMicroseconds)
        {
            return false;
        }

        if (_samples.Count >= 4 && roundTrip > BestRoundTripMicroseconds + 250_000)
        {
            return false;
        }

        sample = new(roundTrip, offset);
        if (_samples.Count >= 4 &&
            AbsoluteDifference(offset, EstimatedHostMinusClientMicroseconds) >
                MaximumMappingShiftPerSampleMicroseconds)
        {
            sample = default;
            return false;
        }

        var candidateSamples = _samples.Append(sample).ToList();
        if (candidateSamples.Count > MaximumSamples)
        {
            candidateSamples.RemoveAt(0);
        }

        // Both clocks are monotonic and therefore cannot legitimately jump.
        // Bound each accepted refresh's effect on the mapping so a low-RTT but
        // asymmetric or hostile sample cannot abruptly rewrite the trajectory
        // timeline. Slow oscillator drift can still converge over subsequent
        // refreshes.
        if (_samples.Count >= 4 &&
            AbsoluteDifference(MedianOffset(candidateSamples), EstimatedHostMinusClientMicroseconds) >
                MaximumMappingShiftPerSampleMicroseconds)
        {
            sample = default;
            return false;
        }

        _samples.Enqueue(sample);
        while (_samples.Count > MaximumSamples)
        {
            _samples.Dequeue();
        }
        _latestHostSampleTimestampMicroseconds = Math.Max(
            _latestHostSampleTimestampMicroseconds,
            hostSendMicroseconds);

        return true;
    }

    public long ToHostMicroseconds(long clientMicroseconds) =>
        checked(clientMicroseconds + EstimatedHostMinusClientMicroseconds);

    public bool TryToHostMicroseconds(long clientMicroseconds, out long hostMicroseconds)
    {
        hostMicroseconds = 0;
        if (clientMicroseconds < 0 || _samples.Count == 0)
        {
            return false;
        }

        try
        {
            hostMicroseconds = checked(clientMicroseconds + MedianOffset(_samples));
        }
        catch (OverflowException)
        {
            hostMicroseconds = 0;
            return false;
        }

        if (hostMicroseconds < 0)
        {
            hostMicroseconds = 0;
            return false;
        }
        return true;
    }

    public bool IsFreshAtHostTime(long hostNowMicroseconds, long maximumAgeMicroseconds)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(hostNowMicroseconds);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumAgeMicroseconds);
        return _latestHostSampleTimestampMicroseconds >= 0 &&
            hostNowMicroseconds >= _latestHostSampleTimestampMicroseconds &&
            hostNowMicroseconds - _latestHostSampleTimestampMicroseconds <= maximumAgeMicroseconds;
    }

    public long OffsetUncertaintyAtHostTime(long hostNowMicroseconds)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(hostNowMicroseconds);
        var age = hostNowMicroseconds >= LatestHostSampleTimestampMicroseconds
            ? hostNowMicroseconds - LatestHostSampleTimestampMicroseconds
            : 0;
        var drift = age > long.MaxValue / MaximumAssumedClockDriftPartsPerMillion
            ? long.MaxValue
            : age * MaximumAssumedClockDriftPartsPerMillion / 1_000_000;
        return SaturatingAdd(LatestOffsetUncertaintyMicroseconds, drift);
    }

    private static long MedianOffset(IEnumerable<ClockSyncSample> samples)
    {
        var ordered = samples.Select(sample => sample.HostMinusClientMicroseconds).Order().ToArray();
        var middle = ordered.Length / 2;
        if (ordered.Length % 2 != 0)
        {
            return ordered[middle];
        }

        return (long)Math.Round(
            ((decimal)ordered[middle - 1] + ordered[middle]) / 2,
            MidpointRounding.ToEven);
    }

    private static ulong AbsoluteDifference(long left, long right) => left >= right
        ? (ulong)left - (ulong)right
        : (ulong)right - (ulong)left;

    private static long AbsoluteDifferenceAsLong(long left, long right)
    {
        var difference = AbsoluteDifference(left, right);
        return difference > long.MaxValue ? long.MaxValue : (long)difference;
    }

    private static long SaturatingAdd(long left, long right) =>
        left > long.MaxValue - right ? long.MaxValue : left + right;
}
