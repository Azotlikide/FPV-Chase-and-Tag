using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using FPVChaseAndTag.Networking.Security;
using Valve.Sockets;
using Address = Valve.Sockets.Address;

namespace FPVChaseAndTag.Networking.Transport;

public readonly record struct ReceivedPacket(
    byte[] Data,
    long ReceivedAtMicroseconds,
    bool Reliable = false);

public readonly record struct DirectConnectionMetrics(
    bool Connected,
    int RoundTripMilliseconds,
    float LocalQualityPercent,
    int PendingReliableBytes,
    int PendingUnreliableBytes,
    int SentUnacknowledgedReliableBytes = 0,
    long DroppedExpiringPackets = 0,
    long RejectedReliablePackets = 0);
