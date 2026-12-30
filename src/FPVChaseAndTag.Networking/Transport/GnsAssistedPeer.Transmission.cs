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
    public bool TrySend(ReadOnlySpan<byte> data, bool reliable)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        if (!Connected || _connection == 0 || data.IsEmpty ||
            data.Length > Protocol.ProtocolCodec.MaximumEncodedMessageBytes)
        {
            return false;
        }
        var flags = reliable ? SendFlags.ReliableNoNagle : SendFlags.UnreliableNoDelay;
        if (_sockets.SendMessageToConnection(_connection, data, flags) != Result.OK)
        {
            return false;
        }
        return !reliable || _sockets.FlushMessagesOnConnection(_connection) == Result.OK;
    }


}
