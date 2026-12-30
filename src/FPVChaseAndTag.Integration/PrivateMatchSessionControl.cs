using System.Threading;
using System.Threading.Channels;
using FPVChaseAndTag.Core.Gameplay;
using FPVChaseAndTag.Networking.Protocol;

namespace FPVChaseAndTag.Integration;

public sealed record LocalDroneProfile(
    string DroneId,
    string DisplayName,
    uint ProfileGeneration,
    byte[]? ThumbnailPng,
    string? ThumbnailSha256)
{
    internal bool HasIdentity => DroneId.Length > 0;
}

/// <summary>
/// Thread-safe user intent shared by a desktop lobby and the private-match loop.
/// Network state and telemetry validity remain authoritative inside the runtime.
/// </summary>
public sealed class PrivateMatchSessionControl
{
    private int _isReady;
    private int _startRequested;
    private int _finishRequested;
    private int _rematchRequested;
    private int _keepConnectionOpenAfterMatch;
    private int _rematchAutoReturnSeconds = 10;
    private ChaseAndTagRules? _rules;
    private string _initialHunterId = PrivateMatchOptions.ClientParticipantId;
    private readonly object _droneProfileGate = new();
    private LocalDroneProfile? _localDroneProfile;
    private (uint Epoch, uint Generation)? _localDroneProfileSource;
    private long _localDroneProfileRevision;
    private readonly Channel<bool> _activity = Channel.CreateBounded<bool>(new BoundedChannelOptions(1)
    {
        AllowSynchronousContinuations = false,
        FullMode = BoundedChannelFullMode.Wait,
        SingleReader = true,
        SingleWriter = false,
    });

    public bool IsReady
    {
        get => Volatile.Read(ref _isReady) != 0;
        set
        {
            if (Interlocked.Exchange(ref _isReady, value ? 1 : 0) != (value ? 1 : 0))
            {
                NotifyActivity();
            }
        }
    }

    public bool StartRequested => Volatile.Read(ref _startRequested) != 0;

    public bool FinishRequested => Volatile.Read(ref _finishRequested) != 0;

    public bool RematchRequested => Volatile.Read(ref _rematchRequested) != 0;

    /// <summary>
    /// Publishes a profile for the given telemetry epoch and generation. The
    /// room owns its generation so that a game restart cannot roll it back.
    /// </summary>
    public void SetLocalDroneProfile(
        string droneId,
        string displayName,
        uint profileGeneration,
        byte[]? thumbnailPng = null,
        string? thumbnailSha256 = null,
        uint sourceEpoch = 0)
    {
        if (thumbnailPng is { Length: > DroneProfilePayload.MaximumThumbnailBytes })
        {
            throw new ArgumentException("The drone thumbnail is too large.", nameof(thumbnailPng));
        }
        var candidateBytes = thumbnailPng?.ToArray();
        var candidate = new DroneProfileUpdateMessage(
            new string('0', 32),
            "LOCAL",
            droneId,
            displayName,
            profileGeneration,
            candidateBytes,
            thumbnailSha256);
        byte[] encoded;
        try
        {
            encoded = ProtocolCodec.Encode(candidate, 1, ProtocolChannel.ReliableControl);
        }
        catch (InvalidOperationException exception)
        {
            throw new ArgumentException("The drone profile is too large.", nameof(thumbnailPng), exception);
        }
        if (!candidate.HasIdentity || !ProtocolCodec.TryDecode(encoded, out _, out _))
        {
            throw new ArgumentException("Invalid drone identity or thumbnail.", nameof(droneId));
        }

        lock (_droneProfileGate)
        {
            var source = (Epoch: sourceEpoch, Generation: profileGeneration);
            var generation = checked((_localDroneProfile?.ProfileGeneration ?? 0) + 1);
            if (_localDroneProfileSource == source)
            {
                var current = _localDroneProfile!;
                if (!string.Equals(current.DroneId, droneId, StringComparison.Ordinal) ||
                    !string.Equals(current.DisplayName, displayName, StringComparison.Ordinal) ||
                    candidateBytes is null ||
                    string.Equals(current.ThumbnailSha256, thumbnailSha256, StringComparison.Ordinal))
                {
                    return;
                }
                // A first image enriches the identity. An approved replacement
                // is a new state rather than a contradictory same-generation image.
                if (current.ThumbnailPng is null)
                {
                    generation = current.ProfileGeneration;
                }
            }
            else if (_localDroneProfileSource is { } previous && previous.Epoch == source.Epoch &&
                     unchecked((int)(source.Generation - previous.Generation)) <= 0)
            {
                return;
            }

            _localDroneProfile = new LocalDroneProfile(
                droneId,
                displayName,
                generation,
                candidateBytes,
                thumbnailSha256);
            _localDroneProfileSource = source;
            _localDroneProfileRevision = checked(_localDroneProfileRevision + 1);
        }
        NotifyActivity();
    }

    public void ClearLocalDroneProfile()
    {
        lock (_droneProfileGate)
        {
            if (_localDroneProfile is not { HasIdentity: true } current)
            {
                return;
            }
            _localDroneProfile = new LocalDroneProfile(
                string.Empty, string.Empty, checked(current.ProfileGeneration + 1), null, null);
            _localDroneProfileSource = null;
            _localDroneProfileRevision = checked(_localDroneProfileRevision + 1);
        }
        NotifyActivity();
    }

