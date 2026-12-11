using System.ComponentModel;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Auth;
using Atilen.Application.Auth.Passkeys;

namespace Atilen.Repository.Auth;

public sealed record PasskeyNameRequest(
    [property: Description("Nombre nuevo, hasta 60 caracteres; vacío: «Mi dispositivo».")]
    string? Name);

// Entrar con huella o cara (passkeys): alta de un dispositivo, entrada con él y la lista de los de la cuenta.
public interface IPasskeysRepository
{
    Task<PasskeyOptionsDto> BeginSignInAsync(CancellationToken cancellationToken = default);
    Task<AuthResponse> SignInAsync(CompletePasskeySignInCommand command, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<PasskeyDto>> ListAsync(CancellationToken cancellationToken = default);
    Task<PasskeyOptionsDto> BeginRegistrationAsync(BeginPasskeyRegistrationCommand command, CancellationToken cancellationToken = default);
    Task<PasskeyDto> RegisterAsync(CompletePasskeyRegistrationCommand command, CancellationToken cancellationToken = default);
    Task<PasskeyDto> RenameAsync(string id, PasskeyNameRequest request, CancellationToken cancellationToken = default);
    Task<bool> DeleteAsync(string id, CancellationToken cancellationToken = default);
}

internal sealed class PasskeysRepository(
    ICommandHandler<BeginPasskeySignInCommand, PasskeyOptionsDto> beginSignIn,
    ICommandHandler<CompletePasskeySignInCommand, AuthResponse> signIn,
    IQueryHandler<ListPasskeysQuery, IReadOnlyList<PasskeyDto>> list,
    ICommandHandler<BeginPasskeyRegistrationCommand, PasskeyOptionsDto> beginRegistration,
    ICommandHandler<CompletePasskeyRegistrationCommand, PasskeyDto> register,
    ICommandHandler<RenamePasskeyCommand, PasskeyDto> rename,
    ICommandHandler<DeletePasskeyCommand, bool> delete) : IPasskeysRepository
{
    public Task<PasskeyOptionsDto> BeginSignInAsync(CancellationToken cancellationToken = default) =>
        beginSignIn.Handle(new BeginPasskeySignInCommand(), cancellationToken);

    public Task<AuthResponse> SignInAsync(CompletePasskeySignInCommand command, CancellationToken cancellationToken = default) =>
        signIn.Handle(command, cancellationToken);

    public Task<IReadOnlyList<PasskeyDto>> ListAsync(CancellationToken cancellationToken = default) =>
        list.Handle(new ListPasskeysQuery(), cancellationToken);

    public Task<PasskeyOptionsDto> BeginRegistrationAsync(BeginPasskeyRegistrationCommand command, CancellationToken cancellationToken = default) =>
        beginRegistration.Handle(command, cancellationToken);

    public Task<PasskeyDto> RegisterAsync(CompletePasskeyRegistrationCommand command, CancellationToken cancellationToken = default) =>
        register.Handle(command, cancellationToken);

    public Task<PasskeyDto> RenameAsync(string id, PasskeyNameRequest request, CancellationToken cancellationToken = default) =>
        rename.Handle(new RenamePasskeyCommand(id, request.Name), cancellationToken);

    public Task<bool> DeleteAsync(string id, CancellationToken cancellationToken = default) =>
        delete.Handle(new DeletePasskeyCommand(id), cancellationToken);
}
