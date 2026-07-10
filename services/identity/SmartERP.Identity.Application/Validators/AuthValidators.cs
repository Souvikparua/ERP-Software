using System.Text;
using FluentValidation;
using SmartERP.Identity.Application.Dtos;

namespace SmartERP.Identity.Application.Validators;

public sealed class LoginRequestValidator : AbstractValidator<LoginRequest>
{
    public LoginRequestValidator()
    {
        RuleFor(x => x.UserNameOrEmail)
            .NotEmpty().WithMessage("Username or email is required.")
            .MaximumLength(256);

        // Deliberately no complexity rules on LOGIN. The password either matches the stored hash or
        // it does not; rejecting a short password here would leak that no account has a short one,
        // and would lock out users whose password predates a policy change.
        RuleFor(x => x.Password)
            .NotEmpty().WithMessage("Password is required.")
            .MaximumLength(256).WithMessage("Password is too long.");
    }
}

public sealed class RefreshTokenRequestValidator : AbstractValidator<RefreshTokenRequest>
{
    public RefreshTokenRequestValidator() =>
        RuleFor(x => x.RefreshToken).NotEmpty().MaximumLength(512);
}

public sealed class LogoutRequestValidator : AbstractValidator<LogoutRequest>
{
    public LogoutRequestValidator() =>
        RuleFor(x => x.RefreshToken).NotEmpty().MaximumLength(512);
}

/// <summary>
/// Password policy, applied when a password is <em>set</em>: change, reset, create user.
/// </summary>
public sealed class ChangePasswordRequestValidator : AbstractValidator<ChangePasswordRequest>
{
    /// <summary>BCrypt's hard input limit. Bytes, not characters.</summary>
    public const int MaxPasswordBytes = 72;

    public ChangePasswordRequestValidator()
    {
        RuleFor(x => x.CurrentPassword).NotEmpty();

        RuleFor(x => x.NewPassword)
            .NotEmpty()
            // Length is the only rule that reliably buys entropy. NIST SP 800-63B explicitly
            // recommends against mandatory composition rules, which push users towards
            // "Password1!" - long and memorable beats short and decorated.
            .MinimumLength(12).WithMessage("Password must be at least 12 characters.")
            // BCrypt silently truncates input beyond 72 BYTES - not characters. A 72-character
            // passphrase containing any non-ASCII (an accent, a rupee sign, an emoji) is longer than
            // 72 bytes in UTF-8, and everything past the boundary is ignored: two different passwords
            // would then verify against the same hash. Measure what BCrypt measures.
            .Must(p => Encoding.UTF8.GetByteCount(p) <= MaxPasswordBytes)
            .WithMessage($"Password must be at most {MaxPasswordBytes} bytes long (UTF-8).")
            .Must(p => p.Any(char.IsLetter) && p.Any(char.IsDigit))
            .WithMessage("Password must contain at least one letter and one digit.")
            .NotEqual(x => x.CurrentPassword).WithMessage("New password must differ from the current one.");
    }
}
