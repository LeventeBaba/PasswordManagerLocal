namespace PasswordManagerLocal.Common.Backend.Persistence;

internal sealed class AppDatabaseTransactionLease : IDisposable
{
    private readonly string _databaseKey;
    private int _disposed;

    public AppDatabaseTransactionLease(string databaseKey) => _databaseKey = databaseKey;




    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 0)
            AppDatabaseTransactionRegistry.Exit(_databaseKey);
    }
}
