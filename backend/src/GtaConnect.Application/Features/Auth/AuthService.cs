using FluentValidation;
using GtaConnect.Application.Common;
using GtaConnect.Application.Common.Extensions;
using GtaConnect.Application.Common.Interfaces;
using GtaConnect.Application.Resources;
using GtaConnect.Domain.Common.Exceptions;
using GtaConnect.Domain.Entities;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;

namespace GtaConnect.Application.Features.Auth;

public class AuthService : IAuthService
{
    private readonly IIdentityService _identityService;
    private readonly IPlayerProfileRepository _playerProfileRepository;
    private readonly IJwtTokenGenerator _jwtTokenGenerator;
    private readonly IEmailService _emailService;
    private readonly IValidator<RegisterRequestDto> _registerValidator;
    private readonly IValidator<LoginRequestDto> _loginValidator;
    private readonly IValidator<ForgotPasswordRequestDto> _forgotPasswordValidator;
    private readonly IValidator<ResetPasswordRequestDto> _resetPasswordValidator;
    private readonly IAccountDeletionRepository _accountDeletionRepository;
    private readonly IPhotoStorageService _photoStorageService;
    private readonly IStringLocalizer<SharedResource> _localizer;
    private readonly string _frontendUrl;
    private readonly string[] _moderatorEmails;

    public AuthService(
        IIdentityService identityService,
        IPlayerProfileRepository playerProfileRepository,
        IJwtTokenGenerator jwtTokenGenerator,
        IEmailService emailService,
        IValidator<RegisterRequestDto> registerValidator,
        IValidator<LoginRequestDto> loginValidator,
        IValidator<ForgotPasswordRequestDto> forgotPasswordValidator,
        IValidator<ResetPasswordRequestDto> resetPasswordValidator,
        IAccountDeletionRepository accountDeletionRepository,
        IPhotoStorageService photoStorageService,
        IStringLocalizer<SharedResource> localizer,
        IOptions<AuthOptions> authOptions)
    {
        _identityService = identityService;
        _playerProfileRepository = playerProfileRepository;
        _jwtTokenGenerator = jwtTokenGenerator;
        _emailService = emailService;
        _registerValidator = registerValidator;
        _loginValidator = loginValidator;
        _forgotPasswordValidator = forgotPasswordValidator;
        _resetPasswordValidator = resetPasswordValidator;
        _accountDeletionRepository = accountDeletionRepository;
        _photoStorageService = photoStorageService;
        _localizer = localizer;
        _frontendUrl = authOptions.Value.FrontendUrl;
        _moderatorEmails = authOptions.Value.ModeratorEmails;
    }

    public async Task<AuthResponseDto> RegisterAsync(RegisterRequestDto request, CancellationToken cancellationToken = default)
    {
        await _registerValidator.ValidateAndThrowAppExceptionAsync(request, cancellationToken);

        var createResult = await _identityService.CreateUserAsync(request.Email, request.Password);
        if (!createResult.Succeeded)
        {
            throw new ValidationAppException("email", string.Join(" ", createResult.Errors.Distinct()));
        }

        var userId = createResult.UserId!.Value;
        var profile = PlayerProfile.Create(userId, request.DisplayName, request.Platform, request.GameTitle);
        try
        {
            await _playerProfileRepository.AddAsync(profile, cancellationToken);
        }
        catch
        {
            // Sem isto sobraria uma conta sem perfil, que não consegue entrar nem se cadastrar de novo.
            await _identityService.DeleteUserAsync(userId);
            throw;
        }

        await SendConfirmationEmailAsync(userId, request.Email, cancellationToken);

        // Conta nova nunca nasce moderadora: o e-mail ainda não foi confirmado (ver LoginAsync).
        return await CreateSessionAsync(userId, request.Email, profile, emailConfirmed: false, isModerator: false);
    }

    public async Task<AuthResponseDto> LoginAsync(LoginRequestDto request, CancellationToken cancellationToken = default)
    {
        await _loginValidator.ValidateAndThrowAppExceptionAsync(request, cancellationToken);

        var userId = await _identityService.ValidateCredentialsAsync(request.Email, request.Password);
        if (userId is null)
        {
            throw new ValidationAppException("credentials", _localizer["InvalidCredentials"]);
        }

        var profile = await _playerProfileRepository.GetByUserIdAsync(userId.Value, cancellationToken)
            ?? throw new NotFoundException(nameof(PlayerProfile), userId.Value);

        if (profile.IsBanned)
        {
            throw new ValidationAppException("credentials", _localizer["Account_Banned"]);
        }

        var emailConfirmed = await _identityService.IsEmailConfirmedAsync(userId.Value);

        // Exigir a confirmação é o que prova que a pessoa é dona do e-mail da lista. Sem isso,
        // bastava se cadastrar com ele para virar moderador.
        var isModerator = await _identityService.SyncModeratorRoleAsync(userId.Value, emailConfirmed && IsConfiguredModeratorEmail(request.Email));

        return await CreateSessionAsync(userId.Value, request.Email, profile, emailConfirmed, isModerator);
    }

