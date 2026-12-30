using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FPVChaseAndTag.Core.Gameplay;
using FPVChaseAndTag.Networking.Protocol;
using FPVChaseAndTag.Networking.Replication;
using FPVChaseAndTag.Networking.Security;
using FPVChaseAndTag.Networking.Telemetry;
using FPVChaseAndTag.Networking.Testing;
using FPVChaseAndTag.Networking.Timing;
using FPVChaseAndTag.Networking.Transport;
using Valve.Sockets;

partial class Program
{
    static void DirectionAllowlistsAreStrict()
    {
        Assert.False(ProtocolCodec.IsAllowedFromClient(ProtocolMessageType.StateUpdate));
        Assert.False(ProtocolCodec.IsAllowedFromClient(ProtocolMessageType.Challenge));
        Assert.False(ProtocolCodec.IsAllowedFromClient(ProtocolMessageType.StartReadinessProbe));
        Assert.True(ProtocolCodec.IsAllowedFromClient(ProtocolMessageType.StartReadinessAcknowledgement));
        Assert.True(ProtocolCodec.IsAllowedFromClient(ProtocolMessageType.StartScheduleAcknowledgement));
        Assert.False(ProtocolCodec.IsAllowedFromHost(ProtocolMessageType.Telemetry));
        Assert.False(ProtocolCodec.IsAllowedFromHost(ProtocolMessageType.StateAcknowledgement));
        Assert.True(ProtocolCodec.IsAllowedFromHost(ProtocolMessageType.StartReadinessProbe));
        Assert.True(ProtocolCodec.IsAllowedFromHost(ProtocolMessageType.StartSchedule));
    }

    static void ProtocolSequenceGuardRejectsReplay()
    {
        var guard = new ProtocolSequenceGuard();
        Assert.False(guard.TryAccept(ProtocolChannel.ReliableControl, 0));
        Assert.True(guard.TryAccept(ProtocolChannel.ReliableControl, 2));
        Assert.False(guard.TryAccept(ProtocolChannel.ReliableControl, 2));
        Assert.False(guard.TryAccept(ProtocolChannel.ReliableControl, 1));
        Assert.True(guard.TryAccept(ProtocolChannel.ExpiringTelemetry, 1));
        Assert.False(guard.TryAccept(ProtocolChannel.ExpiringTelemetry, 1));
        Assert.True(guard.TryAccept(ProtocolChannel.ExpiringState, 1));
        Assert.False(guard.TryAccept(ProtocolChannel.ExpiringState, 1));
        Assert.True(guard.TryAccept(ProtocolChannel.ExpiringState, 3));
    }

    static void TelemetryReorderingWindowIsBounded()
    {
        var guard = new ProtocolSequenceGuard();
        const ProtocolChannel channel = ProtocolChannel.ExpiringTelemetry;
        Assert.True(guard.TryAccept(channel, 100));
        Assert.Equal(ProtocolSequenceDecision.DropLateTelemetry, guard.CheckAndAdvance(channel, 37));
        Assert.Equal(ProtocolSequenceDecision.Reject, guard.CheckAndAdvance(channel, 37));
        Assert.Equal(ProtocolSequenceDecision.Reject, guard.CheckAndAdvance(channel, 36));
        Assert.Equal(ProtocolSequenceDecision.Reject, guard.CheckAndAdvance(channel, 0));
        Assert.False(guard.TryAccept(channel, 99));
        Assert.True(guard.TryAccept(channel, 101));
        Assert.Equal(ProtocolSequenceDecision.Reject, guard.CheckAndAdvance(channel, 99));
        Assert.Equal(ProtocolSequenceDecision.Reject, guard.CheckAndAdvance(channel, 100));
        Assert.True(guard.TryAccept(channel, ulong.MaxValue));
        Assert.Equal(ProtocolSequenceDecision.DropLateTelemetry, guard.CheckAndAdvance(channel, ulong.MaxValue - 1));
        Assert.False(guard.TryAccept(channel, ulong.MaxValue));
        Assert.False(guard.TryAccept(channel, 1));
        Assert.True(guard.TryAccept(ProtocolChannel.ReliableControl, 10));
        Assert.Equal(ProtocolSequenceDecision.Reject, guard.CheckAndAdvance(ProtocolChannel.ReliableControl, 9));
        Assert.True(guard.TryAccept(ProtocolChannel.ExpiringState, 10));
        Assert.Equal(ProtocolSequenceDecision.Reject, guard.CheckAndAdvance(ProtocolChannel.ExpiringState, 9));
    }

    static void ClockComputesRttAndOffset()
    {
        var clock = new ClockSyncEstimator();
        Assert.True(clock.TryAddSample(1_000, 1_600, 1_700, 1_300, out var sample));
        Assert.Equal(200L, sample.RoundTripMicroseconds);
        Assert.Equal(500L, sample.HostMinusClientMicroseconds);
        Assert.Equal(1_500L, clock.ToHostMicroseconds(1_000));
    }

