using PasswordManagerLocal.Windows.Agent.Ui;
using PasswordManagerLocal.Windows.IPC.Contracts;
using PasswordManagerLocal.Windows.IPC.Protocol;
using PasswordManagerLocal.Windows.IPC.Serialization;
using PasswordManagerLocal.Windows.IPC.Server;
using PasswordManagerLocal.Windows.Agent.Abstractions.Ui;

namespace PasswordManagerLocal.Windows.Agent.Hosting;

public sealed class WindowsAgentRequestUiOpenHandler : IWindowsIpcRequestHandler
{
    private readonly IWindowsUiOpenService _openService;

    public WindowsAgentRequestUiOpenHandler(IWindowsUiOpenService openService)
    {
        _openService = openService ?? throw new ArgumentNullException(nameof(openService));
    }

    public IpcOperationId OperationId => IpcOperationId.RequestUiOpen;

    public async Task<IpcResponseEnvelope> HandleAsync(
        IpcRequestContext context,
        CancellationToken cancellationToken)
    {
        var request = context.GetRequiredPayload(WindowsIpcJsonContext.Default.UiOpenRequestDto);
        var result = await _openService.OpenAsync(request.Reason, cancellationToken);
        return CreateResponse(context, result);
    }


    private static IpcResponseEnvelope CreateResponse(IpcRequestContext context, UiOpenResult result)
    {
        if (result.IsSuccess)
        {
            return context.Success(
                new RequestAcceptedDto(true),
                WindowsIpcJsonContext.Default.RequestAcceptedDto);
        }

        var (code, category, retryable) = result.Kind switch
        {
            UiOpenResultKind.ExecutableNotFound =>
                (IpcErrorCode.UiExecutableNotFound, IpcErrorCategory.Availability, false),
            UiOpenResultKind.LaunchFailed =>
                (IpcErrorCode.UiLaunchFailed, IpcErrorCategory.Availability, true),
            UiOpenResultKind.ActivationRejected =>
                (IpcErrorCode.UiActivationRejected, IpcErrorCategory.Conflict, false),
            UiOpenResultKind.ActivationFailed =>
                (IpcErrorCode.UiActivationFailed, IpcErrorCategory.Internal, false),
            _ =>
                (IpcErrorCode.UiActivationUnavailable, IpcErrorCategory.Availability, true)
        };
        return IpcResponseEnvelope.Failure(
            new IpcError(
                code,
                category,
                result.SafeMessage,
                DateTimeOffset.UtcNow,
                retryable,
                RequiresProcessRestart: false));
    }
}
