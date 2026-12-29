namespace GtaConnect.Application.Common.Interfaces;

/// <summary>
/// Abstrai o ASP.NET Core Identity (que vive na Infrastructure) para a Application.
/// A Application nao conhece "ApplicationUser", "UserManager" nem nada do Identity —
/// so sabe que existe alguem que sabe criar usuarios e validar credenciais.
/// </summary>
public interface IIdentityService
{
    Task<CreateUserResult> CreateUserAsync(string email, string password);

    /// <summary>Desfaz um cadastro que nao chegou a ganhar perfil.</summary>
    Task DeleteUserAsync(Guid userId);

    /// <summary>
    /// Retorna o Id do usuario se as credenciais forem validas, ou null caso contrario. Erros seguidos
    /// travam a conta por um tempo, e ai ate a senha certa devolve null.
    /// </summary>
    Task<Guid?> ValidateCredentialsAsync(string email, string password);

    /// <summary>Retorna o e-mail do usuario pelo Id, ou null se nao encontrado.</summary>
    Task<string?> GetUserEmailAsync(Guid userId);

    /// <summary>Retorna true se o e-mail do usuario ja foi confirmado.</summary>
    Task<bool> IsEmailConfirmedAsync(Guid userId);

    /// <summary>Gera um token de confirmacao de e-mail para o usuario codificado em Base64Url (seguro para URL).</summary>
    Task<string> GenerateEmailConfirmationTokenAsync(Guid userId);

    /// <summary>Confirma o e-mail do usuario com o token Base64Url fornecido. Retorna true em caso de sucesso.</summary>
    Task<bool> ConfirmEmailAsync(Guid userId, string token);

    /// <summary>Concede ou revoga a role "Moderator" pra deixar em sincronia com shouldBeModerator. Retorna o status final.</summary>
    Task<bool> SyncModeratorRoleAsync(Guid userId, bool shouldBeModerator);

    /// <summary>Carimbo que muda quando a senha muda. Vai no token, e um token com carimbo antigo deixa de valer.</summary>
    Task<string> GetSecurityStampAsync(Guid userId);

    /// <summary>Gera um token de redefinicao de senha (Base64Url), ou null se nao houver conta com o e-mail.</summary>
    Task<PasswordResetToken?> GeneratePasswordResetTokenAsync(string email);

    /// <summary>Troca a senha, libera a conta se estiver travada e invalida as sessoes abertas.</summary>
    Task<bool> ResetPasswordAsync(Guid userId, string token, string newPassword);
}

public record CreateUserResult(bool Succeeded, Guid? UserId, IReadOnlyList<string> Errors);

public record PasswordResetToken(Guid UserId, string Token);
