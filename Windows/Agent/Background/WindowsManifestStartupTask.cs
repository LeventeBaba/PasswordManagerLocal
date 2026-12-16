#if PML_WINDOWS_STORE
using global::Windows.ApplicationModel;
using PasswordManagerLocal.Windows.Agent.Abstractions.Background;

namespace PasswordManagerLocal.Windows.Agent.Background;

public sealed class WindowsManifestStartupTask : IWindowsStartupTask
{
    public const string TaskId = "PasswordManagerLocalBackgroundSync";

    public async Task<WindowsStartupTaskState> ReadAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var task = await StartupTask.GetAsync(TaskId);
        cancellationToken.ThrowIfCancellationRequested();
        return ConvertState(task.State);
    }


    public async Task<WindowsStartupTaskState> RequestEnableAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var task = await StartupTask.GetAsync(TaskId);
        cancellationToken.ThrowIfCancellationRequested();
        return ConvertState(await task.RequestEnableAsync());
    }


    public async Task DisableAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var task = await StartupTask.GetAsync(TaskId);
        cancellationToken.ThrowIfCancellationRequested();
        task.Disable();
    }


    private static WindowsStartupTaskState ConvertState(StartupTaskState state) => state switch
    {
        StartupTaskState.Disabled => WindowsStartupTaskState.Disabled,
        StartupTaskState.DisabledByUser => WindowsStartupTaskState.DisabledByUser,
        StartupTaskState.Enabled => WindowsStartupTaskState.Enabled,
        StartupTaskState.DisabledByPolicy => WindowsStartupTaskState.DisabledByPolicy,
        StartupTaskState.EnabledByPolicy => WindowsStartupTaskState.EnabledByPolicy,
        _ => throw new InvalidDataException("Windows returned an unknown startup task state.")
    };
}
#endif
