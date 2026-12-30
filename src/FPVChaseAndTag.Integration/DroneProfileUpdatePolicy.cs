using FPVChaseAndTag.Networking.Protocol;

namespace FPVChaseAndTag.Integration;

/// <summary>
/// Applies the monotonic profile revision rules shared by group hosts and
/// clients. Capture can publish identity first and enrich that exact revision
/// with its thumbnail later, so a generation is not a single network packet.
/// </summary>
internal static class DroneProfileUpdatePolicy
{
    public const long SendRetryMicroseconds = 250_000;

    public static bool ShouldAccept(
        DroneProfileUpdateMessage? current,
        DroneProfileUpdateMessage incoming)
    {
        ArgumentNullException.ThrowIfNull(incoming);
        if (current is null)
        {
            return true;
        }
        if (incoming.ProfileGeneration > current.ProfileGeneration)
        {
            return true;
        }
        if (incoming.ProfileGeneration < current.ProfileGeneration ||
            !string.Equals(incoming.DroneId, current.DroneId, StringComparison.Ordinal) ||
            !string.Equals(incoming.DisplayName, current.DisplayName, StringComparison.Ordinal))
        {
            return false;
        }

        // At the same generation only the one-way identity -> exact thumbnail
        // enrichment is legal. Duplicates and image replacement are rejected.
        return incoming.HasIdentity &&
            current.ThumbnailPng is null &&
            current.ThumbnailSha256 is null &&
            incoming.ThumbnailPng is { Length: > 0 } &&
            !string.IsNullOrWhiteSpace(incoming.ThumbnailSha256);
    }
}
