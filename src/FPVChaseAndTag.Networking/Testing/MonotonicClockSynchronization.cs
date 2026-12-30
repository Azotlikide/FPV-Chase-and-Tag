namespace FPVChaseAndTag.Networking.Testing;

public readonly record struct ClockSynchronizationSample(
    long RoundTripMicroseconds,
    long OffsetMicroseconds);

public static class MonotonicClockSynchronization
{
    public static ClockSynchronizationSample EstimateSample(
        long localSendMicroseconds,
        long remoteReceiveMicroseconds,
        long remoteSendMicroseconds,
        long localReceiveMicroseconds)
    {
        if (remoteSendMicroseconds < remoteReceiveMicroseconds ||
            localReceiveMicroseconds < localSendMicroseconds)
        {
            throw new ArgumentOutOfRangeException(nameof(localReceiveMicroseconds));
        }

        var roundTrip = checked(
            (localReceiveMicroseconds - localSendMicroseconds) -
            (remoteSendMicroseconds - remoteReceiveMicroseconds));
        var offset = checked(
            ((remoteReceiveMicroseconds - localSendMicroseconds) +
             (remoteSendMicroseconds - localReceiveMicroseconds)) / 2);
        if (roundTrip is < 0 or > 5_000_000)
        {
            throw new ArgumentOutOfRangeException(nameof(localReceiveMicroseconds));
        }
        return new ClockSynchronizationSample(roundTrip, offset);
    }

    public static ClockSynchronizationSample SelectBest(IReadOnlyCollection<ClockSynchronizationSample> samples)
    {
        ArgumentNullException.ThrowIfNull(samples);
        if (samples.Count is < 1 or > 32)
        {
            throw new ArgumentOutOfRangeException(nameof(samples));
        }
        return samples.OrderBy(sample => sample.RoundTripMicroseconds).First();
    }
}
