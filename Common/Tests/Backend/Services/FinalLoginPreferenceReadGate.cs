using PasswordManagerLocal.Common.Core.Abstractions.Preferences;

namespace PasswordManagerLocal.Common.Tests.Backend.Services;

internal sealed class FinalLoginPreferenceReadGate : ISingleUserModePreferenceStore
{
    private readonly TaskCompletionSource _finalRead = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _continue = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _reads;

    public Task FinalRead => _finalRead.Task;

    public async Task<bool> ReadAsync(CancellationToken cancellationToken = default)
    {
        if (Interlocked.Increment(ref _reads) == 2)
        {
            _finalRead.TrySetResult();
            await _continue.Task.WaitAsync(cancellationToken);
        }
        return true;
    }


    public Task WriteAsync(bool enabled, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();


    public void Release() => _continue.TrySetResult();
}
