namespace PasswordManagerLocal.Common.Core.Abstractions.Preferences;

public interface ISingleUserModePreferenceStore
{
    Task<bool> ReadAsync(CancellationToken cancellationToken = default);


    Task WriteAsync(bool enabled, CancellationToken cancellationToken = default);
}
