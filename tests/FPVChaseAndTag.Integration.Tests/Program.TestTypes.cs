using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FPVChaseAndTag.Core.Gameplay;
using FPVChaseAndTag.Integration;
using FPVChaseAndTag.Networking.Protocol;
using FPVChaseAndTag.Networking.Security;
using FPVChaseAndTag.Networking.Timing;
using FPVChaseAndTag.Networking.Transport;
using FPVChaseAndTag.Telemetry;
using Valve.Sockets;

sealed class FixedInitialHunterSelector(string selected) : IInitialHunterSelector
{
    public int CallCount { get; private set; }

    public IReadOnlyList<string> LastCandidates { get; private set; } = [];

    public string SelectInitialHunter(IReadOnlyList<string> participantIds)
    {
        CallCount++;
        LastCandidates = participantIds.ToArray();
        return selected;
    }
}
