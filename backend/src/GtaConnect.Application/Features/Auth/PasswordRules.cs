using FluentValidation;
using GtaConnect.Application.Resources;
using Microsoft.Extensions.Localization;

namespace GtaConnect.Application.Features.Auth;

public static class PasswordRules
{
    /// <summary>Mesmas regras no cadastro e na redefinição. Espelham as do Identity (ver AddInfrastructure).</summary>
    public static IRuleBuilderOptions<T, string> ValidPassword<T>(this IRuleBuilder<T, string> rule, IStringLocalizer<SharedResource> localizer) =>
        rule.NotEmpty()
            .MinimumLength(8)
            .Matches("[A-Z]").WithMessage(localizer["Password_RequiresUppercase"])
            .Matches("[a-z]").WithMessage(localizer["Password_RequiresLowercase"])
            .Matches("[0-9]").WithMessage(localizer["Password_RequiresDigit"]);
}
