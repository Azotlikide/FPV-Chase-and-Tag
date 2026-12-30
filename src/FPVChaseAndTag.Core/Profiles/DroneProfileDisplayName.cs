namespace FPVChaseAndTag.Core.Profiles;

/// <summary>
/// Shared semantic validation for a selected Uncrashed drone model label.
/// Transport-specific length, encoding and Unicode safety checks remain at
/// each trust boundary.
/// </summary>
public static class DroneProfileDisplayName
{
    public static bool IsPlausible(string? value) =>
        value is not null && value.Any(char.IsAsciiLetterOrDigit) &&
        !string.Equals(value.Trim(), "Rookie", StringComparison.OrdinalIgnoreCase);
}
