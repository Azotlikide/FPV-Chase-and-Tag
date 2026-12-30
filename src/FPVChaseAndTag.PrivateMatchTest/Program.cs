using System.Security.Cryptography;
using FPVChaseAndTag.Core.Gameplay;
using FPVChaseAndTag.Integration;
using FPVChaseAndTag.Networking.Transport;
using FPVChaseAndTag.PrivateMatchTest;
using FPVChaseAndTag.Telemetry;

Console.WriteLine("FPV Chase & Tag — Private Match Test");
Console.WriteLine("Telemetry is restricted to approved solo tests. Do not use the module in multiplayer or public sessions.");

if (args.Length == 0 || args[0] is "--help" or "-h")
{
    PrintUsage();
    return args.Length == 0 ? 2 : 0;
}

using var cancellation = new CancellationTokenSource();
Console.CancelKeyPress += (_, eventArgs) =>
{
    eventArgs.Cancel = true;
    cancellation.Cancel();
};

try
{
    var arguments = ParseArguments(args.Skip(1).ToArray());
    var timeoutMinutes = GetInt(arguments, "timeout-minutes", 15, 1, 60);
    cancellation.CancelAfter(TimeSpan.FromMinutes(timeoutMinutes));
    switch (args[0].ToLowerInvariant())
    {
        case "setup":
            return await TelemetrySetup.InstallAsync(arguments, cancellation.Token);
        case "remove":
            return await TelemetrySetup.RemoveAsync(arguments, cancellation.Token);
        case "status":
            return await TelemetrySetup.ShowStatusAsync();
    }

    var command = args[0].ToLowerInvariant();
    if (command == "group-room-probe")
    {
        return await RunGroupRoomProbeAsync(arguments, cancellation.Token);
    }
    if (command is "host" or "client" or "preflight")
    {
        await TelemetrySetup.EnsureInstalledForMatchAsync(arguments, cancellation.Token);
    }
    var reportPath = ResolveNewOutput(arguments.GetValueOrDefault("report"),
        $"FPVChaseAndTag-PrivateMatch-{args[0]}-{DateTime.UtcNow:yyyyMMdd-HHmmss}.json");
    PrivateMatchReport report;
    var connectionProbe = false;
    switch (command)
    {
        case "host":
            report = await RunHostAsync(arguments, cancellation.Token);
            break;
        case "client":
            report = await RunClientAsync(arguments, cancellation.Token);
            break;
        case "connection-host":
            connectionProbe = true;
            report = await RunConnectionHostAsync(arguments, cancellation.Token);
            break;
        case "connection-client":
            connectionProbe = true;
            report = await RunConnectionClientAsync(arguments, cancellation.Token);
            break;
        case "preflight":
            return await RunPreflightAsync(cancellation.Token);
        default:
            PrintUsage();
            return 2;
    }

    await File.WriteAllTextAsync(reportPath, report.ToJson(), cancellation.Token);
    Console.WriteLine($"RESULT={report.Outcome}");
    Console.WriteLine($"FAILURE={report.FailureCode ?? "none"}");
    Console.WriteLine($"PATH={report.ConnectionPath}");
    Console.WriteLine("REPORT_EXPORTED");
    if (connectionProbe)
    {
        var probePassed = report.Outcome == "cancelled" &&
            report.PeerAuthenticated &&
            report.EncryptionVerified &&
            report.ClockSamples >= 4 &&
            report.AuthoritativeStates > 0;
        Console.WriteLine($"CONNECTION_PROBE={(probePassed ? "passed" : "failed")}");
        return probePassed ? 0 : 1;
    }
    return report.Outcome == "passed" ? 0 : 1;
}
catch (OperationCanceledException)
{
    Console.Error.WriteLine("FAILURE=cancelled-or-timeout");
    return 1;
}
catch (Exception exception)
{
    Console.Error.WriteLine($"FAILURE={SafeFailure(exception)}");
    Console.Error.WriteLine($"FAILURE_TYPE={exception.GetType().Name}");
    if (exception.InnerException is { } inner)
    {
        Console.Error.WriteLine($"FAILURE_INNER_TYPE={inner.GetType().Name}");
    }
    return 1;
}

