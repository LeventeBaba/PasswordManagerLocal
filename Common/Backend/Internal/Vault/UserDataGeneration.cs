using PasswordManagerLocal.Common.Backend.Models;
using PasswordManagerLocal.Common.Backend.Security;

namespace PasswordManagerLocal.Common.Backend.Internal.Vault;

internal static class UserDataGeneration
{
    public static byte[] Capture(User user) => Hashing.SHA256Hash(hash =>
    {
        hash.Write(user.UId);
        hash.Write(user.KeyEpoch);
        hash.Write(user.MembershipEpoch);
        hash.WriteBytes(user.IntegrityHash); // Includes canonical metadata as well as encrypted blobs.
        hash.WriteBytes(user.EncryptedPayload);
        hash.WriteBytes(user.EncryptedGeneralUserDataPayload);
        hash.WriteBytes(user.EncryptedUserPasswordsDataPayload);
        hash.WriteBytes(user.EncryptedUserDevicesDataPayload);
    });
}
