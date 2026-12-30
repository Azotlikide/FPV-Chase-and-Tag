namespace FPVChaseAndTag.App.ViewModels;

public sealed record ChaserOptionViewModel(
    string ParticipantId,
    string DisplayName,
    bool IsRandom = false)
{
    public override string ToString() => DisplayName;
}