static async Task<PrivateMatchReport> RunHostAsync(
    Dictionary<string, string> arguments,
    CancellationToken cancellationToken)
{
    var endpointText = arguments.GetValueOrDefault("endpoint") ??
        Environment.GetEnvironmentVariable("FPVCT_SIGNALING_ENDPOINT");
    if (!Uri.TryCreate(endpointText, UriKind.Absolute, out var endpoint) || endpoint.Scheme != Uri.UriSchemeHttps ||
        !string.IsNullOrEmpty(endpoint.UserInfo) || !string.IsNullOrEmpty(endpoint.Query) || !string.IsNullOrEmpty(endpoint.Fragment))
    {
        throw new ArgumentException("invalid-endpoint");
    }
    var creationKey = Environment.GetEnvironmentVariable("FPVCT_SIGNALING_CREATION_KEY");
    if (string.IsNullOrEmpty(creationKey))
    {
        Console.Write("Organizer key: ");
        creationKey = ReadSecret();
    }
    if (creationKey.Length < 32)
    {
        throw new ArgumentException("invalid-organizer-key");
    }

    var durationMinutes = GetInt(arguments, "duration-minutes", 10, 1, 60);
    var options = new ChaseAndTagRules
    {
        CaptureRadiusMeters = GetFloat(arguments, "capture-meters", 1f, 0.25f, 25f),
        RecaptureProtection = TimeSpan.FromSeconds(GetInt(arguments, "protection-seconds", 3, 0, 30)),
        RearmDistanceMeters = GetFloat(arguments, "rearm-meters", 2f, 0.5f, 100f),
        InitialCountdown = TimeSpan.FromSeconds(GetInt(arguments, "countdown-seconds", 5, 0, 30)),
        MatchDuration = TimeSpan.FromMinutes(durationMinutes),
        MaximumPlayers = 2,
    };
    options.Validate();
    var name = ValidateName(arguments.GetValueOrDefault("name", "Host"));
    var invitationPath = ResolveNewOutput(arguments.GetValueOrDefault("invite-out"), "FPVChaseAndTag-PrivateMatch.invite");
    var progress = new Progress<PrivateMatchProgress>(item => Console.WriteLine($"STATUS={item.Detail}"));
    await using var host = await PrivateMatchHostSession.CreateAsync(
        endpoint,
        creationKey,
        name,
        options,
        arguments.GetValueOrDefault("hunter", PrivateMatchOptions.HostParticipantId).ToUpperInvariant(),
        AssistedTransportOptions.InternetDirectOnly,
        progress: progress,
        cancellationToken: cancellationToken);
    creationKey = string.Empty;
    await File.WriteAllTextAsync(invitationPath, host.InvitationCode, cancellationToken);
    Console.WriteLine("INVITATION_READY");
    Console.WriteLine("Send the .invite file privately, then delete both copies after the test.");
    return await host.RunAsync(new UncrashedTelemetryProvider(), cancellationToken);
}

static async Task<PrivateMatchReport> RunClientAsync(
    Dictionary<string, string> arguments,
    CancellationToken cancellationToken)
{
    if (!arguments.TryGetValue("invite", out var invitationPath))
    {
        throw new ArgumentException("missing-invitation-file");
    }
    var fullPath = Path.GetFullPath(invitationPath);
    var info = new FileInfo(fullPath);
    if (!info.Exists || info.Length is <= 0 or > PrivateMatchInvitationCode.MaximumCodeCharacters * 4)
    {
        throw new ArgumentException("invalid-invitation-file");
    }
    var invitation = await File.ReadAllTextAsync(fullPath, cancellationToken);
    var name = ValidateName(arguments.GetValueOrDefault("name", "Friend"));
    var progress = new Progress<PrivateMatchProgress>(item => Console.WriteLine($"STATUS={item.Detail}"));
    return await PrivateMatchClientSession.RunAsync(
        invitation,
        name,
        new UncrashedTelemetryProvider(),
        progress: progress,
        cancellationToken: cancellationToken);
}