    static void ClockTryMappingWaitsForAcceptedSample()
    {
        var clock = new ClockSyncEstimator();
        Assert.False(clock.TryToHostMicroseconds(1_000, out var unavailable));
        Assert.Equal(0L, unavailable);
        Assert.False(clock.TryToHostMicroseconds(-1, out var negative));
        Assert.Equal(0L, negative);

        Assert.True(clock.TryAddSample(1_000, 1_600, 1_700, 1_300, out _));
        Assert.True(clock.TryToHostMicroseconds(1_000, out var mapped));
        Assert.Equal(1_500L, mapped);
        Assert.False(clock.TryToHostMicroseconds(long.MaxValue, out var overflow));
        Assert.Equal(0L, overflow);
    }

    static void ClockEstimatorIsBounded()
    {
        var clock = new ClockSyncEstimator();
        for (var index = 0; index < ClockSyncEstimator.MaximumSamples + 4; index++)
        {
            Assert.True(clock.TryAddSample(1_000, 1_500 + index, 1_500 + index, 1_100, out _));
        }

        Assert.Equal(ClockSyncEstimator.MaximumSamples, clock.SampleCount);
    }

    static void ClockRejectsImpossibleSamples()
    {
        var clock = new ClockSyncEstimator();
        Assert.False(clock.TryAddSample(2_000, 1_000, 900, 1_500, out _));
        Assert.False(clock.TryAddSample(1_000, 2_000, 2_000, 7_000_001, out _));
    }

    static void ClockRejectsJitterOutlier()
    {
        var clock = new ClockSyncEstimator();
        for (var index = 0; index < 4; index++)
        {
            Assert.True(clock.TryAddSample(1_000, 1_500, 1_500, 1_100, out _));
        }

        Assert.False(clock.TryAddSample(1_000, 1_500, 1_500, 500_000, out _));
    }

    static void ClockRejectsAbruptMappingShift()
    {
        var clock = new ClockSyncEstimator();
        for (var index = 0; index < 4; index++)
        {
            Assert.True(clock.TryAddSample(1_000 + index, 1_000 + index, 1_000 + index, 1_000 + index, out _));
        }

        // Even a minority of low-RTT asymmetric samples is hostile input. Reject
        // each raw offset before it can accumulate in the bounded window.
        for (var index = 0; index < 4; index++)
        {
            Assert.False(clock.TryAddSample(10_000 + index, 1_010_000 + index, 1_010_000 + index, 10_000 + index, out _));
        }
        Assert.Equal(0L, clock.EstimatedHostMinusClientMicroseconds);
        Assert.Equal(4, clock.SampleCount);
    }

    static void ClockExposesUncertaintyAndFreshness()
    {
        var uplinkFast = new ClockSyncEstimator();
        var downlinkFast = new ClockSyncEstimator();
        for (var index = 0; index < 4; index++)
        {
            var shift = index * 1_000_000L;
            Assert.True(uplinkFast.TryAddSample(
                shift,
                shift + 20_000,
                shift + 20_000,
                shift + 140_000,
                out _));
            Assert.True(downlinkFast.TryAddSample(
                shift,
                shift + 120_000,
                shift + 120_000,
                shift + 140_000,
                out _));
        }

        Assert.Equal(-50_000L, uplinkFast.EstimatedHostMinusClientMicroseconds);
        Assert.Equal(50_000L, downlinkFast.EstimatedHostMinusClientMicroseconds);
        Assert.Equal(70_000L, uplinkFast.LatestOffsetUncertaintyMicroseconds);
        Assert.Equal(70_000L, downlinkFast.LatestOffsetUncertaintyMicroseconds);
        var latestHost = uplinkFast.LatestHostSampleTimestampMicroseconds;
        Assert.Equal(70_000L, uplinkFast.OffsetUncertaintyAtHostTime(latestHost));
        Assert.Equal(70_000L, uplinkFast.OffsetUncertaintyAtHostTime(latestHost - 1));
        Assert.Equal(71_000L, uplinkFast.OffsetUncertaintyAtHostTime(latestHost + 10_000_000));
        Assert.Equal(long.MaxValue, uplinkFast.OffsetUncertaintyAtHostTime(long.MaxValue));
        Assert.True(uplinkFast.IsFreshAtHostTime(latestHost + 30_000_000, 30_000_000));
        Assert.False(uplinkFast.IsFreshAtHostTime(latestHost + 30_000_001, 30_000_000));
    }

