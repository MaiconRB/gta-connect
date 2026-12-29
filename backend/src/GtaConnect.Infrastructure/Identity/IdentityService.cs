using GtaConnect.Application.Common.Interfaces;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using System.Text;

namespace GtaConnect.Infrastructure.Identity;

public class IdentityService : IIdentityService
{
    private const string ModeratorRoleName = "Moderator";

    private readonly UserManager<ApplicationUser> _userManager;
    private readonly RoleManager<IdentityRole<Guid>> _roleManager;

    public IdentityService(UserManager<ApplicationUser> userManager, RoleManager<IdentityRole<Guid>> roleManager)
    {
        _userManager = userManager;
        _roleManager = roleManager;
    }

    public async Task<CreateUserResult> CreateUserAsync(string email, string password)
    {
        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
        };

        var result = await _userManager.CreateAsync(user, password);
        if (!result.Succeeded)
        {
            var errors = result.Errors.Select(e => e.Description).ToArray();
            return new CreateUserResult(false, null, errors);
        }

        return new CreateUserResult(true, user.Id, []);
    }

    public async Task<Guid?> ValidateCredentialsAsync(string email, string password)
    {
        var user = await _userManager.FindByEmailAsync(email);
        if (user is null)
        {
            return null;
        }

        if (await _userManager.IsLockedOutAsync(user))
        {
            return null;
        }

        if (!await _userManager.CheckPasswordAsync(user, password))
        {
            await _userManager.AccessFailedAsync(user);
            return null;
        }

        await _userManager.ResetAccessFailedCountAsync(user);
        return user.Id;
    }

    public async Task DeleteUserAsync(Guid userId)
    {
        var user = await _userManager.FindByIdAsync(userId.ToString());
        if (user is not null)
        {
            await _userManager.DeleteAsync(user);
        }
    }

    public async Task<string> GetSecurityStampAsync(Guid userId)
    {
        var user = await _userManager.FindByIdAsync(userId.ToString())
            ?? throw new InvalidOperationException($"Usuario {userId} nao encontrado.");

        return await _userManager.GetSecurityStampAsync(user);
    }

    public async Task<PasswordResetToken?> GeneratePasswordResetTokenAsync(string email)
    {
        var user = await _userManager.FindByEmailAsync(email);
        return user is null
            ? null
            : new PasswordResetToken(user.Id, EncodeToken(await _userManager.GeneratePasswordResetTokenAsync(user)));
    }

    public async Task<bool> ResetPasswordAsync(Guid userId, string token, string newPassword)
    {
        var user = await _userManager.FindByIdAsync(userId.ToString());
        if (user is null || DecodeToken(token) is not { } rawToken)
        {
            return false;
        }

        // ResetPasswordAsync troca o SecurityStamp, o que invalida o proprio link e as sessoes abertas.
        var result = await _userManager.ResetPasswordAsync(user, rawToken, newPassword);
        if (!result.Succeeded)
        {
            return false;
        }

        await _userManager.SetLockoutEndDateAsync(user, null);
        await _userManager.ResetAccessFailedCountAsync(user);
        return true;
    }

    public async Task<string?> GetUserEmailAsync(Guid userId)
    {
        var user = await _userManager.FindByIdAsync(userId.ToString());
        return user?.Email;
    }

    public async Task<bool> IsEmailConfirmedAsync(Guid userId)
    {
        var user = await _userManager.FindByIdAsync(userId.ToString());
        return user is not null && user.EmailConfirmed;
    }

    public async Task<string> GenerateEmailConfirmationTokenAsync(Guid userId)
    {
        var user = await _userManager.FindByIdAsync(userId.ToString())
            ?? throw new InvalidOperationException($"Usuario {userId} nao encontrado.");

        var rawToken = await _userManager.GenerateEmailConfirmationTokenAsync(user);

        return EncodeToken(rawToken);
    }

    public async Task<bool> ConfirmEmailAsync(Guid userId, string encodedToken)
    {
        var user = await _userManager.FindByIdAsync(userId.ToString());
        if (user is null) return false;

        if (DecodeToken(encodedToken) is not { } rawToken) return false;

        var result = await _userManager.ConfirmEmailAsync(user, rawToken);
        return result.Succeeded;
    }

    public async Task<bool> SyncModeratorRoleAsync(Guid userId, bool shouldBeModerator)
    {
        var user = await _userManager.FindByIdAsync(userId.ToString());
        if (user is null)
        {
            return false;
        }

        var isCurrentlyModerator = await _userManager.IsInRoleAsync(user, ModeratorRoleName);

        if (shouldBeModerator && !isCurrentlyModerator)
        {
            // Garante que a role existe antes de atribuir — RoleManager não cria sozinho.
            if (!await _roleManager.RoleExistsAsync(ModeratorRoleName))
            {
                await _roleManager.CreateAsync(new IdentityRole<Guid>(ModeratorRoleName));
            }

            await _userManager.AddToRoleAsync(user, ModeratorRoleName);
        }
        else if (!shouldBeModerator && isCurrentlyModerator)
        {
            await _userManager.RemoveFromRoleAsync(user, ModeratorRoleName);
        }

        return shouldBeModerator;
    }

    // Tokens do Identity contem caracteres especiais (+, /, =) que quebram URLs.
    private static string EncodeToken(string rawToken) =>
        WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(rawToken));

    private static string? DecodeToken(string encodedToken)
    {
        try
        {
            return Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(encodedToken));
        }
        catch (FormatException)
        {
            return null;
        }
    }
}
