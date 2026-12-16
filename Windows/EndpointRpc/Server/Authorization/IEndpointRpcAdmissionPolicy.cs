namespace PasswordManagerLocal.Windows.EndpointRpc.Server.Authorization;

public interface IEndpointRpcAdmissionPolicy
{
    bool CanAcceptConnection { get; }

    bool TryEnterRequest(out IDisposable? lease);
    Task WaitForDrainAsync(CancellationToken cancellationToken = default);
}