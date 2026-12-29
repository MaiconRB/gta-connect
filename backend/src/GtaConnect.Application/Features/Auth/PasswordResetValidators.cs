using FluentValidation;
using GtaConnect.Application.Resources;
using Microsoft.Extensions.Localization;

namespace GtaConnect.Application.Features.Auth;

public class ForgotPasswordRequestValidator : AbstractValidator<ForgotPasswordRequestDto>
{
    public ForgotPasswordRequestValidator()
    {
        RuleFor(x => x.Email).NotEmpty().EmailAddress();
    }
}

public class ResetPasswordRequestValidator : AbstractValidator<ResetPasswordRequestDto>
{
    public ResetPasswordRequestValidator(IStringLocalizer<SharedResource> localizer)
    {
        RuleFor(x => x.Token).NotEmpty();
        RuleFor(x => x.NewPassword).ValidPassword(localizer);
    }
}
