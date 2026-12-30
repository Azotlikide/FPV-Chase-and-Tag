using System.Numerics;
using System.Text;
using FPVChaseAndTag.Integration;
using FPVChaseAndTag.Networking.Protocol;
using FPVChaseAndTag.Networking.Security;
using FPVChaseAndTag.Networking.Transport;
using FPVChaseAndTag.Signaling;
using FPVChaseAndTag.Telemetry;

var tests = new (string Name, Action Run)[]
{
    ("telemetry codec survives deterministic hostile inputs", TelemetryCodecSurvivesHostileInputs),
    ("protocol codec survives deterministic hostile inputs", ProtocolCodecSurvivesHostileInputs),
    ("invitation parsers remain non-throwing for hostile inputs", InvitationParsersRemainNonThrowing),
    ("bounded inbox preserves capacity during deterministic chaos", BoundedInboxPreservesCapacity),
    ("signaling registry survives bounded in-process soak", SignalingRegistrySurvivesBoundedSoak),
};

var failures = 0;
foreach (var test in tests)
{
    try
    {
        test.Run();
        Console.WriteLine($"PASS {test.Name}");
    }
    catch (Exception exception)
    {
        failures++;
        Console.Error.WriteLine($"FAIL {test.Name}: {exception.Message}");
    }
}

Console.WriteLine($"{tests.Length - failures}/{tests.Length} deterministic adversarial tests passed.");
return failures == 0 ? 0 : 1;

static void TelemetryCodecSurvivesHostileInputs()
{
    var random = new DeterministicRandom(0x54454C454D455452UL);
    for (var index = 0; index < QaBounds.HostileCaseCount; index++)
    {
        var bytes = new byte[random.NextInt(513)];
        random.Fill(bytes);
        var accepted = TelemetryFrameCodec.TryDecode(bytes, out var decoded, out var error);
        if (!accepted)
        {
            Assert.NotEqual(TelemetryDecodeError.None, error);
            Assert.True(decoded is null);
            continue;
        }

        Assert.True(decoded is not null);
        Assert.Equal(TelemetryDecodeError.None, error);
        var canonical = TelemetryFrameCodec.Encode(decoded!);
        Assert.True(TelemetryFrameCodec.TryDecode(canonical, out var second, out var secondError), secondError.ToString());
        Assert.Equal(decoded, second);
    }

    for (var index = 0; index < QaBounds.ValidPropertyCaseCount; index++)
    {
        var mapLength = 1 + random.NextInt(TelemetryFrameCodec.MaximumMapIdBytes);
        var map = RandomAscii(random, mapLength);
        var expected = new TelemetryFrame(
            TelemetryFrameCodec.CurrentProtocolVersion,
            random.NextUInt32(),
            TelemetryState.PositionValid | TelemetryState.VelocityValid |
                TelemetryState.MapKnown | TelemetryState.InFlightWorld,
            random.NextUInt32() | 1u,
            random.NextUInt32() | 1u,
            random.NextUInt64(),
            new Vector3(
                random.NextFloat(-9_000_000, 9_000_000),
                random.NextFloat(-9_000_000, 9_000_000),
                random.NextFloat(-9_000_000, 9_000_000)),
            new Vector3(
                random.NextFloat(-900_000, 900_000),
                random.NextFloat(-900_000, 900_000),
                random.NextFloat(-900_000, 900_000)),
            map);
        var encoded = TelemetryFrameCodec.Encode(expected);
        Assert.True(TelemetryFrameCodec.TryDecode(encoded, out var actual, out var error), error.ToString());
        Assert.Equal(expected, actual);
    }

    var mutationBase = TelemetryFrameCodec.Encode(new TelemetryFrame(
        TelemetryFrameCodec.CurrentProtocolVersion,
        7,
        TelemetryState.PositionValid | TelemetryState.VelocityValid |
            TelemetryState.MapKnown | TelemetryState.InFlightWorld,
        11,
        13,
        17,
        new Vector3(100, 200, 300),
        new Vector3(10, 20, 30),
        "QA-MAP"));
    for (var offset = 0; offset < mutationBase.Length; offset++)
    {
        var mutation = mutationBase.ToArray();
        mutation[offset] ^= (byte)(1 << (offset % 8));
        Assert.False(TelemetryFrameCodec.TryDecode(mutation, out _, out _), $"Mutation at byte {offset} was accepted.");
    }
}

