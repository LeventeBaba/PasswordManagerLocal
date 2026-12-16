namespace PasswordManagerLocal.Common.Frontend.Abstractions.Platform;

public interface IEnrollmentQrCodeCameraScanner
{
    bool IsAvailable { get; }

    Task<string?> ScanEnrollmentCodeAsync(
        string? title = null,
        string? description = null,
        CancellationToken cancellationToken = default);
}
