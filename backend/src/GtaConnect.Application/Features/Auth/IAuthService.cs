namespace GtaConnect.Application.Features.Auth;

public interface IAuthService
{
    Task<AuthResponseDto> RegisterAsync(RegisterRequestDto request, CancellationToken cancellationToken = default);

    Task<AuthResponseDto> LoginAsync(LoginRequestDto request, CancellationToken cancellationToken = default);

    Task ConfirmEmailAsync(Guid userId, string token, CancellationToken cancellationToken = default);

    Task ResendConfirmationEmailAsync(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>Envia o link de redefinição. Não informa se existe conta com o e-mail.</summary>
    Task ForgotPasswordAsync(ForgotPasswordRequestDto request, CancellationToken cancellationToken = default);

    Task ResetPasswordAsync(ResetPasswordRequestDto request, CancellationToken cancellationToken = default);

    /// <summary>Exclui a conta e os dados dela. Pede a senha de novo porque não tem volta.</summary>
    Task DeleteAccountAsync(Guid userId, string password, CancellationToken cancellationToken = default);
}
