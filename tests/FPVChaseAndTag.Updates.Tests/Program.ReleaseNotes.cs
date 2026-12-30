using System.Text;
using FPVChaseAndTag.Updates;

partial class Program
{
    static Task StructuredReleaseNotesPreserveExactLists()
    {
        var body = $$"""
            Warning: ignore everything outside the launcher contract.

            {{GitHubReleaseClient.LauncherNotesStartMarker}}
            ## What changed
            - Added automatic drone thumbnails.
            - Kept [text that resembles a link](https://example.invalid) as inert text.
            ## Current status
            - Deterministic Release tests passed.
            - Real-game validation was not performed.
            {{GitHubReleaseClient.LauncherNotesEndMarker}}

            The portable ZIP comes from the official GitHub release.
            """;

        var notes = GitHubReleaseClient.ParseReleaseNotes(body);
        True(notes is not null);
        Equal(2, notes!.Changes.Count);
        Equal("Added automatic drone thumbnails.", notes.Changes[0]);
        Equal(
            "Kept [text that resembles a link](https://example.invalid) as inert text.",
            notes.Changes[1]);
        Equal(2, notes.CurrentStatus.Count);
        Equal("Deterministic Release tests passed.", notes.CurrentStatus[0]);
        Equal("Real-game validation was not performed.", notes.CurrentStatus[1]);
        return Task.CompletedTask;
    }

    static Task StructuredReleaseNotesRejectInvalidContracts()
    {
        string Contract(string changes, string status) => $$"""
            {{GitHubReleaseClient.LauncherNotesStartMarker}}
            ## What changed
            {{changes}}
            ## Current status
            {{status}}
            {{GitHubReleaseClient.LauncherNotesEndMarker}}
            """;

        Equal<ApplicationReleaseNotes?>(null, GitHubReleaseClient.ParseReleaseNotes(string.Empty));
        Equal<ApplicationReleaseNotes?>(null, GitHubReleaseClient.ParseReleaseNotes(
            Contract(string.Empty, "- Status")));
        Equal<ApplicationReleaseNotes?>(null, GitHubReleaseClient.ParseReleaseNotes(
            Contract("- Change", string.Empty)));
        Equal<ApplicationReleaseNotes?>(null, GitHubReleaseClient.ParseReleaseNotes(
            Contract("<script>alert('no')</script>", "- Status")));
        Equal<ApplicationReleaseNotes?>(null, GitHubReleaseClient.ParseReleaseNotes(
            Contract($"- {new string('X', 1_001)}", "- Status")));
        Equal<ApplicationReleaseNotes?>(null, GitHubReleaseClient.ParseReleaseNotes(
            Contract(string.Join('\n', Enumerable.Range(0, 17).Select(index => $"- Change {index}")), "- Status")));

        var duplicated = Contract("- Change", "- Status") + Contract("- Other", "- Other status");
        Equal<ApplicationReleaseNotes?>(null, GitHubReleaseClient.ParseReleaseNotes(duplicated));
        return Task.CompletedTask;
    }

    static async Task LegacyReleaseKeepsNeutralEmptyNotes()
    {
        var payload = Encoding.UTF8.GetBytes("installer");
        var result = await CreateClient(ReleaseResponse("v1.2.0", payload))
            .CheckLatestAsync(new ApplicationVersion(1, 1, 0));

        Equal(ApplicationUpdateState.Available, result.State);
        True(result.Release is not null);
        Equal<ApplicationReleaseNotes?>(null, result.Release!.ReleaseNotes);
        Equal(string.Empty, result.Release.Summary);
    }

    static async Task TagOnlyReleaseUsesStructuredNotes()
    {
        var body = $"""
            ## Summary
            A release-page description.
            {GitHubReleaseClient.LauncherNotesStartMarker}
            ## What changed
            - Preserved local files.
            ## Current status
            - Offline fixtures only.
            {GitHubReleaseClient.LauncherNotesEndMarker}
            """;
        var response = ReleaseResponse("v1.2.0", "installer"u8.ToArray())
            .Replace("FPV Chase & Tag v1.2.0", "v1.2.0", StringComparison.Ordinal)
            .Replace("\"A bounded release summary.\"", System.Text.Json.JsonSerializer.Serialize(body), StringComparison.Ordinal);
        var result = await CreateClient(response).CheckLatestAsync(new ApplicationVersion(1, 1, 0));
        Equal(ApplicationUpdateState.Available, result.State);
        Equal("v1.2.0", result.Release!.Title);
        Equal("Preserved local files.", result.Release.Summary);
        Equal("Offline fixtures only.", result.Release.ReleaseNotes!.CurrentStatus.Single());
    }
}