    static void ClockRefreshesThroughoutLongMatch()
    {
        var scheduler = new ClockSyncRefreshScheduler();
        var now = 0L;
        var samples = 0;

        for (var index = 0; index < ClockSyncRefreshScheduler.RequiredInitialSamples; index++)
        {
            var request = scheduler.Tick(now, samples);
            Assert.Equal(ClockSyncRefreshAction.SendRequest, request.Action);
            Assert.Equal(request.ClientSendMicroseconds, scheduler.PendingClientSendMicroseconds);
            Assert.Equal(ClockSyncRefreshAction.None, scheduler.Tick(now + 500, samples).Action);
            now += 1_000;
            samples++;
            Assert.True(scheduler.TryComplete(request.ClientSendMicroseconds, now, samples));
        }

        // Ten minutes of monotonic time produces one refresh every ten seconds.
        for (var refresh = 0; refresh < 60; refresh++)
        {
            var beforeDue = now + ClockSyncRefreshScheduler.RefreshIntervalMicroseconds - 1;
            Assert.Equal(ClockSyncRefreshAction.None, scheduler.Tick(beforeDue, samples).Action);
            now = beforeDue + 1;
            var request = scheduler.Tick(now, samples);
            Assert.Equal(ClockSyncRefreshAction.SendRequest, request.Action);
            Assert.Equal(ClockSyncRefreshAction.None, scheduler.Tick(now + 500, samples).Action);
            now += 1_000;
            samples++;
            Assert.True(scheduler.TryComplete(request.ClientSendMicroseconds, now, samples));
        }

        Assert.Equal(null, scheduler.PendingClientSendMicroseconds);
    }

    static void ClockRefreshRetriesAreBounded()
    {
        var initial = new ClockSyncRefreshScheduler();
        var decision = initial.Tick(0, acceptedSampleCount: 0);
        Assert.Equal(ClockSyncRefreshAction.SendRequest, decision.Action);
        for (var attempt = 1; attempt < ClockSyncRefreshScheduler.MaximumAttemptsPerCycle; attempt++)
        {
            decision = initial.Tick(
                attempt * ClockSyncRefreshScheduler.RequestTimeoutMicroseconds,
                acceptedSampleCount: 0);
            Assert.Equal(ClockSyncRefreshAction.SendRequest, decision.Action);
        }
        decision = initial.Tick(
            ClockSyncRefreshScheduler.MaximumAttemptsPerCycle * ClockSyncRefreshScheduler.RequestTimeoutMicroseconds,
            acceptedSampleCount: 0);
        Assert.Equal(ClockSyncRefreshAction.InitialSynchronizationFailed, decision.Action);
        Assert.Equal(null, initial.PendingClientSendMicroseconds);

        var periodic = new ClockSyncRefreshScheduler();
        var first = periodic.Tick(0, acceptedSampleCount: 0);
        Assert.True(periodic.TryComplete(first.ClientSendMicroseconds, 1_000, acceptedSampleCount: 4));
        var due = 1_000 + ClockSyncRefreshScheduler.RefreshIntervalMicroseconds;
        decision = periodic.Tick(due, acceptedSampleCount: 4);
        Assert.Equal(ClockSyncRefreshAction.SendRequest, decision.Action);
        for (var attempt = 1; attempt < ClockSyncRefreshScheduler.MaximumAttemptsPerCycle; attempt++)
        {
            decision = periodic.Tick(
                due + attempt * ClockSyncRefreshScheduler.RequestTimeoutMicroseconds,
                acceptedSampleCount: 4);
            Assert.Equal(ClockSyncRefreshAction.SendRequest, decision.Action);
        }
        var deferredAt = due + ClockSyncRefreshScheduler.MaximumAttemptsPerCycle *
            ClockSyncRefreshScheduler.RequestTimeoutMicroseconds;
        Assert.Equal(ClockSyncRefreshAction.None, periodic.Tick(deferredAt, acceptedSampleCount: 4).Action);
        Assert.Equal(null, periodic.PendingClientSendMicroseconds);
        Assert.Equal(
            ClockSyncRefreshAction.None,
            periodic.Tick(deferredAt + ClockSyncRefreshScheduler.RefreshIntervalMicroseconds - 1, 4).Action);
        Assert.Equal(
            ClockSyncRefreshAction.SendRequest,
            periodic.Tick(deferredAt + ClockSyncRefreshScheduler.RefreshIntervalMicroseconds, 4).Action);
    }

    static void ClockRefreshUsesProcessingTimestamp()
    {
        var scheduler = new ClockSyncRefreshScheduler();
        var estimator = new ClockSyncEstimator();
        var request = scheduler.Tick(1_000, acceptedSampleCount: 0);
        Assert.Equal(ClockSyncRefreshAction.SendRequest, request.Action);

        // The native queue recorded the packet at 1,250, while the managed
        // loop already ticked at 1,500 before dequeuing it.
        Assert.Equal(
            ClockSyncRefreshAction.None,
            scheduler.Tick(1_500, acceptedSampleCount: 0).Action);
        Assert.True(estimator.TryAddSample(
            request.ClientSendMicroseconds,
            hostReceiveMicroseconds: 1_100,
            hostSendMicroseconds: 1_100,
            clientReceiveMicroseconds: 1_250,
            out _));

        // Completion follows processing time, not the older packet-arrival
        // timestamp used by the RTT estimator.
        Assert.True(scheduler.TryComplete(
            request.ClientSendMicroseconds,
            nowMicroseconds: 1_600,
            acceptedSampleCount: estimator.SampleCount));
    }

    static ClockSyncEstimator SynchronizedClock()
    {
        var clock = new ClockSyncEstimator();
        Assert.True(clock.TryAddSample(1_000, 1_500, 1_500, 1_100, out _));
        return clock;
    }

}
