namespace FPVChaseAndTag.Networking.Security;

internal static class Base64Url
{
    public static string Encode(ReadOnlySpan<byte> value) =>
        Convert.ToBase64String(value).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public static bool TryDecode(string value, int maximumBytes, out byte[] decoded)
    {
        decoded = [];
        if (string.IsNullOrEmpty(value) || value.Length > ((maximumBytes + 2) / 3 * 4))
        {
            return false;
        }

        var padded = value.Replace('-', '+').Replace('_', '/');
        padded += (padded.Length % 4) switch { 2 => "==", 3 => "=", 0 => string.Empty, _ => "!" };
        try
        {
            decoded = Convert.FromBase64String(padded);
            return decoded.Length <= maximumBytes;
        }
        catch (FormatException)
        {
            return false;
        }
    }
}