static async Task<PrivateMatchReport> RunConnectionHostAsync(
    Dictionary<string, string> arguments,
    CancellationToken cancellationToken)
{
    Console.WriteLine("SIMULATION / DEMO CONNECTION PROBE — NO GAME DATA");
    var endpoint = ResolveEndpoint(arguments);
    var allowInsecureLoopback = endpoint.Scheme == Uri.UriSchemeHttp;
    var invitationPath = ResolveNewOutput(
        arguments.GetValueOrDefault("invite-out"),
        "FPVChaseAndTag-ConnectionProbe.invite");
    var progress = new Progress<PrivateMatchProgress>(item => Console.WriteLine($"STATUS={item.Detail}"));
    var control = new PrivateMatchSessionControl { KeepConnectionOpenAfterMatch = true };
    await using var host = await PrivateMatchHostSession.CreateAsync(
        endpoint,
        "Connection Probe Host",
        new ChaseAndTagRules { MaximumPlayers = 2 },
        PrivateMatchOptions.HostParticipantId,
        AssistedTransportOptions.InternetDirectOnly,
        allowInsecureLoopback: allowInsecureLoopback,
        progress: progress,
        cancellationToken: cancellationToken);
    await File.WriteAllTextAsync(invitationPath, host.InvitationCode, cancellationToken);
    Console.WriteLine("INVITATION_READY");
    using var probeCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
    probeCancellation.CancelAfter(TimeSpan.FromSeconds(GetInt(arguments, "duration-seconds", 12, 5, 120)));
    return await host.RunAsync(CreateEmptyRealProvider(), control, probeCancellation.Token);
}

static async Task<PrivateMatchReport> RunConnectionClientAsync(
    Dictionary<string, string> arguments,
    CancellationToken cancellationToken)
{
    Console.WriteLine("SIMULATION / DEMO CONNECTION PROBE — NO GAME DATA");
    if (!arguments.TryGetValue("invite", out var invitationPath))
    {
        throw new ArgumentException("missing-invitation-file");
    }
    var fullPath = Path.GetFullPath(invitationPath);
    var info = new FileInfo(fullPath);
    if (!info.Exists || info.Length is <= 0 or > PrivateMatchInvitationCode.MaximumCodeCharacters * 4)
    {
        throw new ArgumentException("invalid-invitation-file");
    }
    var invitation = await File.ReadAllTextAsync(fullPath, cancellationToken);
    var progress = new Progress<PrivateMatchProgress>(item => Console.WriteLine($"STATUS={item.Detail}"));
    var control = new PrivateMatchSessionControl { KeepConnectionOpenAfterMatch = true };
    using var probeCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
    probeCancellation.CancelAfter(TimeSpan.FromSeconds(GetInt(arguments, "duration-seconds", 10, 5, 120)));
    return await PrivateMatchClientSession.RunAsync(
        invitation,
        "Connection Probe Client",
        CreateEmptyRealProvider(),
        allowInsecureLoopback: arguments.GetValueOrDefault("allow-insecure-loopback") == "true",
        progress: progress,
        control: control,
        cancellationToken: probeCancellation.Token);
}

