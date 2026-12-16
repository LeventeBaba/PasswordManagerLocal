namespace PasswordManagerLocal.Windows.EndpointRpc.Contracts.Metadata;

public enum EndpointRpcRequestKind : byte
{
    PublicOperation = 1,
    GetLargeResultChunk = 2,
    ReleaseLargeResult = 3
}
