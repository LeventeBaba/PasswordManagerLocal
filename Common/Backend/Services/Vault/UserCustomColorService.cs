using PasswordManagerLocal.Common.Backend.Abstractions.Services;
using PasswordManagerLocal.Common.Backend.Internal.Vault;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Authentication;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Vault;
using PasswordManagerLocal.Common.Contracts.Requests.Colors;

namespace PasswordManagerLocal.Common.Backend.Services.Vault;

public sealed class UserCustomColorService : IUserCustomColorService
{
    private readonly UserVaultMutations _mutations;
    private readonly ICustomUserColorService _customUserColorService;

    public UserCustomColorService(
        IUserSessionService sessions,
        IUserDataReaderService reader,
        IUserDataWriterService writer,
        ICustomUserColorService customUserColorService)
    {
        _mutations = new UserVaultMutations(sessions, reader, writer);
        _customUserColorService = customUserColorService;
    }




    public Task AddCustomUserColorsAsync(
        Guid token,
        IReadOnlyList<NewCustomUserColorRequest> requests,
        CancellationToken ct = default) =>
        _mutations.EditAsync(token, data => _customUserColorService.AddCustomUserColors(requests, data), ct);


    public Task DeleteCustomUserColorsAsync(
        Guid token,
        IReadOnlyList<Guid> customUserColorIds,
        CancellationToken ct = default) =>
        _mutations.DeleteAsync(token, customUserColorIds, _customUserColorService.DeleteCustomUserColors, ct);


    public Task ExportCustomUserColorsToUserAsync(
        Guid sourceToken,
        ExportCustomUserColorsToUserRequest request,
        CancellationToken ct = default) =>
        _mutations.ExportAsync(
            sourceToken,
            request.TargetToken,
            request.Validate,
            () => request.CustomUserColorIds!,
            (colorIds, source, target) =>
            {
                _customUserColorService.ExportCustomUserColors(colorIds, source, target);
                return Task.CompletedTask;
            },
            request.DeleteOriginal ? _customUserColorService.DeleteCustomUserColors : null,
            "The custom-color export was committed to the target profile, but source cleanup did not complete.",
            ct);


    public Task UpdateCustomUserColorAsync(Guid token, UpdateCustomUserColorRequest request, CancellationToken ct = default) =>
        _mutations.EditAsync(token, data => _customUserColorService.UpdateCustomUserColor(request, data), ct);
}