static async Task<int> RunGroupRoomProbeAsync(
    Dictionary<string, string> arguments,
    CancellationToken cancellationToken)
{
    Console.WriteLine("SIMULATION / DEMO GROUP ROOM PROBE — NO GAME DATA");
    var endpoint = ResolveEndpoint(arguments);
    if (endpoint.Scheme != Uri.UriSchemeHttps)
    {
        throw new ArgumentException("invalid-endpoint");
    }

    var maximumPlayers = GetInt(arguments, "players", 8, 2, 8);
    await using var host = await PrivateMatchGroupHostCoordinator.CreateAsync(
        endpoint,
        "Group Room Probe",
        maximumPlayers,
        new ChaseAndTagRules { MaximumPlayers = maximumPlayers },
        PrivateMatchOptions.RandomHunterId,
        AssistedTransportOptions.InternetDirectOnly,
        cancellationToken: cancellationToken);

    var expectedSlots = maximumPlayers - 1;
    if (host.InvitationSlots.Count != expectedSlots ||
        host.InvitationSlots.Select(slot => slot.ParticipantId).Distinct(StringComparer.Ordinal).Count() != expectedSlots ||
        host.InvitationSlots.Any(slot => string.IsNullOrWhiteSpace(slot.InvitationCode)))
    {
        throw new InvalidOperationException("group-room-invalid");
    }

    Console.WriteLine("GROUP_ROOM_CREATE=passed");
    Console.WriteLine($"PLAYER_CAPACITY={maximumPlayers}");
    Console.WriteLine($"INVITATION_SLOT_COUNT={expectedSlots}");
    return 0;
}

static Uri ResolveEndpoint(Dictionary<string, string> arguments)
{
    var endpointText = arguments.GetValueOrDefault("endpoint") ??
        Environment.GetEnvironmentVariable("FPVCT_SIGNALING_ENDPOINT");
    if (!Uri.TryCreate(endpointText, UriKind.Absolute, out var endpoint) ||
        !(endpoint.Scheme == Uri.UriSchemeHttps ||
          endpoint.Scheme == Uri.UriSchemeHttp &&
          System.Net.IPAddress.TryParse(endpoint.Host, out var address) &&
          System.Net.IPAddress.IsLoopback(address)) ||
        !string.IsNullOrEmpty(endpoint.UserInfo) || !string.IsNullOrEmpty(endpoint.Query) || !string.IsNullOrEmpty(endpoint.Fragment))
    {
        throw new ArgumentException("invalid-endpoint");
    }
    return endpoint;
}

static UncrashedTelemetryProvider CreateEmptyRealProvider() =>
    new(Path.Combine(Path.GetTempPath(), "FPVChaseAndTag", "connection-probe", Guid.NewGuid().ToString("N") + ".bin"));

static async Task<int> RunPreflightAsync(CancellationToken cancellationToken)
{
    var provider = new UncrashedTelemetryProvider();
    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
    timeout.CancelAfter(TimeSpan.FromMinutes(3));
    try
    {
        await foreach (var sample in provider.ReadAllAsync(timeout.Token))
        {
            if (!sample.IsSimulation && sample.PositionValid && !string.IsNullOrWhiteSpace(sample.MapId))
            {
                Console.WriteLine("PREFLIGHT=real-telemetry-ready");
                Console.WriteLine($"MAP_FINGERPRINT={PrivateMatchReport.FingerprintMap(sample.MapId)}");
                return 0;
            }
        }
    }
    catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
    {
    }
    Console.Error.WriteLine("PREFLIGHT=real-telemetry-unavailable");
    return 1;
}

static Dictionary<string, string> ParseArguments(string[] arguments)
{
    var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    for (var index = 0; index < arguments.Length; index += 2)
    {
        if (!arguments[index].StartsWith("--", StringComparison.Ordinal) || index + 1 >= arguments.Length)
        {
            throw new ArgumentException("invalid-arguments");
        }
        var key = arguments[index][2..];
        if (key.Length == 0 || !result.TryAdd(key, arguments[index + 1]))
        {
            throw new ArgumentException("invalid-arguments");
        }
    }
    return result;
}

