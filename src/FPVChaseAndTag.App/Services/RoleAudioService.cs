using System.IO;
using System.Windows.Media;
using FPVChaseAndTag.Core.Gameplay;
using FPVChaseAndTag.Integration;
using FPVChaseAndTag.Networking.Protocol;

namespace FPVChaseAndTag.App.Services;

internal sealed record RoleSoundOption(
    string Id,
    string Name,
    string Family,
    string EvaderFileName,
    string HunterFileName)
{
    public string DisplayLabel => $"#{Id} · {Name}";
}

internal static class RoleSoundCatalog
{
    public const string DefaultSoundId = "001";

    public static IReadOnlyList<RoleSoundOption> Options { get; } =
    [
        new("001", "Clear click", "Minimal", "001_minimal_evader.wav", "001_minimal_hunter.wav"),
        new("041", "Radio beep", "Radio", "041_radio_evader.wav", "041_radio_hunter.wav"),
        new("045", "Double chirp", "Radio", "045_radio_evader.wav", "045_radio_hunter.wav"),
        new("049", "Sonar pulse", "Radar", "049_radar_evader.wav", "049_radar_hunter.wav"),
        new("055", "Proximity", "Radar", "055_radar_evader.wav", "055_radar_hunter.wav"),
        new("060", "Laser rebound", "Laser", "060_laser_evader.wav", "060_laser_hunter.wav"),
        new("066", "Zone unlocked", "Locking", "066_locking_evader.wav", "066_locking_hunter.wav"),
        new("081", "Servo motor", "Robot", "081_robot_evader.wav", "081_robot_hunter.wav"),
        new("084", "Subtle clank", "Robot", "084_robot_evader.wav", "084_robot_hunter.wav"),
        new("089", "Dry tap", "Percussion", "089_percussion_evader.wav", "089_percussion_hunter.wav"),
        new("097", "Light breath", "Air", "097_air_evader.wav", "097_air_hunter.wav"),
        new("113", "Hologram", "Spatial", "113_spatial_evader.wav", "113_spatial_hunter.wav"),
        new("121", "Round start", "Esport", "121_esport_evader.wav", "121_esport_hunter.wav"),
    ];

    public static string NormalizeId(string? value) =>
        Options.Any(option => string.Equals(option.Id, value, StringComparison.Ordinal))
            ? value!
            : DefaultSoundId;

    public static RoleSoundOption Get(string? value)
    {
        var id = NormalizeId(value);
        return Options.First(option => string.Equals(option.Id, id, StringComparison.Ordinal));
    }
}

internal static class RoleTransitionSoundPolicy
{
    public static bool TrySelect(
        PlayerRole? previousRole,
        PlayerRole currentRole,
        AuthoritativeEvent? lastEvent,
        ulong lastPlayedStateVersion,
        out ulong stateVersion)
    {
        stateVersion = 0;
        if (previousRole is null || previousRole == currentRole ||
            lastEvent is not { Kind: GameEventKind.Capture } ||
            lastEvent.StateVersion <= lastPlayedStateVersion)
        {
            return false;
        }

        stateVersion = lastEvent.StateVersion;
        return true;
    }
}

internal static class CaptureFeedbackSoundPolicy
{
    public static bool TrySelect(
        PlayerRole? previousRole,
        AuthoritativeEvent? lastEvent,
        ulong lastPlayedStateVersion,
        bool roleTransitionCuePlayed,
        out ulong stateVersion,
        out bool playHunterCue)
    {
        stateVersion = 0;
        playHunterCue = false;
        if (previousRole is null ||
            lastEvent is not { Kind: GameEventKind.Capture } capture ||
            capture.StateVersion <= lastPlayedStateVersion)
        {
            return false;
        }

        stateVersion = capture.StateVersion;
        playHunterCue = !roleTransitionCuePlayed;
        return true;
    }
}

internal enum MatchResultSoundCue
{
    Victory,
    Defeat,
}

internal sealed record MatchResultSoundOption(string Id, string Number, string Name, string FileName)
{
    public string DisplayLabel => $"#{Number} · {Name}";
}

internal static class MatchResultSoundCatalog
{
    public const string DefaultVictorySoundId = "049-rise06";
    public const string DefaultDefeatSoundId = "038-phaser-down3";

    public static IReadOnlyList<MatchResultSoundOption> VictoryOptions { get; } =
    [
        new(DefaultVictorySoundId, "049", "Rise 06", "result-win.wav"),
    ];

    public static IReadOnlyList<MatchResultSoundOption> DefeatOptions { get; } =
    [
        new(DefaultDefeatSoundId, "038", "Phaser Down 3", "result-loss.wav"),
    ];

    public static string NormalizeVictoryId(string? value) => NormalizeId(
        VictoryOptions,
        value,
        DefaultVictorySoundId);

    public static string NormalizeDefeatId(string? value) => NormalizeId(
        DefeatOptions,
        value,
        DefaultDefeatSoundId);

