using System.Net;
using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Text.Json;
using System.Threading.Channels;
using FPVChaseAndTag.Signaling;
using Microsoft.AspNetCore.Http;

internal sealed record SignalingFixture(
    SignalingRoomRegistry Registry,
    ManualTimeProvider Time,
    CreateRoomResponse Room,
    PeerCredential Host,
    PeerCredential Client);

internal sealed record SignalingCompatibilityVector(
    int ProtocolVersion,
    int AccessTokenBytes,
    string AccessTokenBase64Url,
    int MaximumSignalBytes,
    int MaximumEnvelopeBytes,
    ulong MaximumSafeSequence,
    string HostPeerId,
    string ClientPeerId,
    string PayloadBase64,
    string OutboundWire,
    string InboundWire,
    ulong[] InvalidSequences,
    string ValidUtf8PeerId,
    string InvalidUtf8PeerId);

internal sealed class ManualTimeProvider(DateTimeOffset now) : TimeProvider
{
    private DateTimeOffset _now = now;
    private long _timestamp;

    public override DateTimeOffset GetUtcNow() => _now;

    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    public override long GetTimestamp() => _timestamp;

    public void Advance(TimeSpan duration)
    {
        AdjustUtc(duration);
        AdvanceMonotonic(duration);
    }

    public void AdjustUtc(TimeSpan duration) => _now = _now.Add(duration);

    public void AdvanceMonotonic(TimeSpan duration) =>
        _timestamp = checked(_timestamp + duration.Ticks);
}

internal static class Assert
{
    public static void True(bool condition, string? message = null)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message ?? "Expected true.");
        }
    }

    public static void False(bool condition, string? message = null) =>
        True(!condition, message ?? "Expected false.");

    public static void Equal<T>(T expected, T actual)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
        {
            throw new InvalidOperationException($"Expected '{expected}', got '{actual}'.");
        }
    }

    public static void NotNull<T>(T? value)
    {
        if (value is null)
        {
            throw new InvalidOperationException("Expected a non-null value.");
        }
    }

    public static async Task ThrowsAsync<TException>(Func<Task> action)
        where TException : Exception
    {
        try
        {
            await action().ConfigureAwait(false);
        }
        catch (TException)
        {
            return;
        }

        throw new InvalidOperationException($"Expected {typeof(TException).Name}.");
    }
}
