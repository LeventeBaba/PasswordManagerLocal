namespace PasswordManagerLocal.Common.Frontend.Abstractions.Platform;

public interface IClipboardWriter
{
    Task<bool> TrySetTextAsync(string text);
}
