using FPVChaseAndTag.App;
using FPVChaseAndTag.App.Gameplay;
using FPVChaseAndTag.App.Infrastructure;
using FPVChaseAndTag.App.Services;
using FPVChaseAndTag.App.ViewModels;
using FPVChaseAndTag.Core.Gameplay;
using FPVChaseAndTag.Core.Timing;
using FPVChaseAndTag.Installation;
using FPVChaseAndTag.Integration;
using FPVChaseAndTag.Networking.Protocol;
using FPVChaseAndTag.Persistence;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Media.Imaging;

partial class Program
{
    static void PublicSignalingConfigurationAcceptsOnlyCleanCloudflareOrigins()
    {
        Equal(true, PublicServiceConfiguration.TryParseSignalingEndpoint(
            "https://fpv-chase-and-tag.example-account.workers.dev",
            out var endpoint));
        Equal("https://fpv-chase-and-tag.example-account.workers.dev/", endpoint.AbsoluteUri);

        foreach (var hostile in new[]
                 {
                     "http://example.workers.dev",
                     "https://example.workers.dev:8443",
                     "https://user@example.workers.dev",
                     "https://example.workers.dev/rooms",
                     "https://example.workers.dev?token=secret",
                     "https://example.workers.dev#fragment",
                     "https://workers.dev",
                     "https://workers.dev.attacker.example",
                     "https://example.com",
                 })
        {
            Equal(false, PublicServiceConfiguration.TryParseSignalingEndpoint(hostile, out _));
        }

        Equal(true, PublicServiceConfiguration.TryParseGitHubRepository(
            "example-owner/FPV-Chase-and-Tag",
            out var owner,
            out var repository));
        Equal("example-owner", owner);
        Equal("FPV-Chase-and-Tag", repository);
        Equal(false, PublicServiceConfiguration.TryParseGitHubRepository("https://github.com/owner/repo", out _, out _));
        Equal(false, PublicServiceConfiguration.TryParseGitHubRepository("owner/repo/extra", out _, out _));

        Equal(true, FPVChaseAndTag.Updates.InstallerAuthenticodeVerifier.TryNormalizeCertificateSha256(
            new string('a', 64),
            out var signerSha256));
        Equal(new string('A', 64), signerSha256);
        Equal(false, FPVChaseAndTag.Updates.InstallerAuthenticodeVerifier.TryNormalizeCertificateSha256(
            "not-a-certificate-hash",
            out _));
    }

    static void PublicServiceConfigurationIsBoundedAndFailClosed()
    {
        using var directory = new TemporaryDirectory();
        var validPath = System.IO.Path.Combine(directory.Path, "PublicServices.json");
        File.WriteAllText(validPath,
            """
            {
              "schemaVersion": 1,
              "signalingEndpoint": "https://demo.example-account.workers.dev",
              "githubRepository": "example-owner/example-repository",
              "updateSignerSha256": "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA"
            }
            """);

        Equal(true, PublicServiceConfiguration.TryResolveSignalingEndpoint(null, [validPath], out var endpoint));
        Equal("https://demo.example-account.workers.dev/", endpoint.AbsoluteUri);
        Equal(true, PublicServiceConfiguration.TryResolveGitHubRepository(null, [validPath], out var owner, out var repository));
        Equal("example-owner", owner);
        Equal("example-repository", repository);
        var embeddedMetadata = new[]
        {
            new System.Reflection.AssemblyMetadataAttribute("FPVCTUpdateSignerSha256", new string('B', 64)),
        };
        Equal(true, PublicServiceConfiguration.TryResolveEmbeddedUpdateSignerSha256(
            embeddedMetadata,
            out var embeddedSigner));
        Equal(new string('B', 64), embeddedSigner);
        Equal(false, PublicServiceConfiguration.TryResolveEmbeddedUpdateSignerSha256(
            [.. embeddedMetadata, .. embeddedMetadata],
            out _));
        Equal(false, PublicServiceConfiguration.TryResolveEmbeddedUpdateSignerSha256([], out _));
        Equal(true, PublicServiceConfiguration.TryResolveSignalingEndpoint(
            "https://override.example-account.workers.dev",
            [validPath],
            out endpoint));
        Equal("https://override.example-account.workers.dev/", endpoint.AbsoluteUri);
        Equal(false, PublicServiceConfiguration.TryResolveSignalingEndpoint(
            "https://attacker.example",
            [validPath],
            out _));

        var hostilePath = System.IO.Path.Combine(directory.Path, "duplicate.json");
        File.WriteAllText(hostilePath,
            "{\"schemaVersion\":1,\"schemaVersion\":1,\"signalingEndpoint\":\"https://demo.example-account.workers.dev\"}");
        Equal(true, PublicServiceConfiguration.TryResolveSignalingEndpoint(null, [hostilePath, validPath], out endpoint));
        Equal("https://demo.example-account.workers.dev/", endpoint.AbsoluteUri);

        var oversizedPath = System.IO.Path.Combine(directory.Path, "oversized.json");
        File.WriteAllText(oversizedPath, new string('x', 16 * 1024 + 1));
        Equal(true, PublicServiceConfiguration.TryResolveSignalingEndpoint(null, [oversizedPath, validPath], out endpoint));
        Equal("https://demo.example-account.workers.dev/", endpoint.AbsoluteUri);
    }

