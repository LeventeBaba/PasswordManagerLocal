using System.Security.Cryptography;

namespace PasswordManagerLocal.Common.Backend.Models.Encrypted;

internal sealed record EncryptedBundle(byte[] Root, byte[]? General, byte[]? Passwords, byte[]? Devices)
{
    public void Clear()
    {
        CryptographicOperations.ZeroMemory(Root);
        if (General is not null)
            CryptographicOperations.ZeroMemory(General);
        if (Passwords is not null)
            CryptographicOperations.ZeroMemory(Passwords);
        if (Devices is not null)
            CryptographicOperations.ZeroMemory(Devices);
    }
}
