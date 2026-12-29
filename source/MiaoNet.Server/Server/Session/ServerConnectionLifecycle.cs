namespace MiaoNet.Server;

internal readonly record struct ConnectionRun(Task ProcessingStopped, Task Completion);

internal sealed class ServerConnectionLifecycle
{
    private enum RegistrationState
    {
        Unregistered,
        Registered,
        RemovalFailed,
        Removed
    }

    private readonly Action unregisterPlayer;
    private readonly Action releaseReservation;
    private RegistrationState state;
    private bool finished;

    public ServerConnectionLifecycle(Action unregisterPlayer, Action releaseReservation)
    {
        this.unregisterPlayer = unregisterPlayer;
        this.releaseReservation = releaseReservation;
    }

    public void MarkRegistered() => state = RegistrationState.Registered;

    public async Task RunAsync(ConnectionRun run)
    {
        try
        {
            await run.ProcessingStopped;
        }
        finally
        {
            try
            {
                Unregister();
            }
            finally
            {
                await run.Completion;
            }
        }
    }

    public void Finish()
    {
        if (finished)
            return;
        finished = true;

        try
        {
            Unregister();
        }
        finally
        {
            if (state is RegistrationState.Unregistered or RegistrationState.Removed)
                releaseReservation();
        }
    }

    private void Unregister()
    {
        if (state != RegistrationState.Registered)
            return;

        // A failed removal can be partial; it cannot safely be retried.
        state = RegistrationState.RemovalFailed;
        unregisterPlayer();
        state = RegistrationState.Removed;
    }
}
