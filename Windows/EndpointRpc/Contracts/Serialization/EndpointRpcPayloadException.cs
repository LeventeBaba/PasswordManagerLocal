namespace PasswordManagerLocal.Windows.EndpointRpc.Contracts.Serialization;

public sealed class EndpointRpcPayloadException : Exception
{
    public EndpointRpcPayloadException(string message) : base(message) { }
    public EndpointRpcPayloadException(string message, Exception innerException) : base(message, innerException) { }
}
