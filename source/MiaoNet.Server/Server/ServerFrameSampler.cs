using MiaoNet.Shared;
using Microsoft.Extensions.Hosting;

namespace MiaoNet.Server;

internal sealed class ServerFrameSampler : BackgroundService
{
    private readonly ServerState state;
    private readonly ServerFrameDistributor distributor;
    private readonly PeriodicTimer timer;

    public ServerFrameSampler(ServerState state, ServerFrameDistributor distributor, TimeProvider? timeProvider = null)
    {
        this.state = state;
        this.distributor = distributor;
        using var stateLock = state.StateLock.AcquireWriteLock();
        timer = new(TimeSpan.FromMilliseconds(state.SampleMilliseconds), timeProvider ?? TimeProvider.System);
        state.CrossRoomTickRateChanged += UpdatePeriod;
    }

    private void UpdatePeriod()
        => timer.Period = TimeSpan.FromMilliseconds(state.SampleMilliseconds);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (await timer.WaitForNextTickAsync(stoppingToken))
            distributor.FlushPending();
    }

    public override void Dispose()
    {
        using (state.StateLock.AcquireWriteLock())
            state.CrossRoomTickRateChanged -= UpdatePeriod;
        timer.Dispose();
        base.Dispose();
    }
}
