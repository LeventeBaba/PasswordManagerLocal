namespace PasswordManagerLocal.Windows.EndpointRpc.Server.Abstractions;

public interface IEndpointRpcAdmissionPolicy
{
    bool CanAcceptConnection { get; }

    bool TryEnterRequest(out IDisposable? lease);


    Task WaitForDrainAsync(CancellationToken cancellationToken = default);
}