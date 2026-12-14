namespace PasswordManagerLocal.Common.Backend.Persistence;

internal enum StorageWriteFailureKind
{
    StaleRow,
    UniqueKeyConflict,
    Busy
}