static void ProtocolCodecSurvivesHostileInputs()
{
    var random = new DeterministicRandom(0x50524F544F434F4CUL);
    for (var index = 0; index < QaBounds.HostileCaseCount; index++)
    {
        var bytes = new byte[random.NextInt(2_049)];
        random.Fill(bytes);
        var accepted = ProtocolCodec.TryDecode(bytes, out var first, out var error);
        Assert.True(error.Length <= 64, "Protocol errors must remain bounded.");
        if (!accepted)
        {
            Assert.True(!string.IsNullOrWhiteSpace(error));
            continue;
        }

        Assert.True(Enum.IsDefined(first.MessageType));
        Assert.True(Enum.IsDefined(first.Channel));
        Assert.True(first.Message is not null);
        Assert.True(ProtocolCodec.TryDecode(bytes, out var second, out var secondError), secondError);
        Assert.Equal(first.MessageType, second.MessageType);
        Assert.Equal(first.Channel, second.Channel);
        Assert.Equal(first.Sequence, second.Sequence);
        Assert.True(object.Equals((object?)first.Message, (object?)second.Message));
    }

    var oversized = new byte[ProtocolCodec.HeaderLength + ProtocolCodec.MaximumControlPayloadBytes + 1];
    random.Fill(oversized);
    Assert.False(ProtocolCodec.TryDecode(oversized, out _, out _));

    for (var index = 0; index < QaBounds.ValidPropertyCaseCount; index++)
    {
        var code = RandomProtocolCode(random, 1 + random.NextInt(64));
        var sequence = random.NextUInt64();
        var encoded = ProtocolCodec.Encode(new ErrorMessage(code), sequence, ProtocolChannel.ReliableControl);
        Assert.True(ProtocolCodec.TryDecode(encoded, out var decoded, out var error), error);
        Assert.Equal(ProtocolMessageType.Error, decoded.MessageType);
        Assert.Equal(ProtocolChannel.ReliableControl, decoded.Channel);
        Assert.Equal(sequence, decoded.Sequence);
        Assert.True(decoded.Message is ErrorMessage decodedError && decodedError == new ErrorMessage(code));

        var mutation = encoded.ToArray();
        mutation[random.NextInt(mutation.Length)] ^= (byte)(1 << random.NextInt(8));
        _ = ProtocolCodec.TryDecode(mutation, out _, out var mutationError);
        Assert.True(mutationError.Length <= 64, "Mutation errors must remain bounded.");
    }
}

static void InvitationParsersRemainNonThrowing()
{
    var random = new DeterministicRandom(0x494E564954415449UL);
    AssertAssistedInvitationRejected([]);
    AssertAssistedInvitationRejected(new byte[AssistedInvitation.MaximumSerializedBytes + 1]);

    for (var index = 0; index < QaBounds.HostileCaseCount; index++)
    {
        var bytes = new byte[random.NextInt(2_049)];
        random.Fill(bytes);
        var accepted = AssistedInvitation.TryImport(bytes, allowInsecureLoopback: false, out var invitation, out var error);
        try
        {
            Assert.True(error.Length <= 32, "Assisted invitation errors must remain bounded.");
            Assert.Equal(accepted, invitation is not null);
            if (!accepted)
            {
                Assert.True(IsProtocolCode(error));
            }
        }
        finally
        {
            invitation?.Dispose();
        }
    }

    AssertPrivateInvitationRejected(null);
    AssertPrivateInvitationRejected(string.Empty);
    AssertPrivateInvitationRejected(new string('A', PrivateMatchInvitationCode.MaximumCodeCharacters * 2 + 1));
    const string hostileCharacters = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-_.:/?#%!=+ \r\n\0é🚁\uD800";
    for (var index = 0; index < QaBounds.HostileCaseCount; index++)
    {
        var length = random.NextInt(1_025);
        var builder = new StringBuilder(length);
        for (var character = 0; character < length; character++)
        {
            builder.Append(hostileCharacters[random.NextInt(hostileCharacters.Length)]);
        }

        var accepted = PrivateMatchInvitationCode.TryParse(
            builder.ToString(),
            allowInsecureLoopback: false,
            out var invitation,
            out var error);
        try
        {
            Assert.True(error.Length <= 32, "Private invitation errors must remain bounded.");
            Assert.Equal(accepted, invitation is not null);
            if (!accepted)
            {
                Assert.True(IsProtocolCode(error));
            }
        }
        finally
        {
            invitation?.Dispose();
        }
    }
}

