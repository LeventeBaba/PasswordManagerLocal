namespace PasswordManagerLocal.Common.Backend.Exceptions;

internal sealed class PeerSyncVersionMismatchException()
    : Exception("The authenticated peer uses incompatible synchronization versions.");
