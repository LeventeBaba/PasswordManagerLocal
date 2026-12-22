using System.Text.Json;
using PasswordManagerLocal.Common.Core.Abstractions.Preferences;
using PasswordManagerLocal.Common.Core.Constants;

namespace PasswordManagerLocal.Common.Core.Preferences;

public sealed class FileSingleUserModePreferenceStore : ISingleUserModePreferenceStore
{
    private readonly string _directory;
    private readonly string _path;
    private readonly IApplicationPreferencesFileSystem _fileSystem;

    public FileSingleUserModePreferenceStore(
        string applicationDataDirectory,
        IApplicationPreferencesFileSystem? fileSystem = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(applicationDataDirectory);
        _directory = Path.GetFullPath(applicationDataDirectory);
        _path = Path.Combine(_directory, ApplicationFileNames.SingleUserModePreferenceFileName);
        _fileSystem = fileSystem ?? new PhysicalApplicationPreferencesFileSystem();
    }




    public async Task<bool> ReadAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            if (!_fileSystem.FileExists(_path))
                return false;

            await using var fileLock = await _fileSystem.AcquireExclusiveLockAsync(
                _path + ".lock", cancellationToken).ConfigureAwait(false);
            using var document = JsonDocument.Parse(await _fileSystem.ReadAllTextAsync(
                _path, cancellationToken).ConfigureAwait(false));
            var root = document.RootElement;
            return root.ValueKind == JsonValueKind.Object &&
                   root.EnumerateObject().Count() == 2 &&
                   root.TryGetProperty("schemaVersion", out var version) &&
                   version.ValueKind == JsonValueKind.Number &&
                   version.TryGetInt32(out var schemaVersion) && schemaVersion == 1 &&
                   root.TryGetProperty("isEnabled", out var enabled) &&
                   enabled.ValueKind == JsonValueKind.True;
        }
        catch (Exception exception) when (IsReadFailure(exception))
        {
            return false;
        }
    }


    public async Task WriteAsync(bool enabled, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _fileSystem.CreateDirectory(_directory);
        await using var fileLock = await _fileSystem.AcquireExclusiveLockAsync(
            _path + ".lock", cancellationToken).ConfigureAwait(false);
        var temporaryPath = _path + ".tmp";
        _fileSystem.DeleteFile(temporaryPath);

        try
        {
            var json = enabled
                ? """{"schemaVersion":1,"isEnabled":true}"""
                : """{"schemaVersion":1,"isEnabled":false}""";
            await _fileSystem.WriteAllTextAsync(temporaryPath, json, cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            _fileSystem.ReplaceFile(temporaryPath, _path);
        }
        finally
        {
            try { _fileSystem.DeleteFile(temporaryPath); }
            catch (Exception exception) when (IsReadFailure(exception)) { }
        }
    }


    private static bool IsReadFailure(Exception exception) =>
        exception is IOException or UnauthorizedAccessException or System.Security.SecurityException or JsonException;
}