static void BoundedInboxPreservesCapacity()
{
    const int capacity = 31;
    const int operations = 100_000;
    var random = new DeterministicRandom(0x424F554E44454451UL);
    var inbox = new BoundedInbox<int>(capacity);
    for (var operation = 0; operation < operations; operation++)
    {
        if (random.NextInt(100) < 68)
        {
            _ = inbox.TryEnqueue(operation, critical: random.NextInt(7) == 0);
        }
        else
        {
            _ = inbox.TryDequeue(out _);
        }

        Assert.True(inbox.Count is >= 0 and <= capacity, "Bounded inbox exceeded its capacity.");
        Assert.Equal(inbox.RejectedNonCriticalCount + inbox.RejectedCriticalCount, inbox.RejectedCount);
        Assert.True(inbox.EvictedNonCriticalCount <= operation + 1L);
    }

    var drained = 0;
    while (inbox.TryDequeue(out _))
    {
        drained++;
    }
    Assert.True(drained <= capacity);
    Assert.Equal(0, inbox.Count);
}

static void SignalingRegistrySurvivesBoundedSoak()
{
    var time = new ManualTimeProvider(new DateTimeOffset(2026, 11, 4, 12, 0, 0, TimeSpan.Zero));
    var registry = new SignalingRoomRegistry(new SignalingLimits(
        MaximumActiveRooms: 2,
        PeerQueueCapacity: 4,
        SignalsPerWindow: 256,
        RateWindow: TimeSpan.FromSeconds(10)), time);

    for (var cycle = 0; cycle < QaBounds.SignalingSoakCycles; cycle++)
    {
        var peerIds = new[] { "str:host", "str:client", "gen:0011", "gen:2233" };
        Assert.True(registry.TryCreateRoom(
            new CreateRoomRequest(peerIds, SignalingProtocol.MinimumRoomLifetimeSeconds),
            out var room,
            out var createError), createError);
        Assert.True(room is not null);
        Assert.Equal(1, registry.ActiveRoomCount);

        var connections = room!.Credentials
            .Select(credential => Connect(registry, room, credential))
            .ToArray();
        try
        {
            var source = connections[0];
            var target = connections[1];
            ulong sequence = 1;
            for (var queued = 0; queued < 4; queued++)
            {
                Assert.True(source.TryRoute(NewSignal(target.PeerId, sequence++), out var routeError), routeError);
            }

            Assert.False(source.TryRoute(NewSignal(target.PeerId, sequence), out var backpressureError));
            Assert.Equal("target-backpressure", backpressureError);
            for (var queued = 0; queued < 4; queued++)
            {
                var inbound = target.ReadAsync().AsTask().GetAwaiter().GetResult();
                Assert.Equal(source.PeerId, inbound.FromPeerId);
            }

            Assert.True(source.TryRoute(NewSignal(target.PeerId, sequence), out var retryError), retryError);
            Assert.Equal(sequence, target.ReadAsync().AsTask().GetAwaiter().GetResult().Sequence);

            target.Dispose();
            Assert.False(source.TryRoute(NewSignal(target.PeerId, sequence + 1), out var offlineError));
            Assert.Equal("target-unavailable", offlineError);
            connections[1] = Connect(registry, room, room.Credentials[1]);
            target = connections[1];
            Assert.True(source.TryRoute(NewSignal(target.PeerId, sequence + 1), out var reconnectError), reconnectError);
            Assert.Equal(sequence + 1, target.ReadAsync().AsTask().GetAwaiter().GetResult().Sequence);
        }
        finally
        {
            foreach (var connection in connections)
            {
                connection.Dispose();
            }
        }

        time.Advance(TimeSpan.FromSeconds(SignalingProtocol.MinimumRoomLifetimeSeconds + 1));
        Assert.Equal(1, registry.PruneExpired());
        Assert.Equal(0, registry.ActiveRoomCount);
    }
}

