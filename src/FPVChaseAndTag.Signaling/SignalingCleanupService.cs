namespace FPVChaseAndTag.Signaling;

public sealed class SignalingCleanupService(SignalingRoomRegistry registry) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(5));
        while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
        {
            registry.PruneExpired();
        }
    }
}