static int GetInt(Dictionary<string, string> values, string key, int fallback, int minimum, int maximum)
{
    if (!values.TryGetValue(key, out var text))
    {
        return fallback;
    }
    if (!int.TryParse(text, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var value) ||
        value < minimum || value > maximum)
    {
        throw new ArgumentException($"invalid-{key}");
    }
    return value;
}

static float GetFloat(Dictionary<string, string> values, string key, float fallback, float minimum, float maximum)
{
    if (!values.TryGetValue(key, out var text))
    {
        return fallback;
    }
    if (!float.TryParse(text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var value) ||
        !float.IsFinite(value) || value < minimum || value > maximum)
    {
        throw new ArgumentException($"invalid-{key}");
    }
    return value;
}

static string ValidateName(string value)
{
    var trimmed = value.Trim();
    if (trimmed.Length is < 1 or > 64 || trimmed.Any(char.IsControl))
    {
        throw new ArgumentException("invalid-name");
    }
    return trimmed;
}

static string ResolveNewOutput(string? requested, string defaultName)
{
    var fullPath = Path.GetFullPath(string.IsNullOrWhiteSpace(requested) ? defaultName : requested);
    if (File.Exists(fullPath) || Directory.Exists(fullPath))
    {
        throw new IOException("output-already-exists");
    }
    var parent = Path.GetDirectoryName(fullPath) ?? throw new IOException("invalid-output-path");
    Directory.CreateDirectory(parent);
    return fullPath;
}

static string ReadSecret()
{
    var characters = new List<char>(128);
    while (true)
    {
        var key = Console.ReadKey(intercept: true);
        if (key.Key == ConsoleKey.Enter)
        {
            Console.WriteLine();
            return new string(characters.ToArray());
        }
        if (key.Key == ConsoleKey.Backspace && characters.Count > 0)
        {
            characters.RemoveAt(characters.Count - 1);
            continue;
        }
        if (!char.IsControl(key.KeyChar) && characters.Count < 256)
        {
            characters.Add(key.KeyChar);
        }
    }
}

static string SafeFailure(Exception exception) => exception switch
{
    ArgumentException => "invalid-input",
    FormatException => "invalid-invitation",
    IOException => "file-operation-failed",
    UnauthorizedAccessException => "file-access-denied",
    CryptographicException => "security-validation-failed",
    InvalidOperationException operation => SafeOperationFailure(operation.Message),
    _ => "private-match-test-failed",
};

static string SafeOperationFailure(string message) =>
    message.Length is >= 1 and <= 80 && message.All(character =>
        character is >= 'a' and <= 'z' or >= '0' and <= '9' or '-')
        ? message
        : "setup-or-state-validation-failed";

static void PrintUsage()
{
    Console.WriteLine("  FPVChaseAndTag-PrivateMatchTest.exe status");
    Console.WriteLine("  FPVChaseAndTag-PrivateMatchTest.exe setup [--game-dir <audited-binary-directory>]");
    Console.WriteLine("  FPVChaseAndTag-PrivateMatchTest.exe remove");
    Console.WriteLine("Close Uncrashed before setup or removal. Both require local consent.");
    Console.WriteLine("Setup downloads UE4SS 3.0.1 from GitHub if a verified archive is unavailable.");
    Console.WriteLine("Host, client and preflight can install telemetry or launch the game and are outside the approved scope.");
    Console.WriteLine();
    Console.WriteLine("SIMULATION / DEMO — network probes without game data");
    Console.WriteLine("  connection-host --endpoint <https-origin> --invite-out probe.invite --report host.json");
    Console.WriteLine("  connection-client --invite probe.invite --report client.json");
    Console.WriteLine("  group-room-probe --endpoint <https-origin> --players 8");
    Console.WriteLine("Probe hosts require --endpoint or FPVCT_SIGNALING_ENDPOINT. Only connection-host permits HTTP on numeric loopback.");
    Console.WriteLine("The probe client uses the invitation. Keep invitations and credentials private.");
}