static void AssertAssistedInvitationRejected(byte[] bytes)
{
    Assert.False(AssistedInvitation.TryImport(bytes, false, out var invitation, out var error));
    invitation?.Dispose();
    Assert.True(IsProtocolCode(error));
}

static void AssertPrivateInvitationRejected(string? text)
{
    Assert.False(PrivateMatchInvitationCode.TryParse(text, false, out var invitation, out var error));
    invitation?.Dispose();
    Assert.True(IsProtocolCode(error));
}

static SignalingPeerConnection Connect(
    SignalingRoomRegistry registry,
    CreateRoomResponse room,
    PeerCredential credential)
{
    Assert.True(registry.TryConnect(
        room.RoomId,
        credential.PeerId,
        credential.AccessToken,
        out var connection,
        out var error), error);
    return connection!;
}

static OutboundSignal NewSignal(string target, ulong sequence) => new(
    SignalingProtocol.CurrentVersion,
    target,
    sequence,
    Convert.ToBase64String([(byte)(sequence & byte.MaxValue)]));

static string RandomAscii(DeterministicRandom random, int length)
{
    const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-_";
    return string.Create(length, random, static (characters, generator) =>
    {
        for (var index = 0; index < characters.Length; index++)
        {
            characters[index] = alphabet[generator.NextInt(alphabet.Length)];
        }
    });
}

static string RandomProtocolCode(DeterministicRandom random, int length)
{
    const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-_.";
    return string.Create(length, random, static (characters, generator) =>
    {
        for (var index = 0; index < characters.Length; index++)
        {
            characters[index] = alphabet[generator.NextInt(alphabet.Length)];
        }
    });
}

static bool IsProtocolCode(string value) =>
    value.Length is >= 1 and <= 32 &&
    value.All(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_' or '.');

file sealed class DeterministicRandom(ulong seed)
{
    private ulong _state = seed == 0 ? 0x9E3779B97F4A7C15UL : seed;

    public ulong NextUInt64()
    {
        var value = _state;
        value ^= value >> 12;
        value ^= value << 25;
        value ^= value >> 27;
        _state = value;
        return value * 0x2545F4914F6CDD1DUL;
    }

    public uint NextUInt32() => (uint)NextUInt64();

    public int NextInt(int exclusiveMaximum)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(exclusiveMaximum);
        return (int)(NextUInt64() % (uint)exclusiveMaximum);
    }

    public float NextFloat(float minimum, float maximum) =>
        minimum + (maximum - minimum) * ((NextUInt32() >> 8) / 16_777_216f);

    public void Fill(Span<byte> destination)
    {
        var offset = 0;
        while (offset < destination.Length)
        {
            var value = NextUInt64();
            for (var index = 0; index < sizeof(ulong) && offset < destination.Length; index++, offset++)
            {
                destination[offset] = (byte)(value >> (index * 8));
            }
        }
    }
}

file static class QaBounds
{
    public const int HostileCaseCount = 4_096;
    public const int ValidPropertyCaseCount = 512;
    public const int SignalingSoakCycles = 64;
}

file sealed class ManualTimeProvider(DateTimeOffset now) : TimeProvider
{
    private DateTimeOffset _now = now;
    private long _timestamp;

    public override DateTimeOffset GetUtcNow() => _now;

    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    public override long GetTimestamp() => _timestamp;

    public void Advance(TimeSpan duration)
    {
        _now = _now.Add(duration);
        _timestamp = checked(_timestamp + duration.Ticks);
    }
}

file static class Assert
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

    public static void NotEqual<T>(T unexpected, T actual)
    {
        if (EqualityComparer<T>.Default.Equals(unexpected, actual))
        {
            throw new InvalidOperationException($"Did not expect '{actual}'.");
        }
    }
}
