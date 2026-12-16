using PasswordManagerLocal.Windows.Agent.Abstractions.Background;

namespace PasswordManagerLocal.Windows.Agent.Background;

/// <summary>Maps a manifest-declared task to the existing background-sync transaction.</summary>
public sealed class WindowsPackagedStartupRegistration(IWindowsStartupTask task) : IWindowsStartupRegistration
{
    private readonly IWindowsStartupTask _task = task ?? throw new ArgumentNullException(nameof(task));

    public async Task<WindowsStartupRegistrationSnapshot> ReadAsync(CancellationToken cancellationToken = default)
    {
        var state = await _task.ReadAsync(cancellationToken).ConfigureAwait(false);
        return new(true, IsEnabled(state), null) { IsPackageManaged = true, TaskState = state };
    }


    public async Task RestoreAtStartupAsync(CancellationToken cancellationToken = default)
    {
        var state = await _task.ReadAsync(cancellationToken).ConfigureAwait(false);
        if (!IsEnabled(state))
            throw new WindowsStartupTaskUnavailableException(state);
    }


    public async Task RegisterAsync(CancellationToken cancellationToken = default)
    {
        var state = await _task.ReadAsync(cancellationToken).ConfigureAwait(false);
        // Never ask Windows to undo a user or policy decision, even on retry.
        if (state == WindowsStartupTaskState.Disabled)
            state = await _task.RequestEnableAsync(cancellationToken).ConfigureAwait(false);
        if (!IsEnabled(state))
            throw new WindowsStartupTaskUnavailableException(state);
    }


    public async Task UnregisterAsync(CancellationToken cancellationToken = default)
    {
        var state = await _task.ReadAsync(cancellationToken).ConfigureAwait(false);
        if (state == WindowsStartupTaskState.EnabledByPolicy)
            throw new WindowsStartupTaskUnavailableException(state);
        if (state == WindowsStartupTaskState.Enabled)
            await _task.DisableAsync(cancellationToken).ConfigureAwait(false);
    }


    public async Task RestoreAsync(WindowsStartupRegistrationSnapshot snapshot, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        if (!snapshot.IsPackageManaged)
            throw new ArgumentException("A registry snapshot cannot restore a package task.", nameof(snapshot));
        var current = await _task.ReadAsync(cancellationToken).ConfigureAwait(false);
        if (current is WindowsStartupTaskState.DisabledByUser or WindowsStartupTaskState.DisabledByPolicy)
            return;
        if (snapshot.IsRegistered)
            await RegisterAsync(cancellationToken).ConfigureAwait(false);
        else
            await UnregisterAsync(cancellationToken).ConfigureAwait(false);
    }


    private static bool IsEnabled(WindowsStartupTaskState state) =>
        state is WindowsStartupTaskState.Enabled or WindowsStartupTaskState.EnabledByPolicy;
}
