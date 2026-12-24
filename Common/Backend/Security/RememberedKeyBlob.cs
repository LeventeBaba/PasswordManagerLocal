using PasswordManagerLocal.Common.Backend.Models;

namespace PasswordManagerLocal.Common.Backend.Security;

public static class RememberedKeyBlob
{
    private static ReadOnlySpan<byte> Magic => "PMLRM"u8;
    private const byte Version = 1;

    public const int NonceLength = 12;
    public const int TagLength = 16;
    public const int HeaderLength = 7;

    public static RememberedKeyMode GetMode(ReadOnlySpan<byte> blob)
    {
        if (!blob.StartsWith(Magic))
            return RememberedKeyMode.Compatibility;

        if (blob.Length < HeaderLength || blob[Magic.Length] != Version)
            return RememberedKeyMode.Unavailable;

        var mode = (RememberedKeyMode)blob[Magic.Length + 1];
        return mode switch
        {
            RememberedKeyMode.Biometric => RememberedKeyMode.Biometric,
            RememberedKeyMode.DeviceCredential => RememberedKeyMode.DeviceCredential,
            _ => RememberedKeyMode.Unavailable
        };
    }


    public static byte[] Pack(RememberedKeyMode mode, byte[] nonce, byte[] ciphertext)
    {
        if (nonce.Length != NonceLength)
            throw new ArgumentException("Unexpected Remember Me nonce length.", nameof(nonce));

        var blob = new byte[HeaderLength + NonceLength + ciphertext.Length];
        Magic.CopyTo(blob);
        blob[Magic.Length] = Version;
        blob[Magic.Length + 1] = (byte)mode;
        nonce.CopyTo(blob, HeaderLength);
        ciphertext.CopyTo(blob, HeaderLength + NonceLength);
        return blob;
    }
}
