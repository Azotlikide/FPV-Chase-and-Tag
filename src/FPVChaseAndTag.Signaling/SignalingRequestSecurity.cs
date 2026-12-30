using System.Net;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Primitives;

namespace FPVChaseAndTag.Signaling;

public sealed class SignalingRequestSecurity : IDisposable
{
    public const string CreationKeyEnvironmentVariable = "FPVCT_SIGNALING_CREATION_KEY";
    public const string CreationKeyFileEnvironmentVariable = "FPVCT_SIGNALING_CREATION_KEY_FILE";
    public const string ReverseProxyKeyEnvironmentVariable = "FPVCT_REVERSE_PROXY_KEY";
    public const string ReverseProxyKeyFileEnvironmentVariable = "FPVCT_REVERSE_PROXY_KEY_FILE";
    public const string CreationKeyHeader = "X-FPVCT-Creation-Key";
    public const string ReverseProxyKeyHeader = "X-FPVCT-Proxy-Key";

    private readonly byte[]? _creationKeyHash;
    private readonly byte[]? _reverseProxyKeyHash;
    private readonly byte[] _requesterHashKey = RandomNumberGenerator.GetBytes(32);

    public SignalingRequestSecurity(bool allowInsecureLoopback, string? creationKey, string? reverseProxyKey = null)
    {
        AllowInsecureLoopback = allowInsecureLoopback;
        _creationKeyHash = HashConfiguredSecret(creationKey, CreationKeyEnvironmentVariable);
        _reverseProxyKeyHash = HashConfiguredSecret(reverseProxyKey, ReverseProxyKeyEnvironmentVariable);
    }

    public bool AllowInsecureLoopback { get; }

    public bool HasCreationKey => _creationKeyHash is not null;

    public bool IsReady => AllowInsecureLoopback || HasCreationKey;

    public static SignalingRequestSecurity FromEnvironment(bool allowInsecureLoopback) => new(
        allowInsecureLoopback,
        ReadConfiguredSecret(CreationKeyEnvironmentVariable, CreationKeyFileEnvironmentVariable),
        ReadConfiguredSecret(ReverseProxyKeyEnvironmentVariable, ReverseProxyKeyFileEnvironmentVariable));

    public bool IsProtectedTransport(HttpContext context)
    {
        if (context.Request.IsHttps)
        {
            return true;
        }

        if (_reverseProxyKeyHash is not null &&
            context.Request.Headers.TryGetValue("X-Forwarded-Proto", out var forwardedProto) &&
            forwardedProto.Count == 1 &&
            string.Equals(forwardedProto[0], "https", StringComparison.OrdinalIgnoreCase) &&
            TryVerifyHeader(context, ReverseProxyKeyHeader, _reverseProxyKeyHash))
        {
            return true;
        }

        return AllowInsecureLoopback && IsLoopbackConnection(context);
    }

    public bool IsRoomCreationAuthorized(HttpContext context)
    {
        if (AllowInsecureLoopback && IsLoopbackConnection(context))
        {
            return true;
        }

        if (_creationKeyHash is null)
        {
            return false;
        }

        return TryVerifyHeader(context, CreationKeyHeader, _creationKeyHash);
    }

    public bool TryGetRequesterFingerprint(HttpContext context, out string fingerprint)
    {
        ArgumentNullException.ThrowIfNull(context);
        fingerprint = string.Empty;
        IPAddress? address = context.Connection.RemoteIpAddress;
        if (_reverseProxyKeyHash is not null &&
            context.Request.Headers.TryGetValue("X-Forwarded-Proto", out var forwardedProto) &&
            forwardedProto.Count == 1 &&
            string.Equals(forwardedProto[0], "https", StringComparison.OrdinalIgnoreCase) &&
            TryVerifyHeader(context, ReverseProxyKeyHeader, _reverseProxyKeyHash) &&
            context.Request.Headers.TryGetValue("X-Forwarded-For", out var forwardedFor) &&
            forwardedFor.Count == 1 &&
            IPAddress.TryParse(forwardedFor[0], out var forwardedAddress))
        {
            address = forwardedAddress;
        }

        if (address is null)
        {
            return false;
        }

        var addressBytes = address.GetAddressBytes();
        var digest = HMACSHA256.HashData(_requesterHashKey, addressBytes);
        try
        {
            fingerprint = Convert.ToBase64String(digest).TrimEnd('=').Replace('+', '-').Replace('/', '_');
            return true;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(addressBytes);
            CryptographicOperations.ZeroMemory(digest);
        }
    }

