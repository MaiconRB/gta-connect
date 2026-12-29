using FluentValidation;
using GtaConnect.Application.Resources;
using Microsoft.Extensions.Localization;

namespace GtaConnect.Application.Features.Auth;

public class RegisterRequestValidator : AbstractValidator<RegisterRequestDto>
{
    public RegisterRequestValidator(IStringLocalizer<SharedResource> localizer)
    {
        RuleFor(x => x.Email)
            .NotEmpty()
            .EmailAddress();

        RuleFor(x => x.Password).ValidPassword(localizer);

        RuleFor(x => x.DisplayName)
            .NotEmpty()
            .MaximumLength(50);

        RuleFor(x => x.Platform)
            .IsInEnum();

        RuleFor(x => x.GameTitle)
            .IsInEnum();
    }
}