    public static MatchResultSoundOption Get(MatchResultSoundCue cue, string? value)
    {
        var options = cue == MatchResultSoundCue.Victory ? VictoryOptions : DefeatOptions;
        var normalized = cue == MatchResultSoundCue.Victory
            ? NormalizeVictoryId(value)
            : NormalizeDefeatId(value);
        return options.First(option => string.Equals(option.Id, normalized, StringComparison.Ordinal));
    }

    private static string NormalizeId(
        IReadOnlyList<MatchResultSoundOption> options,
        string? value,
        string fallback) =>
        options.Any(option => string.Equals(option.Id, value, StringComparison.Ordinal))
            ? value!
            : fallback;
}

internal static class MatchResultSoundPolicy
{
    public static bool TrySelect(
        MatchPhase? previousPhase,
        PrivateMatchStateSnapshot state,
        string localParticipantId,
        out MatchResultSoundCue cue)
    {
        cue = default;
        if (previousPhase == MatchPhase.Finished || state.Phase != MatchPhase.Finished ||
            state.InfectionSeries is { Status: not InfectionSeriesStatus.Complete } ||
            state.Players.Count == 0 || string.IsNullOrEmpty(localParticipantId) ||
            !state.Players.Any(player => string.Equals(
                player.ParticipantId,
                localParticipantId,
                StringComparison.Ordinal)))
        {
            return false;
        }

        var highestTotal = state.Players.Max(player =>
            state.InfectionSeries is null ? player.TotalEscape : player.SeriesTotalEscape);
        var winners = state.Players
            .Where(player => (state.InfectionSeries is null
                ? player.TotalEscape
                : player.SeriesTotalEscape) == highestTotal)
            .Select(player => player.ParticipantId)
            .ToArray();
        if (winners.Length != 1)
        {
            return false;
        }

        cue = string.Equals(winners[0], localParticipantId, StringComparison.Ordinal)
            ? MatchResultSoundCue.Victory
            : MatchResultSoundCue.Defeat;
        return true;
    }
}

internal sealed class RoleAudioService : IRoleAudio
{
    private readonly MediaPlayer _player;
    private readonly string _audioRoot;
    private bool _disposed;

    public RoleAudioService()
    {
        if (System.Windows.Application.Current is not App)
        {
            throw new InvalidOperationException("Audio playback requires the desktop application.");
        }
        _player = new MediaPlayer();
        _audioRoot = Path.Combine(AppContext.BaseDirectory, "Assets", "Audio");
    }

    public void Play(PlayerRole role, LocalSettings settings)
    {
        var channelVolume = role == PlayerRole.Hunter
            ? settings.HunterRoleSoundVolumePercent
            : settings.EvaderRoleSoundVolumePercent;
        var volume = CalculateVolume(settings.MasterVolumePercent, channelVolume);
        if (_disposed || volume <= 0d)
        {
            return;
        }

        var option = RoleSoundCatalog.Get(role == PlayerRole.Hunter
            ? settings.HunterRoleSoundId
            : settings.EvaderRoleSoundId);
        var fileName = role == PlayerRole.Hunter ? option.HunterFileName : option.EvaderFileName;
        PlayFile(_audioRoot, fileName, volume);
    }

    public void PlayResult(MatchResultSoundCue cue, LocalSettings settings)
    {
        var channelVolume = cue == MatchResultSoundCue.Victory
            ? settings.VictorySoundVolumePercent
            : settings.DefeatSoundVolumePercent;
        var volume = CalculateVolume(settings.MasterVolumePercent, channelVolume);
        if (_disposed || volume <= 0d)
        {
            return;
        }

        var option = MatchResultSoundCatalog.Get(
            cue,
            cue == MatchResultSoundCue.Victory ? settings.VictorySoundId : settings.DefeatSoundId);
        PlayFile(Path.Combine(_audioRoot, "Results"), option.FileName, volume);
    }

    internal static double CalculateVolume(int masterVolumePercent, int channelVolumePercent) =>
        Math.Clamp(masterVolumePercent, 0, 100) / 100d *
        (Math.Clamp(channelVolumePercent, 0, 100) / 100d);

    private void PlayFile(string root, string fileName, double volume)
    {
        var normalizedRoot = Path.GetFullPath(root);
        var path = Path.GetFullPath(Path.Combine(normalizedRoot, fileName));
        var rootPrefix = normalizedRoot + Path.DirectorySeparatorChar;
        if (!path.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase) || !File.Exists(path))
        {
            return;
        }

        try
        {
            _player.Stop();
            _player.Close();
            _player.Volume = Math.Clamp(volume, 0d, 1d);
            _player.Open(new Uri(path, UriKind.Absolute));
            _player.Play();
        }
        catch (Exception exception) when (exception is InvalidOperationException or NotSupportedException or IOException)
        {
            // Audio feedback is optional and must never interrupt the match runtime.
        }
    }

    public void Stop()
    {
        if (!_disposed)
        {
            _player.Stop();
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _player.Close();
    }
}
