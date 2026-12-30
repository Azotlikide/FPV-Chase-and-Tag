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

internal static class NativeLibraryGate
{
    private const string NativeLibraryName = "GameNetworkingSockets";
    private static readonly string PinnedIceSha256 = ReadPinnedIceSha256();
    private static readonly IReadOnlyDictionary<string, string> PinnedDependencySha256 =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["abseil_dll.dll"] = ReadPinnedSha256("FPVCT.AbseilSha256"),
            ["libcrypto-3-x64.dll"] = ReadPinnedSha256("FPVCT.CryptoSha256"),
            ["libprotobuf.dll"] = ReadPinnedSha256("FPVCT.ProtobufSha256"),
        };
    private static int s_acquired;

    static NativeLibraryGate()
    {
        NativeLibrary.SetDllImportResolver(typeof(Library).Assembly, ResolveNativeLibrary);
        NativeLibrary.SetDllImportResolver(typeof(NativeLibraryGate).Assembly, ResolveNativeLibrary);
    }

    internal static string PinnedIceSha256ForTests => PinnedIceSha256;
    internal static IReadOnlyDictionary<string, string> PinnedDependencySha256ForTests => PinnedDependencySha256;

    public static void Acquire()
    {
        if (Interlocked.CompareExchange(ref s_acquired, 1, 0) != 0)
        {
            throw new InvalidOperationException("Only one native transport instance is allowed per process.");
        }
    }

    public static void Release() => Interlocked.Exchange(ref s_acquired, 0);

    private static nint ResolveNativeLibrary(string libraryName, Assembly assembly, DllImportSearchPath? searchPath)
    {
        if (!string.Equals(libraryName, NativeLibraryName, StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(libraryName, NativeLibraryName + ".dll", StringComparison.OrdinalIgnoreCase))
        {
            return nint.Zero;
        }

        var path = RequirePinnedIceLibrary(AppContext.BaseDirectory);
        try
        {
            return NativeLibrary.Load(path, assembly,
                DllImportSearchPath.UseDllDirectoryForDependencies | DllImportSearchPath.System32);
        }
        catch (Exception exception) when (exception is DllNotFoundException or BadImageFormatException or FileLoadException)
        {
            throw new DllNotFoundException("Pinned native networking runtime could not be loaded.");
        }
    }

    internal static string RequirePinnedIceLibrary(string baseDirectory)
    {
        var path = Path.Combine(baseDirectory, NativeLibraryName + ".dll");
        if (!HasPinnedHash(path, PinnedIceSha256))
        {
            throw new DllNotFoundException("Pinned native networking runtime is unavailable.");
        }

        foreach (var dependency in PinnedDependencySha256)
        {
            if (!HasPinnedHash(Path.Combine(baseDirectory, dependency.Key), dependency.Value))
            {
                throw new DllNotFoundException("Pinned native networking dependency is unavailable.");
            }
        }

        return path;
    }

    private static bool HasPinnedHash(string path, string expectedSha256)
    {
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists || (info.Attributes & FileAttributes.ReparsePoint) != 0)
            {
                return false;
            }

            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            var actual = SHA256.HashData(stream);
            var expected = Convert.FromHexString(expectedSha256);
            return CryptographicOperations.FixedTimeEquals(actual, expected);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or FormatException)
        {
            return false;
        }
    }

    private static string ReadPinnedIceSha256()
        => ReadPinnedSha256("FPVCT.GnsSha256");

    private static string ReadPinnedSha256(string key)
    {
        var value = typeof(NativeLibraryGate).Assembly
            .GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(attribute => string.Equals(
                attribute.Key,
                key,
                StringComparison.Ordinal))
            ?.Value;
        if (string.IsNullOrWhiteSpace(value) ||
            value.Length != 64 ||
            !value.All(Uri.IsHexDigit))
        {
            throw new InvalidOperationException("A native networking fingerprint is missing or invalid.");
        }

        return value.ToUpperInvariant();
    }
}
