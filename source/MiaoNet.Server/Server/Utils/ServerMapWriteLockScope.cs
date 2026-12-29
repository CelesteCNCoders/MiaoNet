namespace MiaoNet.Server;

/// <summary>
/// Acquires write locks for up to two maps involved in a relocation transaction.
/// The global server state write lock must already be held when this scope is used;
/// map locks are always nested inside it and are never acquired first.
/// </summary>
internal readonly ref struct ServerMapWriteLockScope : IDisposable
{
    private readonly ServerMap? first;
    private readonly ServerMap? second;

    public ServerMapWriteLockScope(ServerMap? first, ServerMap? second = null)
    {
        this.first = first;
        this.second = second is not null && !ReferenceEquals(first, second) ? second : null;
        this.first?.StateLock.EnterWriteLock();
        if (this.second is not null)
        {
            try
            {
                this.second.StateLock.EnterWriteLock();
            }
            catch
            {
                this.first?.StateLock.ExitWriteLock();
                throw;
            }
        }
    }

    public void Dispose()
    {
        second?.StateLock.ExitWriteLock();
        first?.StateLock.ExitWriteLock();
    }
}
