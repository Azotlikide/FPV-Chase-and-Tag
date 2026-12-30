using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Numerics;
using System.Reflection;
using System.Runtime.InteropServices;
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
    static void InboxRejectsFlooding()
    {
        var inbox = new BoundedInbox<int>(2);
        Assert.True(inbox.TryEnqueue(1));
        Assert.True(inbox.TryEnqueue(2));
        Assert.False(inbox.TryEnqueue(3));
        Assert.Equal(2, inbox.Count);
        Assert.Equal(1L, inbox.RejectedCount);
        Assert.Equal(1L, inbox.RejectedNonCriticalCount);
        Assert.Equal(0L, inbox.RejectedCriticalCount);
        Assert.Equal(0L, inbox.EvictedNonCriticalCount);
    }

    static void InboxPrioritizesCriticalTraffic()
    {
        var inbox = new BoundedInbox<int>(3);
        Assert.True(inbox.TryEnqueue(1));
        Assert.True(inbox.TryEnqueue(2, critical: true));
        Assert.True(inbox.TryEnqueue(3));

        Assert.True(inbox.TryEnqueue(4, critical: true));
        Assert.Equal(1L, inbox.EvictedNonCriticalCount);
        Assert.Equal(3, inbox.Count);
        Assert.True(inbox.TryDequeue(out var first));
        Assert.Equal(2, first);
        Assert.True(inbox.TryDequeue(out var second));
        Assert.Equal(3, second);
        Assert.True(inbox.TryDequeue(out var third));
        Assert.Equal(4, third);
    }

    static void InboxRejectsCriticalOverflow()
    {
        var inbox = new BoundedInbox<int>(2);
        Assert.True(inbox.TryEnqueue(1, critical: true));
        Assert.True(inbox.TryEnqueue(2, critical: true));
        Assert.False(inbox.TryEnqueue(3, critical: true));
        Assert.Equal(1L, inbox.RejectedCriticalCount);
        Assert.Equal(0L, inbox.RejectedNonCriticalCount);
        Assert.Equal(0L, inbox.EvictedNonCriticalCount);
    }

    static void RateLimiterIsBounded()
    {
        var limiter = new FixedWindowRateLimiter(2, TimeSpan.FromMilliseconds(100));
        Assert.True(limiter.TryAcquire(1_000));
        Assert.True(limiter.TryAcquire(2_000));
        Assert.False(limiter.TryAcquire(3_000));
        Assert.True(limiter.TryAcquire(101_000));
    }

    static void RateLimiterRejectsClockRollback()
    {
        var limiter = new FixedWindowRateLimiter(2, TimeSpan.FromMilliseconds(100));
        Assert.True(limiter.TryAcquire(1_000));
        Assert.False(limiter.TryAcquire(999));
        Assert.True(limiter.TryAcquire(2_000));
        Assert.False(limiter.TryAcquire(3_000));
    }

    static void TestTransportRejectsRemoteTarget()
    {
        using var invitation = NewInvitation();
        var encoded = ReplaceQueryValue(invitation.Encode(), "host", "203.0.113.1");
        using var remote = Parse(encoded);
        Assert.Throws<InvalidOperationException>(() => TcpLoopbackTestClient.Connect(remote));
    }

    static void VerifyNativeRuntime()
    {
        NativeLibraryGate.Acquire();
        try
        {
            _ = NativeLibraryGate.RequirePinnedIceLibrary(AppContext.BaseDirectory);
            Assert.True(Library.Initialize(out _));
            try
            {
                using var utils = new NetworkingUtils();
                using var callback = new GnsStatusCallbackAdapter(utils, static _ => { });
                Assert.True(utils.Time > 0);
            }
            finally
            {
                Library.Deinitialize();
            }
        }
        finally
        {
            NativeLibraryGate.Release();
        }
    }

    static void NativeGnsLoadingFailsClosed()
    {
        var policy = typeof(NativeLibraryGate).Assembly.GetCustomAttribute<DefaultDllImportSearchPathsAttribute>();
        Assert.True(policy?.Paths == DllImportSearchPath.System32);
        NativeLibraryGate.Acquire();
        try
        {
            Assert.Throws<InvalidOperationException>(NativeLibraryGate.Acquire);
        }
        finally
        {
            NativeLibraryGate.Release();
        }
        NativeLibraryGate.Acquire();
        NativeLibraryGate.Release();

        Assert.Equal(64, NativeLibraryGate.PinnedIceSha256ForTests.Length);
        Assert.True(NativeLibraryGate.PinnedIceSha256ForTests.All(Uri.IsHexDigit));
        Assert.Equal(3, NativeLibraryGate.PinnedDependencySha256ForTests.Count);
        foreach (var fingerprint in NativeLibraryGate.PinnedDependencySha256ForTests)
        {
            Assert.True(fingerprint.Key.EndsWith(".dll", StringComparison.OrdinalIgnoreCase));
            Assert.Equal(64, fingerprint.Value.Length);
            Assert.True(fingerprint.Value.All(Uri.IsHexDigit));
        }
        var buildHashes = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
        {
            ["GameNetworkingSockets.dll"] = Environment.GetEnvironmentVariable("FPVCT_GNS_SHA256"),
            ["abseil_dll.dll"] = Environment.GetEnvironmentVariable("FPVCT_ABSEIL_SHA256"),
            ["libcrypto-3-x64.dll"] = Environment.GetEnvironmentVariable("FPVCT_CRYPTO_SHA256"),
            ["libprotobuf.dll"] = Environment.GetEnvironmentVariable("FPVCT_PROTOBUF_SHA256"),
        };
        var providedBuildHashCount = buildHashes.Values.Count(value => !string.IsNullOrWhiteSpace(value));
        Assert.True(providedBuildHashCount is 0 or 4);
        if (providedBuildHashCount == buildHashes.Count)
        {
            Assert.Equal(
                buildHashes["GameNetworkingSockets.dll"]!.ToUpperInvariant(),
                NativeLibraryGate.PinnedIceSha256ForTests);
            foreach (var fingerprint in NativeLibraryGate.PinnedDependencySha256ForTests)
            {
                Assert.Equal(buildHashes[fingerprint.Key]!.ToUpperInvariant(), fingerprint.Value);
            }
        }

        var root = Path.Combine(Path.GetTempPath(), $"fpvct-native-gate-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        try
        {
            AssertPinnedLibraryRejected(root);
            File.WriteAllBytes(Path.Combine(root, "GameNetworkingSockets.dll"), [0x4D, 0x5A, 0x00, 0x00]);
            AssertPinnedLibraryRejected(root);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }

        static void AssertPinnedLibraryRejected(string root)
        {
            try
            {
                _ = NativeLibraryGate.RequirePinnedIceLibrary(root);
            }
            catch (DllNotFoundException exception)
            {
                Assert.Equal("Pinned native networking runtime is unavailable.", exception.Message);
                Assert.False(exception.Message.Contains(root, StringComparison.OrdinalIgnoreCase));
                return;
            }

            throw new InvalidOperationException("An unavailable or unpinned native binary was accepted.");
        }
    }

}
