using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Backend.Models.Encrypted;
using PasswordManagerLocal.Common.Backend.Security;
using PasswordManagerLocal.Common.Backend.Utils;
using PasswordManagerLocal.Common.Backend.Internal.Serialization;

namespace PasswordManagerLocal.Common.Tests.Backend.Utils;

[TestClass]
public sealed class UserDataBlobCodecTests
{
    [TestMethod]
    public async Task EncryptBundleAsync_WritesRootAndOnlyTheSelectedChild()
    {
        using var key = EncryptionKey.Create();
        using var bundle = new UserDataBundle();
        UserDataKeyUtil.InitializeUserDataKeys(bundle.UserData);
        bundle.GeneralUserData.FirstName = "Ada";
        var json = BackendJsonSerializerContext.Default;
        var ct = CancellationToken.None;

        var encrypted = await UserDataBlobCodec.EncryptBundleAsync(bundle, key, UserDataBlobKind.General, ct);
        Assert.IsNotNull(encrypted.General);
        Assert.IsNull(encrypted.Passwords);
        Assert.IsNull(encrypted.Devices);

        using var root = await DataCodec.DecryptDecompressDeserializeAsync(encrypted.Root, key, json.UserData, ct: ct);
        Assert.IsNotNull(root);
        Assert.AreEqual(bundle.UserData.UId, root.UId);
        using var child = await UserDataBlobCodec.DecryptChildAsync(encrypted.General, root.GeneralUserDataKey, json.GeneralUserData, ct);
        Assert.AreEqual("Ada", child.FirstName);
    }


    [TestMethod]
    public async Task DecryptAndVerifyChildAsync_ClearsRejectedDataAndPropagatesVerificationFailure()
    {
        using var key = EncryptionKey.Create();
        using var bundle = new UserDataBundle();
        UserDataKeyUtil.InitializeUserDataKeys(bundle.UserData);
        bundle.GeneralUserData.Email = "user@example.test";
        bundle.GeneralUserData.GenerateIntegrityHash();
        var ct = CancellationToken.None;
        var encrypted = await UserDataBlobCodec.EncryptBundleAsync(bundle, key, UserDataBlobKind.General, ct);
        Assert.IsNotNull(encrypted.General);
        var expected = new InvalidDataException("Rejected by the caller's verifier.");
        GeneralUserData? rejected = null;

        var actual = await Assert.ThrowsExactlyAsync<InvalidDataException>(() =>
            UserDataBlobCodec.DecryptAndVerifyChildAsync(
                encrypted.General,
                bundle.UserData.GeneralUserDataKey,
                BackendJsonSerializerContext.Default.GeneralUserData,
                data =>
                {
                    rejected = data;
                    throw expected;
                },
                ct));

        Assert.AreSame(expected, actual);
        Assert.IsNotNull(rejected);
        Assert.AreEqual(string.Empty, rejected.Email);
        Assert.IsTrue(rejected.IntegrityHash.All(value => value == 0));
    }
}
