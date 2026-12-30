namespace FPVChaseAndTag.Networking.Protocol;

/// <summary>
/// Bounds the optional peer avatar carried once over the authenticated control
/// channel. The payload is image data only; it never contains a Steam ID or URL.
/// </summary>
public static class AvatarPayload
{
    public const int MaximumDecodedBytes = 4 * 1024;
    public const int MaximumEncodedCharacters = ((MaximumDecodedBytes + 2) / 3) * 4;

    public static bool IsValidOptional(string? value)
    {
        if (value is null)
        {
            return true;
        }
        if (value.Length is < 4 or > MaximumEncodedCharacters || value.Length % 4 != 0)
        {
            return false;
        }

        Span<byte> decoded = stackalloc byte[MaximumDecodedBytes];
        if (!Convert.TryFromBase64String(value, decoded, out var written) || written is < 4 or > MaximumDecodedBytes)
        {
            return false;
        }

        // Local avatars are normalized to JPEG before transmission. Requiring
        // one format keeps the remote decoder surface small and deterministic.
        return decoded[0] == 0xFF && decoded[1] == 0xD8 &&
               decoded[written - 2] == 0xFF && decoded[written - 1] == 0xD9;
    }
}
