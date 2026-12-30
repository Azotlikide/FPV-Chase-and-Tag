using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FPVChaseAndTag.Core.Gameplay;
using FPVChaseAndTag.Networking.Protocol;
using FPVChaseAndTag.Networking.Replication;
using FPVChaseAndTag.Networking.Security;
using FPVChaseAndTag.Networking.Telemetry;
using FPVChaseAndTag.Networking.Testing;
using FPVChaseAndTag.Networking.Timing;
using FPVChaseAndTag.Networking.Transport;
using Valve.Sockets;

partial class Program
{
    static TelemetryMessage NewTelemetry(ulong sequence, long timestamp) => new(
        TestData.SessionId,
        "CLIENT",
        sequence,
        timestamp,
        1,
        2,
        3,
        true,
        "SIMULATION / DEMO MAP",
        1,
        1,
        PositionBoundary.None);

    static AuthoritativeState NewState(ulong version) => new(
        "MATCH",
        version,
        MatchPhase.Running,
        "HOST",
        0,
        100,
        null,
        "MAP",
        [
            new("HOST", "Host", PlayerRole.Hunter, 0, 0, 100, 0, 0),
            new("CLIENT", "Client", PlayerRole.Evader, 100, 0, 0, 0, 0),
        ],
        null);

    static DirectInvitation Parse(string encoded)
    {
        Assert.True(DirectInvitation.TryParse(encoded, DateTimeOffset.UtcNow, out var invitation, out var error), error);
        return invitation!;
    }

    static string ReplaceQueryValue(string encoded, string key, string value)
    {
        var uri = new Uri(encoded);
        var pairs = uri.Query.TrimStart('?').Split('&').Select(part => part.Split('=', 2)).ToArray();
        var query = string.Join('&', pairs.Select(pair => pair[0] == key
            ? $"{pair[0]}={Uri.EscapeDataString(value)}"
            : string.Join('=', pair)));
        return $"{uri.Scheme}://{uri.Host}?{query}";
    }

    private static class TestData
    {
        public const string SessionId = "0123456789abcdef0123456789abcdef";
    }

    private static class Assert
    {
        public static void True(bool condition, string? message = null)
        {
            if (!condition)
            {
                throw new InvalidOperationException(message ?? "Expected true.");
            }
        }

        public static void False(bool condition, string? message = null) => True(!condition, message ?? "Expected false.");

        public static void Equal<T>(T expected, T actual)
        {
            if (!EqualityComparer<T>.Default.Equals(expected, actual))
            {
                throw new InvalidOperationException($"Expected '{expected}', got '{actual}'.");
            }
        }

        public static void NotEqual<T>(T first, T second)
        {
            if (EqualityComparer<T>.Default.Equals(first, second))
            {
                throw new InvalidOperationException($"Expected values to differ, both were '{first}'.");
            }
        }

        public static void Throws<TException>(Action action)
            where TException : Exception
        {
            try
            {
                action();
            }
            catch (TException)
            {
                return;
            }

            throw new InvalidOperationException($"Expected {typeof(TException).Name}.");
        }
    }
}