    static void GitHubAppClientIdIsBounded()
    {
        Equal(true, PublicServiceConfiguration.TryParseGitHubAppClientId("Iv1.abcdef123456", out _));
        Equal(false, PublicServiceConfiguration.TryParseGitHubAppClientId("Iv1.abc\r\n", out _));
        Equal(false, PublicServiceConfiguration.TryParseGitHubAppClientId(new string('A', 300), out _));
    }

    static void LobbyOrderingIsStable()
    {
        var players = new PrivateMatchPlayerSnapshot[]
        {
            new("CLIENT", "Second", true, PlayerRole.Evader, TimeSpan.Zero, TimeSpan.Zero, TimeSpan.Zero),
            new("THIRD", "Third", false, PlayerRole.Evader, TimeSpan.Zero, TimeSpan.Zero, TimeSpan.Zero),
            new("HOST", "First", true, PlayerRole.Hunter, TimeSpan.Zero, TimeSpan.Zero, TimeSpan.Zero),
        };
        var ordered = MainViewModel.OrderPlayersForLobby(players);
        Equal("HOST", ordered[0].ParticipantId);
        Equal("CLIENT", ordered[1].ParticipantId);
        Equal("THIRD", ordered[2].ParticipantId);

        var participants = ordered.Select(player => new ParticipantViewModel(
            player.DisplayName,
            isLocal: false,
            isHost: player.ParticipantId == "HOST",
            isReady: player.IsReady,
            player.ParticipantId));
        var options = MainViewModel.BuildChaserOptions(participants, "Random");
        Equal("First", options[0].DisplayName);
        Equal("Second", options[1].DisplayName);
        Equal("HOST", options[0].ParticipantId);
        Equal("CLIENT", options[1].ParticipantId);
        Equal("THIRD", options[2].ParticipantId);
        Equal(PrivateMatchOptions.RandomHunterId, options[^1].ParticipantId);
        Equal(true, options[^1].IsRandom);
    }

    static void ReadyRequiresActiveGroup()
    {
        RunOnSta(() =>
        {
            Application.Current.Resources["Ready"] = "Ready";
            Application.Current.Resources["NotReady"] = "Not ready";
            Application.Current.Resources["StartMatch"] = "Start match";

            using var viewModel = new MainViewModel(persistSettings: false, enableNetwork: false);
            viewModel.SetWaitingForFriendForPreview();
            Equal(1, viewModel.Participants.Count);
            Equal(false, viewModel.CanToggleReady);
            Equal(false, viewModel.ToggleReadyCommand.CanExecute(null));
            Equal(false, viewModel.PrimaryActionCommand.CanExecute(null));
            Equal(false, viewModel.LocalParticipant.IsReady);
            Equal("Not ready", viewModel.ReadyButtonText);
            Equal("Ready", viewModel.PrimaryActionText);

            viewModel.ToggleReadyCommand.Execute(null);
            Equal(false, viewModel.LocalParticipant.IsReady);

            viewModel.SetConnectedSessionForPreview();
            Equal(2, viewModel.Participants.Count);
            Equal(true, viewModel.CanToggleReady);
            Equal(true, viewModel.ToggleReadyCommand.CanExecute(null));
            Equal(true, viewModel.PrimaryActionCommand.CanExecute(null));
            viewModel.PrimaryActionCommand.Execute(null);
            Equal(true, viewModel.LocalParticipant.IsReady);
            Equal("Ready", viewModel.ReadyButtonText);
            Equal("Start match", viewModel.PrimaryActionText);

            viewModel.SetWaitingForFriendForPreview();
            Equal(false, viewModel.CanToggleReady);
            Equal(false, viewModel.ToggleReadyCommand.CanExecute(null));
            Equal(false, viewModel.PrimaryActionCommand.CanExecute(null));
            Equal(false, viewModel.LocalParticipant.IsReady);
            Equal("Not ready", viewModel.ReadyButtonText);
            Equal("Ready", viewModel.PrimaryActionText);

            viewModel.ToggleReadyCommand.Execute(null);
            Equal(false, viewModel.LocalParticipant.IsReady);

            viewModel.SetConnectedSessionForPreview();
            Equal(true, viewModel.CanToggleReady);
            Equal(false, viewModel.LocalParticipant.IsReady);
            Equal("Not ready", viewModel.ReadyButtonText);
            Equal("Ready", viewModel.PrimaryActionText);
        });
    }

}
