using System.Security.Cryptography;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Threading;

namespace PasswordManagerLocal.Common.Frontend.Services.Platform;

public sealed class QrImagePickerService
{
    private WeakReference<TopLevel>? _activeTopLevel;
    private readonly CancellationToken _lifetime;

    public QrImagePickerService(CancellationToken lifetime = default) => _lifetime = lifetime;




    public void SetActiveTopLevel(TopLevel? topLevel)
    {
        _activeTopLevel = topLevel is null ? null : new WeakReference<TopLevel>(topLevel);
    }


    public Task<byte[]?> PickImageBytesAsync(string title, CancellationToken cancellationToken = default) =>
        RunOnUiThreadAsync(ct => PickImageBytesOnUiThreadAsync(title, ct), cancellationToken);


    public Task<bool> SavePngAsync(
        string title, string suggestedName, Func<Bitmap?> getCurrentImage, CancellationToken cancellationToken = default) =>
        RunOnUiThreadAsync(ct => SavePngOnUiThreadAsync(title, suggestedName, getCurrentImage, ct), cancellationToken);


    private async Task<T> RunOnUiThreadAsync<T>(Func<CancellationToken, Task<T>> operation, CancellationToken cancellationToken)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _lifetime);
        var ct = linked.Token;
        ct.ThrowIfCancellationRequested();
        if (Dispatcher.UIThread.CheckAccess())
            return await operation(ct);

        return await Dispatcher.UIThread.InvokeAsync(async () => await operation(ct));
    }


    private async Task<byte[]?> PickImageBytesOnUiThreadAsync(string title, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var topLevel = GetTopLevel();
        var storageProvider = topLevel?.StorageProvider;

        if (storageProvider?.CanOpen != true)
        {
            return null;
        }

        var files = await storageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = title,
            AllowMultiple = false,
            FileTypeFilter = [FilePickerFileTypes.ImageAll]
        });

        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            var file = files.FirstOrDefault();
            if (file is null)
            {
                return null;
            }

            await using var input = await file.OpenReadAsync();
            using var output = new MemoryStream();
            await input.CopyToAsync(output, cancellationToken);
            return output.ToArray();
        }
        finally
        {
            foreach (var file in files)
                file.Dispose();
        }
    }


    private async Task<bool> SavePngOnUiThreadAsync(
        string title, string suggestedName, Func<Bitmap?> getCurrentImage, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (getCurrentImage() is not { } image)
            return false;

        var topLevel = GetTopLevel();
        var storage = topLevel?.StorageProvider;
        if (storage?.CanSave != true)
            throw new InvalidOperationException("The QR image save picker is unavailable.");

        using var file = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = title,
            SuggestedFileName = suggestedName,
            DefaultExtension = "png",
            FileTypeChoices = [FilePickerFileTypes.ImagePng],
            ShowOverwritePrompt = true
        });

        ct.ThrowIfCancellationRequested();
        // The enrollment can expire or the UI can detach while the system picker is open.
        if (file is null || !ReferenceEquals(topLevel, GetTopLevel()) || !ReferenceEquals(image, getCurrentImage()))
            return false;

        using var png = new MemoryStream();
        try
        {
            image.Save(png, PngBitmapEncoderOptions.Default);
            png.Position = 0;
            await using var output = await file.OpenWriteAsync();
            ct.ThrowIfCancellationRequested();
            if (!ReferenceEquals(topLevel, GetTopLevel()) || !ReferenceEquals(image, getCurrentImage()))
                return false;

            // Finish this small write once it has been approved so cancellation
            // during the write does not leave a partially encoded image.
            await png.CopyToAsync(output);
            return true;
        }
        finally
        {
            if (png.TryGetBuffer(out var buffer))
                CryptographicOperations.ZeroMemory(buffer.AsSpan());
        }
    }


    private TopLevel? GetTopLevel()
    {
        if (_activeTopLevel?.TryGetTarget(out var activeTopLevel) == true)
        {
            return activeTopLevel;
        }

        return null;
    }
}
