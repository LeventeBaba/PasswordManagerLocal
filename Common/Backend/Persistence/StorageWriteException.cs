namespace PasswordManagerLocal.Common.Backend.Persistence;

internal sealed class StorageWriteException(
    StorageWriteFailureKind kind,
    Type? rowType = null,
    Exception? innerException = null)
    : InvalidOperationException($"The database write failed ({kind}).", innerException)
{

    public StorageWriteFailureKind Kind { get; } = kind;
    public Type? RowType { get; } = rowType;
}
