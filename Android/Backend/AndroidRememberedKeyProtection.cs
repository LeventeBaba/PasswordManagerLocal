using System.Buffers.Binary;
using System.Globalization;
using Android.App;
using Android.Content;
using Android.Security.Keystore;
using Java.Security;
using Javax.Crypto;
using Javax.Crypto.Spec;
using PasswordManagerLocal.Common.Backend.Abstractions.Security;
using PasswordManagerLocal.Common.Backend.Constants;
using PasswordManagerLocal.Common.Backend.Exceptions;
using PasswordManagerLocal.Common.Backend.Models;
using PasswordManagerLocal.Common.Backend.Security;
using AndroidBiometricManager = AndroidX.Biometric.BiometricManager;

namespace PasswordManagerLocal.Android.Backend;

internal sealed class AndroidRememberedKeyProtection(Context context, AndroidRememberMePrompt prompt)
    : IRememberedKeyProtection
{
    private const string Provider = "AndroidKeyStore";
    private const string Transformation = "AES/GCM/NoPadding";
    private const int AuthDeviceCredential = 1;
    private const int AuthBiometricStrong = 2;
    private const int BiometricSuccess = 0;
    private const int BiometricNoneEnrolled = 11;
    private const int BiometricNoHardware = 12;
    private const int BiometricUnsupported = -2;
    private const int KeySize = CryptographyConstants.Aes256KeySizeInBytes;

    private readonly SemaphoreSlim _authentication = new(1, 1);


    public RememberedKeyMode GetPreferredMode()
    {
        try
        {
            using var manager = AndroidBiometricManager.From(context);
            if (manager is null)
                return RememberedKeyMode.Unavailable;

            var strong = (int)manager.CanAuthenticate(AndroidRememberMePrompt.BiometricStrong);
            if (strong == BiometricSuccess)
                return RememberedKeyMode.Biometric;

            if (strong is not (BiometricNoneEnrolled or BiometricNoHardware or BiometricUnsupported))
                return RememberedKeyMode.Unavailable;

            if (!OperatingSystem.IsAndroidVersionAtLeast(30))
                return RememberedKeyMode.Compatibility;

            using var keyguard = context.GetSystemService(Context.KeyguardService) as KeyguardManager;
            if (keyguard is null)
                return RememberedKeyMode.Unavailable;
            if (!keyguard.IsDeviceSecure)
                return RememberedKeyMode.Compatibility;

            return (int)manager.CanAuthenticate(AndroidRememberMePrompt.DeviceCredential) == BiometricSuccess
                ? RememberedKeyMode.DeviceCredential
                : RememberedKeyMode.Unavailable;
        }
        catch (Java.Lang.Exception)
        {
            return RememberedKeyMode.Unavailable;
        }
    }


    public async Task<byte[]?> ProtectAsync(User user, RememberedKeyMode mode, byte[] rawKey, CancellationToken ct)
    {
        await _authentication.WaitAsync(ct);
        try
        {
            var alias = GetAlias(user.UId, user.KeyEpoch, mode);
            // A new record always gets a new Keystore key. A cancelled enrollment
            // leaves no reference to this alias in the database.
            using var key = GenerateKey(alias, mode);
            using var cipher = Cipher.GetInstance(Transformation);
            if (key is null || cipher is null)
                return null;

            cipher.Init(CipherMode.EncryptMode, key);
            if (!await prompt.AuthorizeAsync(cipher, mode, ct))
            {
                Retire(user.UId, user.KeyEpoch, mode);
                return null;
            }

            cipher.UpdateAAD(GetContext(user, mode));
            var nonce = cipher.GetIV();
            var ciphertext = cipher.DoFinal(rawKey);
            return nonce is null || ciphertext is null ? null : RememberedKeyBlob.Pack(mode, nonce, ciphertext);
        }
        catch (Java.Lang.Exception)
        {
            return null;
        }
        finally
        {
            _authentication.Release();
        }
    }


    public async Task<byte[]?> UnprotectAsync(User user, byte[] savedKey, CancellationToken ct)
    {
        var mode = RememberedKeyBlob.GetMode(savedKey);
        if (mode is not (RememberedKeyMode.Biometric or RememberedKeyMode.DeviceCredential))
            return null;
        if (savedKey.Length != RememberedKeyBlob.HeaderLength + RememberedKeyBlob.NonceLength +
            RememberedKeyBlob.TagLength + KeySize)
        {
            throw new RememberedKeyInvalidException();
        }

        await _authentication.WaitAsync(ct);
        try
        {
            using var keyguard = context.GetSystemService(Context.KeyguardService) as KeyguardManager;
            if (keyguard is null || keyguard.IsDeviceLocked)
                return null;

            using var store = OpenStore();
            var alias = GetAlias(user.UId, user.KeyEpoch, mode);
            using var key = store.GetKey(alias, null);
            if (key is null)
            {
                if (!store.ContainsAlias(alias))
                    throw new RememberedKeyInvalidException();
                return null;
            }

            using var cipher = Cipher.GetInstance(Transformation);
            if (cipher is null)
                return null;

            var nonce = savedKey.AsSpan(RememberedKeyBlob.HeaderLength, RememberedKeyBlob.NonceLength).ToArray();
            using var parameters = new GCMParameterSpec(RememberedKeyBlob.TagLength * 8, nonce);
            cipher.Init(CipherMode.DecryptMode, key, parameters);
            if (!await prompt.AuthorizeAsync(cipher, mode, ct))
                return null;

            cipher.UpdateAAD(GetContext(user, mode));
            return cipher.DoFinal(savedKey, RememberedKeyBlob.HeaderLength + RememberedKeyBlob.NonceLength,
                KeySize + RememberedKeyBlob.TagLength);
        }
        catch (Java.Lang.Exception ex) when (ex is KeyPermanentlyInvalidatedException or AEADBadTagException)
        {
            throw new RememberedKeyInvalidException(ex);
        }
        catch (Java.Lang.Exception)
        {
            return null;
        }
        finally
        {
            _authentication.Release();
        }
    }


    public bool IsLegacyRecordInvalid(byte[] savedKey, Exception failure)
    {
        if (RememberedKeyBlob.GetMode(savedKey) != RememberedKeyMode.Compatibility)
            return false;

        if (failure.InnerException is AEADBadTagException)
            return true;

        var header = "PMLAKP1"u8;
        if (!savedKey.AsSpan().StartsWith(header))
            return false;

        return savedKey.Length <= header.Length || savedKey[header.Length] == 0 ||
            savedKey.Length != header.Length + 1 + savedKey[header.Length] + KeySize + RememberedKeyBlob.TagLength;
    }


    public void Retire(Guid userId, long keyEpoch, RememberedKeyMode mode)
    {
        try
        {
            using var store = OpenStore();
            store.DeleteEntry(GetAlias(userId, keyEpoch, mode));
        }
        catch (Java.Lang.Exception)
        {
            // The database no longer references this alias. A later enrollment
            // would replace it before making a new record.
        }
    }


    public void ReportDisabled() => prompt.ReportDisabled();


    private static KeyStore OpenStore()
    {
        var store = KeyStore.GetInstance(Provider) ?? throw new Java.Lang.IllegalStateException("Android Keystore is unavailable.");
        store.Load(null);
        return store;
    }


    private static ISecretKey? GenerateKey(string alias, RememberedKeyMode mode)
    {
        using var generator = KeyGenerator.GetInstance(KeyProperties.KeyAlgorithmAes, Provider);
        if (generator is null)
            return null;

        using var builder = new KeyGenParameterSpec.Builder(alias, KeyStorePurpose.Encrypt | KeyStorePurpose.Decrypt);
        builder.SetKeySize(KeySize * 8);
        builder.SetBlockModes(KeyProperties.BlockModeGcm);
        builder.SetEncryptionPaddings(KeyProperties.EncryptionPaddingNone);
        builder.SetUserAuthenticationRequired(true);
        if (OperatingSystem.IsAndroidVersionAtLeast(30))
        {
            builder.SetUserAuthenticationParameters(0,
                mode == RememberedKeyMode.Biometric ? AuthBiometricStrong : AuthDeviceCredential);
        }
        else
        {
            builder.SetUserAuthenticationValidityDurationSeconds(-1);
        }

        if (mode == RememberedKeyMode.Biometric)
            builder.SetInvalidatedByBiometricEnrollment(true);

        using var spec = builder.Build();
        generator.Init(spec);
        return generator.GenerateKey();
    }


    private static string GetAlias(Guid userId, long keyEpoch, RememberedKeyMode mode) =>
        string.Create(CultureInfo.InvariantCulture, $"PasswordManagerLocal.RememberMe.{userId:N}.{keyEpoch}.{(byte)mode}");


    private static byte[] GetContext(User user, RememberedKeyMode mode)
    {
        var data = new byte[25];
        user.UId.TryWriteBytes(data);
        BinaryPrimitives.WriteInt64LittleEndian(data.AsSpan(16), user.KeyEpoch);
        data[24] = (byte)mode;
        return data;
    }
}