    private async Task<AuthResponseDto> CreateSessionAsync(Guid userId, string email, PlayerProfile profile, bool emailConfirmed, bool isModerator)
    {
        var securityStamp = await _identityService.GetSecurityStampAsync(userId);
        var token = _jwtTokenGenerator.GenerateToken(userId, email, profile.DisplayName, securityStamp, RolesFor(isModerator));
        return new AuthResponseDto(token.Value, token.ExpiresAtUtc, email, profile.DisplayName, emailConfirmed, isModerator);
    }

    private bool IsConfiguredModeratorEmail(string email) =>
        _moderatorEmails.Contains(email, StringComparer.OrdinalIgnoreCase);

    private static IReadOnlyList<string> RolesFor(bool isModerator) =>
        isModerator ? ["Moderator"] : [];

    public async Task ConfirmEmailAsync(Guid userId, string token, CancellationToken cancellationToken = default)
    {
        var confirmed = await _identityService.ConfirmEmailAsync(userId, token);
        if (!confirmed)
        {
            throw new ValidationAppException("token", _localizer["Email_InvalidConfirmationToken"]);
        }
    }

    public async Task ResendConfirmationEmailAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var alreadyConfirmed = await _identityService.IsEmailConfirmedAsync(userId);
        if (alreadyConfirmed)
        {
            // Silenciosamente ignorar: nao expor detalhes de estado da conta por seguranca.
            return;
        }

        var email = await _identityService.GetUserEmailAsync(userId)
            ?? throw new NotFoundException("User", userId);

        await SendConfirmationEmailAsync(userId, email, cancellationToken);
    }

    public async Task ForgotPasswordAsync(ForgotPasswordRequestDto request, CancellationToken cancellationToken = default)
    {
        await _forgotPasswordValidator.ValidateAndThrowAppExceptionAsync(request, cancellationToken);

        if (await _identityService.GeneratePasswordResetTokenAsync(request.Email) is not { } reset)
        {
            return;
        }

        await _emailService.SendEmailAsync(
            request.Email,
            "Redefina sua senha — GTA Connect",
            BuildEmailHtml(
                "Recebemos um pedido para trocar a senha da sua conta.",
                "Criar nova senha",
                $"{_frontendUrl}/redefinir-senha?userId={reset.UserId}&token={Uri.EscapeDataString(reset.Token)}",
                "Se você não pediu a troca, ignore este e-mail: sua senha continua a mesma."),
            cancellationToken);
    }

    public async Task ResetPasswordAsync(ResetPasswordRequestDto request, CancellationToken cancellationToken = default)
    {
        await _resetPasswordValidator.ValidateAndThrowAppExceptionAsync(request, cancellationToken);

        if (!await _identityService.ResetPasswordAsync(request.UserId, request.Token, request.NewPassword))
        {
            throw new ValidationAppException("token", _localizer["Password_InvalidResetToken"]);
        }
    }

    public async Task DeleteAccountAsync(Guid userId, string password, CancellationToken cancellationToken = default)
    {
        var email = await _identityService.GetUserEmailAsync(userId)
            ?? throw new NotFoundException("User", userId);

        if (await _identityService.ValidateCredentialsAsync(email, password) != userId)
        {
            throw new ValidationAppException("password", _localizer["Account_WrongPassword"]);
        }

        var photoPaths = await _accountDeletionRepository.DeleteAccountAsync(userId, cancellationToken);
        foreach (var photoPath in photoPaths)
        {
            await _photoStorageService.DeleteAsync(photoPath, CancellationToken.None);
        }
    }

    private async Task SendConfirmationEmailAsync(Guid userId, string email, CancellationToken cancellationToken)
    {
        var encodedToken = await _identityService.GenerateEmailConfirmationTokenAsync(userId);

        await _emailService.SendEmailAsync(
            email,
            "Confirme seu e-mail — GTA Connect",
            BuildEmailHtml(
                "Clique no botão abaixo para confirmar seu e-mail e ativar sua conta.",
                "Confirmar e-mail",
                $"{_frontendUrl}/confirmar-email?userId={userId}&token={Uri.EscapeDataString(encodedToken)}",
                "Se você não criou uma conta no GTA Connect, ignore este e-mail."),
            cancellationToken);
    }

    private static string BuildEmailHtml(string message, string buttonLabel, string url, string footer) => $"""
        <!DOCTYPE html>
        <html lang="pt-BR">
        <body style="margin:0;padding:0;background:#0A0612;font-family:system-ui,sans-serif;color:#e5e5e5;">
          <table width="100%" cellpadding="0" cellspacing="0">
            <tr><td align="center" style="padding:40px 16px;">
              <table width="560" cellpadding="0" cellspacing="0" style="background:#13101f;border-radius:12px;border:1px solid #2a2040;">
                <tr><td style="padding:40px 40px 24px;">
                  <h1 style="margin:0 0 24px;font-size:24px;color:#FF3EC9;font-weight:700;">GTA Connect</h1>
                  <p style="margin:0 0 32px;line-height:1.6;">{message}</p>
                  <a href="{url}"
                     style="display:inline-block;padding:14px 32px;background:#FF3EC9;color:#0A0612;font-weight:700;font-size:15px;border-radius:8px;text-decoration:none;">
                    {buttonLabel}
                  </a>
                  <p style="margin:32px 0 0;font-size:12px;color:#8f7fae;">{footer} Este link expira em 24 horas.</p>
                </td></tr>
              </table>
            </td></tr>
          </table>
        </body>
        </html>
        """;
}
