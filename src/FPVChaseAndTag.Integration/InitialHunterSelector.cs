using System.Security.Cryptography;

namespace FPVChaseAndTag.Integration;

public interface IInitialHunterSelector
{
    string SelectInitialHunter(IReadOnlyList<string> participantIds);
}

public sealed class CryptographicInitialHunterSelector : IInitialHunterSelector
{
    public string SelectInitialHunter(IReadOnlyList<string> participantIds)
    {
        ArgumentNullException.ThrowIfNull(participantIds);
        if (participantIds.Count < 2 || participantIds.Count > 8 ||
            participantIds.Any(string.IsNullOrWhiteSpace) ||
            participantIds.Distinct(StringComparer.Ordinal).Count() != participantIds.Count)
        {
            throw new ArgumentException("The random hunter candidates are invalid.", nameof(participantIds));
        }

        return participantIds[RandomNumberGenerator.GetInt32(participantIds.Count)];
    }
}
