using FPVChaseAndTag.App.Services;
using FPVChaseAndTag.Core.Gameplay;

internal sealed class RecordingRoleAudio : IRoleAudio
{
    public List<PlayerRole> Roles { get; } = [];
    public List<MatchResultSoundCue> Results { get; } = [];
    public void Play(PlayerRole role, LocalSettings settings) => Roles.Add(role);
    public void PlayResult(MatchResultSoundCue cue, LocalSettings settings) => Results.Add(cue);
    public void Stop() { }
    public void Dispose() { }
}