    private static bool TryVerifyHeader(HttpContext context, string headerName, byte[] expectedHash)
    {
        if (!context.Request.Headers.TryGetValue(headerName, out StringValues header) || header.Count != 1)
        {
            return false;
        }
        var value = header[0];
        if (string.IsNullOrEmpty(value) || Encoding.UTF8.GetByteCount(value) > 512)
        {
            return false;
        }

        var valueBytes = Encoding.UTF8.GetBytes(value);
        var presented = SHA256.HashData(valueBytes);
        try
        {
            return CryptographicOperations.FixedTimeEquals(presented, expectedHash);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(valueBytes);
            CryptographicOperations.ZeroMemory(presented);
        }
    }

    private static bool IsLoopbackConnection(HttpContext context) =>
        context.Connection.RemoteIpAddress is { } remote && IPAddress.IsLoopback(remote) &&
        context.Connection.LocalIpAddress is { } local && IPAddress.IsLoopback(local);

    private static byte[]? HashConfiguredSecret(string? value, string variableName)
    {
        if (string.IsNullOrEmpty(value))
        {
            return null;
        }
        var byteCount = Encoding.UTF8.GetByteCount(value);
        if (byteCount is < 32 or > 512)
        {
            throw new InvalidOperationException($"{variableName} must contain between 32 and 512 UTF-8 bytes.");
        }
        var bytes = Encoding.UTF8.GetBytes(value);
        try
        {
            return SHA256.HashData(bytes);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
        }
    }

    private static string? ReadConfiguredSecret(string variableName, string fileVariableName)
    {
        var directValue = Environment.GetEnvironmentVariable(variableName);
        var filePath = Environment.GetEnvironmentVariable(fileVariableName);
        if (!string.IsNullOrEmpty(directValue) && !string.IsNullOrEmpty(filePath))
        {
            throw new InvalidOperationException($"Configure only one of {variableName} and {fileVariableName}.");
        }
        if (string.IsNullOrEmpty(filePath))
        {
            return directValue;
        }
        if (string.IsNullOrWhiteSpace(filePath))
        {
            throw new InvalidOperationException($"{fileVariableName} is invalid.");
        }

        var bytes = File.ReadAllBytes(filePath);
        try
        {
            var length = bytes.Length;
            while (length > 0 && bytes[length - 1] is (byte)'\r' or (byte)'\n')
            {
                length--;
            }
            if (length is < 32 or > 512)
            {
                throw new InvalidOperationException($"The secret file selected by {fileVariableName} must contain between 32 and 512 UTF-8 bytes.");
            }

            try
            {
                return new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true)
                    .GetString(bytes.AsSpan(0, length));
            }
            catch (DecoderFallbackException exception)
            {
                throw new InvalidOperationException($"The secret file selected by {fileVariableName} is not valid UTF-8.", exception);
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
        }
    }

    public void Dispose()
    {
        if (_creationKeyHash is not null)
        {
            CryptographicOperations.ZeroMemory(_creationKeyHash);
        }
        if (_reverseProxyKeyHash is not null)
        {
            CryptographicOperations.ZeroMemory(_reverseProxyKeyHash);
        }
        CryptographicOperations.ZeroMemory(_requesterHashKey);
    }
}
