using System.Security.Cryptography;

namespace PasswordManagerLocal.Common.Backend.Exceptions;

public sealed class RememberedKeyInvalidException(Exception? innerException = null)
    : CryptographicException("The saved Remember Me key is unusable.", innerException);
