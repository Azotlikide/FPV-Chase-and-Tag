using FPVChaseAndTag.Core.Gameplay;

namespace FPVChaseAndTag.App.Services;

internal interface IRoleAudio : IDisposable
{
    void Play(PlayerRole role, LocalSettings settings);
    void PlayResult(MatchResultSoundCue cue, LocalSettings settings);
    void Stop();
}
