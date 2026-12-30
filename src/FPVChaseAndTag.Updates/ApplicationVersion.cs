using System.Globalization;
using System.Text.RegularExpressions;

namespace FPVChaseAndTag.Updates;

public readonly record struct ApplicationVersion(
    int Major,
    int Minor,
    int Patch,
    string Prerelease = "") : IComparable<ApplicationVersion>
{
    private static readonly Regex VersionPattern = new(
        "^v?(?<major>0|[1-9][0-9]*)\\.(?<minor>0|[1-9][0-9]*)\\.(?<patch>0|[1-9][0-9]*)(?:-(?<pre>[0-9A-Za-z][0-9A-Za-z.-]{0,63}))?$",
        RegexOptions.CultureInvariant | RegexOptions.Compiled,
        TimeSpan.FromMilliseconds(100));

    public bool IsPrerelease => Prerelease.Length > 0;

    public int CompareTo(ApplicationVersion other)
    {
        var numeric = Major.CompareTo(other.Major);
        if (numeric == 0) numeric = Minor.CompareTo(other.Minor);
        if (numeric == 0) numeric = Patch.CompareTo(other.Patch);
        if (numeric != 0) return numeric;
        if (IsPrerelease != other.IsPrerelease) return IsPrerelease ? -1 : 1;
        return ComparePrerelease(Prerelease, other.Prerelease);
    }

    public static bool operator <(ApplicationVersion left, ApplicationVersion right) =>
        left.CompareTo(right) < 0;

    public static bool operator <=(ApplicationVersion left, ApplicationVersion right) =>
        left.CompareTo(right) <= 0;

    public static bool operator >(ApplicationVersion left, ApplicationVersion right) =>
        left.CompareTo(right) > 0;

    public static bool operator >=(ApplicationVersion left, ApplicationVersion right) =>
        left.CompareTo(right) >= 0;

    public override string ToString() => IsPrerelease
        ? $"{Major}.{Minor}.{Patch}-{Prerelease}"
        : $"{Major}.{Minor}.{Patch}";

    public static bool TryParse(string? value, out ApplicationVersion version)
    {
        version = default;
        if (string.IsNullOrWhiteSpace(value) || value.Length > 96)
        {
            return false;
        }

        var match = VersionPattern.Match(value.Trim());
        if (!match.Success ||
            !int.TryParse(match.Groups["major"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var major) ||
            !int.TryParse(match.Groups["minor"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var minor) ||
            !int.TryParse(match.Groups["patch"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var patch) ||
            major > 999 || minor > 999 || patch > 999)
        {
            return false;
        }

        version = new ApplicationVersion(major, minor, patch, match.Groups["pre"].Value);
        return true;
    }

    private static int ComparePrerelease(string left, string right)
    {
        if (left.Length == 0 && right.Length == 0) return 0;
        var leftParts = left.Split('.');
        var rightParts = right.Split('.');
        for (var index = 0; index < Math.Max(leftParts.Length, rightParts.Length); index++)
        {
            if (index >= leftParts.Length) return -1;
            if (index >= rightParts.Length) return 1;
            var leftNumeric = int.TryParse(leftParts[index], NumberStyles.None, CultureInfo.InvariantCulture, out var leftNumber);
            var rightNumeric = int.TryParse(rightParts[index], NumberStyles.None, CultureInfo.InvariantCulture, out var rightNumber);
            int comparison;
            if (leftNumeric && rightNumeric)
            {
                comparison = leftNumber.CompareTo(rightNumber);
            }
            else if (leftNumeric != rightNumeric)
            {
                comparison = leftNumeric ? -1 : 1;
            }
            else
            {
                comparison = string.Compare(leftParts[index], rightParts[index], StringComparison.OrdinalIgnoreCase);
            }
            if (comparison != 0) return comparison;
        }
        return 0;
    }
}
