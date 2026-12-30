using System.Security.Cryptography;
using System.Diagnostics;
using System.Threading.Channels;
using FPVChaseAndTag.Core.Gameplay;
using FPVChaseAndTag.Networking.Protocol;
using FPVChaseAndTag.Networking.Timing;
using FPVChaseAndTag.Networking.Transport;
using FPVChaseAndTag.Telemetry;

namespace FPVChaseAndTag.Integration;

public sealed partial class PrivateMatchHostSession
{
    internal static void ValidateRealProvider(ITelemetryProvider provider)
    {
        ArgumentNullException.ThrowIfNull(provider);
        if (provider.IsSimulation)
        {
            throw new InvalidOperationException("private-match-real-telemetry-required");
        }
    }

    internal static (Channel<BufferedTelemetrySample> Channel, Task Pump) StartTelemetryPump(
        ITelemetryProvider provider,
        Action notifyActivity,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notifyActivity);
        var channel = Channel.CreateBounded<BufferedTelemetrySample>(new BoundedChannelOptions(4)
        {
            // Backpressure is preferable to an invisible DropOldest. If the
            // producer file advances while the reader is blocked, the provider
            // observes the sequence gap and emits an explicit trajectory Gap.
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = true,
            SingleWriter = true,
        });
        var pump = Task.Run(async () =>
        {
            try
            {
                await foreach (var sample in provider.ReadAllAsync(cancellationToken).ConfigureAwait(false))
                {
                    await channel.Writer.WriteAsync(
                        new BufferedTelemetrySample(sample, Stopwatch.GetTimestamp()),
                        cancellationToken).ConfigureAwait(false);
                    notifyActivity();
                }
                channel.Writer.TryComplete();
                notifyActivity();
            }
            catch (Exception exception)
            {
                channel.Writer.TryComplete(exception);
                notifyActivity();
                throw;
            }
        }, cancellationToken);
        return (channel, pump);
    }

    internal static void ThrowIfPumpFailed(Task pump)
    {
        if (pump.IsFaulted)
        {
            throw new InvalidOperationException("telemetry-provider-failed", pump.Exception?.GetBaseException());
        }
    }


}

internal readonly record struct BufferedTelemetrySample(
    TelemetrySample Sample,
    long BufferedAtStopwatchTimestamp);