    internal bool TryGetLocalDroneProfileUpdate(
        long knownRevision,
        string sessionId,
        string participantId,
        out long revision,
        out DroneProfileUpdateMessage update)
    {
        lock (_droneProfileGate)
        {
            revision = _localDroneProfileRevision;
            if (revision == knownRevision || _localDroneProfile is not { } profile)
            {
                update = null!;
                return false;
            }

            update = new DroneProfileUpdateMessage(
                sessionId, participantId, profile.DroneId, profile.DisplayName,
                profile.ProfileGeneration, profile.ThumbnailPng?.ToArray(), profile.ThumbnailSha256);
            return true;
        }
    }

    /// <summary>
    /// Keeps the authenticated peer connection alive after the authoritative
    /// match reaches <see cref="MatchPhase.Finished"/>. The default remains
    /// false for command-line and compatibility callers that expect RunAsync
    /// to return as soon as one match completes.
    /// </summary>
    public bool KeepConnectionOpenAfterMatch
    {
        get => Volatile.Read(ref _keepConnectionOpenAfterMatch) != 0;
        set
        {
            if (Interlocked.Exchange(ref _keepConnectionOpenAfterMatch, value ? 1 : 0) != (value ? 1 : 0))
            {
                NotifyActivity();
            }
        }
    }

    public void RequestStart()
    {
        if (Interlocked.Exchange(ref _startRequested, 1) == 0)
        {
            NotifyActivity();
        }
    }

    internal bool CancelStartRequest()
    {
        if (Interlocked.Exchange(ref _startRequested, 0) == 0)
        {
            return false;
        }

        NotifyActivity();
        return true;
    }

    public void RequestFinish()
    {
        if (Interlocked.Exchange(ref _finishRequested, 1) == 0)
        {
            NotifyActivity();
        }
    }

    public void RequestRematch()
    {
        if (Interlocked.Exchange(ref _rematchRequested, 1) == 0)
        {
            NotifyActivity();
        }
    }

    internal bool TryConsumeRematchRequest() => Interlocked.Exchange(ref _rematchRequested, 0) != 0;

    internal void PrepareForRematch()
    {
        Volatile.Write(ref _isReady, 0);
        Interlocked.Exchange(ref _startRequested, 0);
        Interlocked.Exchange(ref _finishRequested, 0);
        Interlocked.Exchange(ref _rematchRequested, 0);
        NotifyActivity();
    }

    public void ConfigureHost(
        ChaseAndTagRules rules,
        string initialHunterId,
        int rematchAutoReturnSeconds = 10)
    {
        ArgumentNullException.ThrowIfNull(rules);
        rules.Validate();
        if (!PrivateMatchOptions.IsValidInitialHunterId(initialHunterId))
        {
            throw new ArgumentException("The initial hunter is invalid.", nameof(initialHunterId));
        }
        if (rematchAutoReturnSeconds is < 5 or > 30)
        {
            throw new ArgumentOutOfRangeException(nameof(rematchAutoReturnSeconds));
        }

        Volatile.Write(ref _rules, rules with { MaximumPlayers = 2 });
        Volatile.Write(ref _initialHunterId, initialHunterId);
        Volatile.Write(ref _rematchAutoReturnSeconds, rematchAutoReturnSeconds);
        NotifyActivity();
    }

    internal void NotifyActivity() => _activity.Writer.TryWrite(true);

    internal async ValueTask WaitForActivityAsync(TimeSpan maximumDelay, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(maximumDelay, TimeSpan.Zero);
        if (_activity.Reader.TryRead(out _))
        {
            return;
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(maximumDelay);
        try
        {
            _ = await _activity.Reader.ReadAsync(timeout.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // The native GNS callback and receive APIs require a bounded poll.
            // Local control and telemetry changes wake the loop immediately;
            // this timeout is only the maximum network callback latency.
        }
    }

    internal (ChaseAndTagRules Rules, string InitialHunterId, int RematchAutoReturnSeconds) GetHostConfiguration(
        ChaseAndTagRules fallbackRules,
        string fallbackInitialHunterId,
        int fallbackRematchAutoReturnSeconds = 10)
    {
        var rules = Volatile.Read(ref _rules) ?? fallbackRules;
        var hunter = Volatile.Read(ref _initialHunterId) ?? fallbackInitialHunterId;
        var autoReturnSeconds = Volatile.Read(ref _rematchAutoReturnSeconds);
        if (autoReturnSeconds is < 5 or > 30)
        {
            autoReturnSeconds = fallbackRematchAutoReturnSeconds;
        }
        return (rules with { MaximumPlayers = 2 }, hunter, autoReturnSeconds);
    }

    internal static PrivateMatchSessionControl CreateAutomaticHost(ChaseAndTagRules rules, string initialHunterId)
    {
        var control = new PrivateMatchSessionControl { IsReady = true };
        control.ConfigureHost(rules, initialHunterId);
        control.RequestStart();
        return control;
    }

    internal static PrivateMatchSessionControl CreateAutomaticClient() => new() { IsReady = true };
}
