using System.Net;
using System.Security.Cryptography;
using System.Text;
using FPVChaseAndTag.Updates;

var tests = new (string Name, Func<Task> Run)[]
{
    ("semantic versions compare stable and preview releases", VersionComparisonIsDeterministic),
    ("repository configuration rejects hostile values", ConfigurationRejectsHostileValues),
    ("disabled updater performs no network request", DisabledUpdaterDoesNotConnect),
    ("newer stable GitHub release is selected", NewerStableReleaseIsSelected),
    ("preview and malformed releases are rejected", PreviewReleaseIsRejected),
    ("release asset requires a GitHub SHA-256 digest", ReleaseRequiresDigest),
    ("current release is reported up to date", CurrentReleaseIsUpToDate),
    ("portable release is selected by exact versioned asset name", PortableReleaseIsSelected),
    ("older beta tagged as a latest release is shown without downgrading", OlderBetaReleaseDoesNotDowngrade),
    ("structured release notes preserve exact bounded lists", StructuredReleaseNotesPreserveExactLists),
    ("structured release notes reject empty hostile and oversized contracts", StructuredReleaseNotesRejectInvalidContracts),
    ("legacy releases keep a neutral empty notes model", LegacyReleaseKeepsNeutralEmptyNotes),
    ("tag-only titles keep the external summary outside launcher notes", TagOnlyReleaseUsesStructuredNotes),
    ("GitHub rate limiting remains actionable", RateLimitIsBounded),
    ("private releases require an authorized account", PrivateReleaseRequiresAuthentication),
    ("GitHub App device sign-in and refresh accept only bounded credentials", GitHubAppDeviceFlowIsBounded),
    ("GitHub App device polling waits for authorization", GitHubAppPollingWaitsForAuthorization),
    ("private release assets use the authenticated API without forwarding the token", PrivateAssetDownloadDoesNotForwardToken),
    ("installer download verifies exact size and hash", InstallerDownloadVerifiesIntegrity),
    ("installer redirects stay inside the explicit GitHub allowlist", InstallerRedirectsAreAllowlisted),
    ("invalid installer hash removes the partial file", InvalidInstallerHashIsRejected),
    ("unsigned installers are never trusted", UnsignedInstallerIsRejected),
    ("signer certificate pins are strict", SignerCertificatePinsAreStrict),
    ("Authenticode checks the signer chain revocation status", AuthenticodeRevocationPolicyIsFailClosed),
    ("portable update replaces packaged files and preserves local files", PortableUpdatePreservesLocalFiles),
    ("portable update preserves long Unicode paths and empty local directories on repeat", PortableUpdateHandlesLongPaths),
    ("portable update preserves local files added at the directory move", PortableUpdatePreservesLastMinuteChanges),
    ("portable update retains modified managed files and refuses the swap", PortableUpdateRefusesManagedDrift),
    ("portable update confirms ownership before moving the installed folder", PortableUpdateChecksOwnershipBeforeMoving),
    ("portable update refuses local collisions with new managed files", PortableUpdateRefusesLocalCollision),
    ("portable update preserves locked local data until retry", PortableUpdateRetainsLockedLocalFile),
    ("portable update leaves the exact original backup if rollback is blocked", PortableUpdateRetainsBlockedRollback),
    ("portable update rejects ambiguous Windows package names", PortableUpdateRejectsWindowsAliases),
    ("portable update retries a transient move of the installed package", PortableUpdateRetriesInstalledPackageMove),
    ("portable update retries a transient move of the staged package", PortableUpdateRetriesStagedPackageMove),
    ("portable update retries rollback after a failed staged move", PortableUpdateRetriesRollbackMove),
    ("portable update move retries remain bounded", PortableUpdateMoveRetriesAreBounded),
    ("portable update rejects unsafe archive paths without changing installation", PortableUpdateRejectsTraversal),
    ("portable helper lookup rejects a malformed installed manifest", PortableHelperLookupRejectsMalformedManifest),
    ("portable helper lookup verifies its manifest-owned executable", PortableHelperLookupVerifiesExecutable),
    ("portable update result is bounded and consumed exactly once", PortableUpdateResultRoundTripsOnce),
    ("portable update result rejects invalid and oversized records", PortableUpdateResultRejectsInvalidRecords),
};

var failures = 0;
foreach (var test in tests)
{
    try
    {
        await test.Run();
        Console.WriteLine($"PASS {test.Name}");
    }
    catch (Exception exception)
    {
        failures++;
        Console.Error.WriteLine($"FAIL {test.Name}: {exception.Message}");
    }
}

Console.WriteLine($"{tests.Length - failures}/{tests.Length} application update tests passed.");
return failures == 0 ? 0 : 1;

partial class Program
{
}
