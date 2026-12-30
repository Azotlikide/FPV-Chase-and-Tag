using System.Buffers.Binary;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using FPVChaseAndTag.Networking.Security;
using Valve.Sockets;

namespace FPVChaseAndTag.Networking.Transport;

/// <summary>
/// Plain TCP restricted to the local machine. This is a protocol test harness, not a player transport.
/// </summary>
public sealed class TcpLoopbackTestHost : IDisposable
{
    private readonly CancellationTokenSource _shutdown = new();
    private readonly BoundedInbox<ReceivedPacket> _inbox = new(256);
    private readonly SemaphoreSlim _sendLock = new(1, 1);
    private readonly TcpListener _listener;
    private TcpClient? _client;
    private NetworkStream? _stream;
    private bool _disposed;

    private TcpLoopbackTestHost(TcpListener listener, DirectInvitation invitation)
    {
        _listener = listener;
        Invitation = invitation;
        _ = AcceptAsync();
    }

    public DirectInvitation Invitation { get; }

    public bool Connected { get; private set; }

    public string? FailureCode { get; private set; }

    public long NowMicroseconds
    {
        get
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return LoopbackFrameTransport.MonotonicMicroseconds();
        }
    }

    public static TcpLoopbackTestHost Create(TimeSpan invitationLifetime)
    {
        if (invitationLifetime <= TimeSpan.Zero || invitationLifetime > TimeSpan.FromHours(24))
        {
            throw new ArgumentOutOfRangeException(nameof(invitationLifetime));
        }

        var listener = new TcpListener(IPAddress.IPv6Loopback, 0);
        listener.Start(1);
        try
        {
            var port = checked((ushort)((IPEndPoint)listener.LocalEndpoint).Port);
            var now = DateTimeOffset.UtcNow;
            using var authority = NetworkingCertificateAuthority.Create(now, invitationLifetime + TimeSpan.FromMinutes(1));
            var binding = RandomNumberGenerator.GetBytes(32);
            var identity = Convert.ToHexString(SHA256.HashData(binding))[..20].ToLowerInvariant();
            const string clientIdentity = "str:loopback-test-client";
            var clientCertificate = authority.Issue(clientIdentity, now, invitationLifetime);
            var invitation = DirectInvitation.Create(
                IPAddress.IPv6Loopback,
                port,
                $"str:{identity}",
                clientIdentity,
                authority.RootCertificate,
                clientCertificate,
                now + invitationLifetime);
            CryptographicOperations.ZeroMemory(binding);
            return new(listener, invitation);
        }
        catch
        {
            listener.Stop();
            throw;
        }
    }

    public void Poll() => ObjectDisposedException.ThrowIf(_disposed, this);

    public bool TryReceive(out ReceivedPacket packet) => LoopbackFrameTransport.TryReceive(_inbox, out packet);

    public bool TrySend(ReadOnlySpan<byte> data, bool reliable)
    {
        _ = reliable;
        return LoopbackFrameTransport.Send(_stream, _sendLock, data, Connected, _shutdown.Token);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Connected = false;
        _shutdown.Cancel();
        _stream?.Dispose();
        _client?.Dispose();
        _listener.Stop();
        _sendLock.Dispose();
        _shutdown.Dispose();
        Invitation.Dispose();
    }

    private async Task AcceptAsync()
    {
        try
        {
            _client = await _listener.AcceptTcpClientAsync(_shutdown.Token).ConfigureAwait(false);
            _client.NoDelay = true;
            _stream = _client.GetStream();
            Connected = true;
            await LoopbackFrameTransport.Read(_stream, _inbox, _shutdown.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (_shutdown.IsCancellationRequested)
        {
        }
        catch (Exception exception) when (exception is IOException or SocketException or ObjectDisposedException)
        {
            FailureCode = LoopbackFrameTransport.Sanitize(exception);
        }
        finally
        {
            Connected = false;
        }
    }
}

/// <summary>
/// Client half of the loopback-only protocol test harness.
/// </summary>
public sealed class TcpLoopbackTestClient : IDisposable
{
    private readonly CancellationTokenSource _shutdown = new();
    private readonly BoundedInbox<ReceivedPacket> _inbox = new(256);
    private readonly SemaphoreSlim _sendLock = new(1, 1);
    private readonly TcpClient _client;
    private readonly NetworkStream _stream;
    private bool _disposed;

    private TcpLoopbackTestClient(TcpClient client)
    {
        _client = client;
        _stream = client.GetStream();
        Connected = true;
        _ = ReadAsync();
    }

    public bool Connected { get; private set; }

    public string? FailureCode { get; private set; }

    public long NowMicroseconds
    {
        get
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return LoopbackFrameTransport.MonotonicMicroseconds();
        }
    }

    public static TcpLoopbackTestClient Connect(DirectInvitation invitation)
    {
        ArgumentNullException.ThrowIfNull(invitation);
        if (invitation.IsExpired(DateTimeOffset.UtcNow))
        {
            throw new InvalidOperationException("Invitation has expired.");
        }

        if (!invitation.Host.Equals(IPAddress.IPv6Loopback) && !invitation.Host.Equals(IPAddress.Loopback))
        {
            throw new InvalidOperationException("The test transport accepts loopback invitations only.");
        }

        var client = new TcpClient(invitation.Host.AddressFamily) { NoDelay = true };
        try
        {
            client.ConnectAsync(new IPEndPoint(invitation.Host, invitation.Port)).GetAwaiter().GetResult();
            return new(client);
        }
        catch
        {
            client.Dispose();
            throw;
        }
    }

    public void Poll() => ObjectDisposedException.ThrowIf(_disposed, this);

    public bool TryReceive(out ReceivedPacket packet) => LoopbackFrameTransport.TryReceive(_inbox, out packet);

    public bool TrySend(ReadOnlySpan<byte> data, bool reliable)
    {
        _ = reliable;
        return LoopbackFrameTransport.Send(_stream, _sendLock, data, Connected, _shutdown.Token);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Connected = false;
        _shutdown.Cancel();
        _stream.Dispose();
        _client.Dispose();
        _sendLock.Dispose();
        _shutdown.Dispose();
    }

    private async Task ReadAsync()
    {
        try
        {
            await LoopbackFrameTransport.Read(_stream, _inbox, _shutdown.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (_shutdown.IsCancellationRequested)
        {
        }
        catch (Exception exception) when (exception is IOException or SocketException or ObjectDisposedException)
        {
            FailureCode = LoopbackFrameTransport.Sanitize(exception);
        }
        finally
        {
            Connected = false;
        }
    }
}

file static class LoopbackFrameTransport
{
    private const int MaximumFrameLength =
        Protocol.ProtocolCodec.HeaderLength + Protocol.ProtocolCodec.MaximumControlPayloadBytes;

    public static bool TryReceive(BoundedInbox<ReceivedPacket> inbox, out ReceivedPacket packet)
    {
        if (inbox.TryDequeue(out var item))
        {
            packet = item;
            return true;
        }

        packet = default;
        return false;
    }

    public static bool Send(
        Stream? stream,
        SemaphoreSlim sendLock,
        ReadOnlySpan<byte> data,
        bool connected,
        CancellationToken cancellationToken)
    {
        if (!connected || stream is null || data.IsEmpty || data.Length > MaximumFrameLength)
        {
            return false;
        }

        var frame = new byte[4 + data.Length];
        BinaryPrimitives.WriteInt32BigEndian(frame, data.Length);
        data.CopyTo(frame.AsSpan(4));
        try
        {
            sendLock.Wait(cancellationToken);
            try
            {
                stream.WriteAsync(frame, cancellationToken).AsTask().GetAwaiter().GetResult();
            }
            finally
            {
                sendLock.Release();
            }

            return true;
        }
        catch (Exception exception) when (exception is OperationCanceledException or IOException)
        {
            return false;
        }
    }

    public static async Task Read(
        Stream stream,
        BoundedInbox<ReceivedPacket> inbox,
        CancellationToken cancellationToken)
    {
        var lengthBuffer = new byte[4];
        while (!cancellationToken.IsCancellationRequested)
        {
            if (!await ReadExactly(stream, lengthBuffer, cancellationToken).ConfigureAwait(false))
            {
                return;
            }

            var length = BinaryPrimitives.ReadInt32BigEndian(lengthBuffer);
            if (length is <= 0 or > MaximumFrameLength)
            {
                return;
            }

            var data = new byte[length];
            if (!await ReadExactly(stream, data, cancellationToken).ConfigureAwait(false) ||
                !inbox.TryEnqueue(new(data, MonotonicMicroseconds())))
            {
                return;
            }
        }
    }

    public static long MonotonicMicroseconds() =>
        (long)Math.Round(Stopwatch.GetTimestamp() * 1_000_000d / Stopwatch.Frequency, MidpointRounding.ToEven);

    public static string Sanitize(Exception exception) => exception switch
    {
        SocketException => "socket-connection-failed",
        ObjectDisposedException => "transport-closed",
        _ => "transport-io-failed",
    };

    private static async Task<bool> ReadExactly(
        Stream stream,
        Memory<byte> destination,
        CancellationToken cancellationToken)
    {
        var read = 0;
        while (read < destination.Length)
        {
            var count = await stream.ReadAsync(destination[read..], cancellationToken).ConfigureAwait(false);
            if (count == 0)
            {
                return false;
            }

            read += count;
        }

        return true;
    }
}
