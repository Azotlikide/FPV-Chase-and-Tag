using System.Buffers;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using FPVChaseAndTag.Networking.Security;
using Valve.Sockets;

namespace FPVChaseAndTag.Networking.Transport;

/// <summary>
/// One authenticated GNS peer whose rendezvous messages use the optional
/// self-hosted signaling service. The service never receives game packets.
/// </summary>
public sealed partial class GnsAssistedPeer
{
    public DirectConnectionMetrics GetMetrics()
    {
        if (_connection == 0)
        {
            return new DirectConnectionMetrics(
                Connected: false,
                RoundTripMilliseconds: 0,
                LocalQualityPercent: 0,
                PendingReliableBytes: 0,
                PendingUnreliableBytes: 0,
                DroppedExpiringPackets: _inbox.RejectedNonCriticalCount + _inbox.EvictedNonCriticalCount,
                RejectedReliablePackets: _inbox.RejectedCriticalCount);
        }
        var status = default(ConnectionStatus);
        if (_sockets.GetConnectionStatus(_connection, ref status) != Result.OK)
        {
            return new DirectConnectionMetrics(
                Connected,
                0,
                0,
                0,
                0,
                DroppedExpiringPackets: _inbox.RejectedNonCriticalCount + _inbox.EvictedNonCriticalCount,
                RejectedReliablePackets: _inbox.RejectedCriticalCount);
        }
        return new DirectConnectionMetrics(
            Connected,
            status.ping,
            Math.Clamp(status.connectionQualityLocal * 100f, 0f, 100f),
            status.pendingReliable,
            status.pendingUnreliable,
            status.sentUnackedReliable,
            _inbox.RejectedNonCriticalCount + _inbox.EvictedNonCriticalCount,
            _inbox.RejectedCriticalCount);
    }

    public AssistedTrafficMetrics GetTrafficMetrics()
    {
        if (_connection == 0)
        {
            return default;
        }
        var status = default(ConnectionStatus);
        if (_sockets.GetConnectionStatus(_connection, ref status) != Result.OK)
        {
            return default;
        }
        return new AssistedTrafficMetrics(
            status.outPacketsPerSecond,
            status.outBytesPerSecond,
            status.inPacketsPerSecond,
            status.inBytesPerSecond,
            status.sentUnackedReliable);
    }

    public AssistedConnectionDiagnostics GetDiagnostics()
    {
        if (_connection == 0)
        {
            return new AssistedConnectionDiagnostics(
                false,
                ConnectionPath.Failed,
                0,
                0,
                0,
                0,
                0,
                0,
                default,
                _inbox.RejectedNonCriticalCount + _inbox.EvictedNonCriticalCount,
                _inbox.RejectedCriticalCount);
        }

        var status = default(ConnectionStatus);
        var info = default(ConnectionInfo);
        if (_sockets.GetConnectionStatus(_connection, ref status) != Result.OK ||
            !_sockets.GetConnectionInfo(_connection, ref info))
        {
            return new AssistedConnectionDiagnostics(
                Connected,
                ConnectionPath.Failed,
                0,
                0,
                0,
                0,
                0,
                0,
                default,
                _inbox.RejectedNonCriticalCount + _inbox.EvictedNonCriticalCount,
                _inbox.RejectedCriticalCount);
        }

        var path = ClassifyPath(info);
        return new AssistedConnectionDiagnostics(
            Connected,
            path,
            Math.Clamp(status.ping, 0, 120_000),
            ClampQuality(status.connectionQualityLocal),
            ClampQuality(status.connectionQualityRemote),
            Math.Clamp(status.maxJitter, 0, 120_000_000),
            Math.Max(0, status.pendingReliable),
            Math.Max(0, status.pendingUnreliable),
            new AssistedTrafficMetrics(
                Math.Max(0, status.outPacketsPerSecond),
                Math.Max(0, status.outBytesPerSecond),
                Math.Max(0, status.inPacketsPerSecond),
                Math.Max(0, status.inBytesPerSecond),
                Math.Max(0, status.sentUnackedReliable)),
            _inbox.RejectedNonCriticalCount + _inbox.EvictedNonCriticalCount,
            _inbox.RejectedCriticalCount);
    }

    private void OnDebug(DebugType type, string message)
    {
        var category = message.Contains("certificate", StringComparison.OrdinalIgnoreCase) ? "certificate" :
            message.Contains("identity", StringComparison.OrdinalIgnoreCase) ? "identity" :
            message.Contains("ice", StringComparison.OrdinalIgnoreCase) ? "ice" :
            message.Contains("route", StringComparison.OrdinalIgnoreCase) ? "route" : "other";
        NativeDiagnosticCode = $"{type.ToString().ToLowerInvariant()}-{category}";
    }

    private static float ClampQuality(float value) =>
        float.IsFinite(value) && value >= 0 ? Math.Clamp(value * 100f, 0f, 100f) : 0f;

    internal static string? ResolvePreConnectionFailure(
        bool connected,
        string? signalingFailure,
        DateTimeOffset signalingExpiresAtUtc,
        DateTimeOffset nowUtc)
    {
        if (connected)
        {
            return null;
        }
        if (!string.IsNullOrEmpty(signalingFailure))
        {
            return signalingFailure;
        }
        return nowUtc >= signalingExpiresAtUtc
            ? "room-expired"
            : null;
    }

    private static ConnectionPath ClassifyPath(ConnectionInfo info) =>
        GnsTransportCapabilities.ClassifyEstablishedPath(
            isLan: (info.flags & ConnectionFlagFast) != 0,
            isRelayed: (info.flags & ConnectionFlagRelayed) != 0,
            isLoopback: (info.flags & ConnectionFlagLoopbackBuffers) != 0 || info.address.IsLocalHost);


}
