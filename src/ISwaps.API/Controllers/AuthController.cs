using ISwaps.API.Contracts;
using ISwaps.Application.Abstractions.Accounts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace ISwaps.API.Controllers;

[ApiController]
[AllowAnonymous]
[Route("api/v1/auth")]
public sealed class AuthController(IAccountService accountService) : ControllerBase
{
    /// <summary>Creates an account and sends an email verification token.</summary>
    [HttpPost("register")]
    [EnableRateLimiting("auth")]
    [ProducesResponseType<RegistrationResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<RegistrationResponse>> Register(
        RegisterRequest request,
        CancellationToken cancellationToken)
    {
        var result = await accountService.RegisterAsync(
            request.Email,
            request.DisplayName,
            request.Password,
            request.PhoneNumber,
            cancellationToken);

        if (result.Status == AccountOperationStatus.AlreadyExists)
        {
            return Conflict(new ProblemDetails
            {
                Status = StatusCodes.Status409Conflict,
                Title = "Account already exists",
                Detail = "An account with this email address already exists."
            });
        }

        if (result.Status != AccountOperationStatus.Succeeded)
        {
            return BadRequest(new ValidationProblemDetails(ToValidationErrors(result.Errors)));
        }

        var account = result.Value!;
        return Created(
            $"/api/v1/users/{account.UserId}",
            new RegistrationResponse(account.UserId, account.Email, true));
    }

    /// <summary>Authenticates an email and password.</summary>
    [HttpPost("login")]
    [EnableRateLimiting("auth")]
    [ProducesResponseType<AuthTokensResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<AuthTokensResponse>> Login(
        LoginRequest request,
        CancellationToken cancellationToken)
    {
        var result = await accountService.LoginAsync(
            request.Email,
            request.Password,
            cancellationToken);

        if (result.Status == AccountOperationStatus.EmailNotConfirmed)
        {
            return Problem(
                statusCode: StatusCodes.Status403Forbidden,
                title: "Email verification required",
                detail: "Verify your email address before signing in.");
        }

        if (result.Status == AccountOperationStatus.Disabled)
        {
            return Problem(
                statusCode: StatusCodes.Status403Forbidden,
                title: "Account disabled",
                detail: "This account is disabled.");
        }

        return result.Status == AccountOperationStatus.Succeeded
            ? Ok(ToResponse(result.Value!))
            : Unauthorized();
    }

    /// <summary>Rotates a refresh token and revokes its family on replay.</summary>
    [HttpPost("refresh")]
    [EnableRateLimiting("auth")]
    [ProducesResponseType<AuthTokensResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<AuthTokensResponse>> Refresh(
        RefreshRequest request,
        CancellationToken cancellationToken)
    {
        var result = await accountService.RefreshAsync(request.RefreshToken, cancellationToken);
        return result.Status == AccountOperationStatus.Succeeded
            ? Ok(ToResponse(result.Value!))
            : Unauthorized();
    }

    /// <summary>Revokes the refresh-token family associated with the supplied token.</summary>
    [HttpPost("logout")]
    [EnableRateLimiting("auth")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Logout(
        RefreshRequest request,
        CancellationToken cancellationToken)
    {
        await accountService.LogoutAsync(request.RefreshToken, cancellationToken);
        return NoContent();
    }

    /// <summary>Verifies an email address using its verification token.</summary>
    [HttpPost("verify-email")]
    [EnableRateLimiting("auth")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> VerifyEmail(
        VerifyEmailRequest request,
        CancellationToken cancellationToken)
    {
        var result = await accountService.VerifyEmailAsync(
            request.Email,
            request.Token,
            cancellationToken);

        return result.Status == AccountOperationStatus.Succeeded
            ? NoContent()
            : BadRequest(new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Invalid verification token",
                Detail = "The email verification token is invalid or expired."
            });
    }

    /// <summary>Resends an email verification message without disclosing account existence.</summary>
    [HttpPost("resend-email-verification")]
    [EnableRateLimiting("auth")]
    [ProducesResponseType<AcceptedResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<AcceptedResponse>> ResendEmailVerification(
        EmailAddressRequest request,
        CancellationToken cancellationToken)
    {
        await accountService.ResendEmailVerificationAsync(request.Email, cancellationToken);
        return Ok(new AcceptedResponse(
            "If an unverified account exists for this address, a verification message has been sent."));
    }

    /// <summary>Requests password-reset instructions without disclosing account existence.</summary>
    [HttpPost("forgot-password")]
    [EnableRateLimiting("recovery")]
    [ProducesResponseType<AcceptedResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<AcceptedResponse>> ForgotPassword(
        EmailAddressRequest request,
        CancellationToken cancellationToken)
    {
        await accountService.ForgotPasswordAsync(request.Email, cancellationToken);
        return Ok(new AcceptedResponse(
            "If a confirmed account exists for this address, password reset instructions have been sent."));
    }

    /// <summary>Changes the account password using a reset token.</summary>
    [HttpPost("reset-password")]
    [EnableRateLimiting("recovery")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> ResetPassword(
        ResetPasswordRequest request,
        CancellationToken cancellationToken)
    {
        var result = await accountService.ResetPasswordAsync(
            request.Email,
            request.Token,
            request.NewPassword,
            cancellationToken);

        if (result.Status == AccountOperationStatus.Succeeded)
        {
            return NoContent();
        }

        return result.Status == AccountOperationStatus.InvalidInput
            ? BadRequest(new ValidationProblemDetails(ToValidationErrors(result.Errors)))
            : BadRequest(new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Invalid reset token",
                Detail = "The password reset token is invalid or expired."
            });
    }

    private static AuthTokensResponse ToResponse(AuthenticatedAccount account) =>
        new(
            account.UserId,
            account.Email,
            account.AccessToken,
            account.AccessTokenExpiresAt,
            account.RefreshToken,
            account.RefreshTokenExpiresAt);

    private static Dictionary<string, string[]> ToValidationErrors(IReadOnlyList<AccountError>? errors) =>
        errors is null || errors.Count == 0
            ? new Dictionary<string, string[]> { ["account"] = ["The request could not be completed."] }
            : errors.GroupBy(error => error.Code)
                .ToDictionary(group => group.Key, group => group.Select(error => error.Description).ToArray());
}
