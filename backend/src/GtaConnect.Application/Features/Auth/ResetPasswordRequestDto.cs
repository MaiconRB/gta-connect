namespace GtaConnect.Application.Features.Auth;

public record ResetPasswordRequestDto(Guid UserId, string Token, string NewPassword);
