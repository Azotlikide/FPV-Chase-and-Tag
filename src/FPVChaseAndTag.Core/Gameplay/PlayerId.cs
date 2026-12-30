namespace FPVChaseAndTag.Core.Gameplay;

public readonly record struct PlayerId
{
    public PlayerId(string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        if (value.Length > 32 ||
            !value.All(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_'))
        {
            throw new ArgumentOutOfRangeException(
                nameof(value),
                "Player identifiers must contain 1-32 ASCII letters, digits, '-' or '_'.");
        }

        Value = value;
    }

    public string Value { get; }

    public override string ToString() => Value;
}
