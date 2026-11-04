using System.Security.Claims;
using ISwaps.API.Contracts;
using ISwaps.Application.Abstractions.Accounts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ISwaps.API.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/users")]
public sealed class UsersController(IAccountService accountService) : ControllerBase
{
    /// <summary>Returns the signed-in user's private profile.</summary>
    [HttpGet("me")]
    [ProducesResponseType<CurrentProfileResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<CurrentProfileResponse>> GetCurrentProfile(
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
        {
            return NotFound();
        }

        var result = await accountService.GetCurrentProfileAsync(userId, cancellationToken);
        return result.Status == AccountOperationStatus.Succeeded
            ? Ok(ToResponse(result.Value!))
            : NotFound();
    }

    /// <summary>Updates the signed-in user's profile.</summary>
    [HttpPut("me")]
    [ProducesResponseType<CurrentProfileResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<CurrentProfileResponse>> UpdateCurrentProfile(
        UpdateProfileRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
        {
            return NotFound();
        }

        var result = await accountService.UpdateCurrentProfileAsync(
            userId,
            request.DisplayName,
            request.ProfileImageUrl,
            request.State,
            request.City,
            request.PhoneNumber,
            cancellationToken);

        if (result.Status == AccountOperationStatus.Succeeded)
        {
            return Ok(ToResponse(result.Value!));
        }

        return result.Status == AccountOperationStatus.NotFound
            ? NotFound()
            : BadRequest(new ValidationProblemDetails(ToValidationErrors(result.Errors)));
    }

    /// <summary>Returns a privacy-safe public profile.</summary>
    [HttpGet("{id:guid}")]
    [AllowAnonymous]
    [ProducesResponseType<PublicProfileResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PublicProfileResponse>> GetPublicProfile(
        Guid id,
        CancellationToken cancellationToken)
    {
        var result = await accountService.GetPublicProfileAsync(id, cancellationToken);
        return result.Status == AccountOperationStatus.Succeeded
            ? Ok(ToResponse(result.Value!))
            : NotFound();
    }

    private bool TryGetUserId(out Guid userId) =>
        Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out userId);

    private static CurrentProfileResponse ToResponse(CurrentUserProfile profile) =>
        new(
            profile.Id,
            profile.Email,
            profile.DisplayName,
            profile.ProfileImageUrl,
            profile.State,
            profile.City,
            profile.PhoneNumber,
            profile.EmailConfirmed,
            profile.CreatedAt);

    private static PublicProfileResponse ToResponse(PublicUserProfile profile) =>
        new(
            profile.Id,
            profile.DisplayName,
            profile.ProfileImageUrl,
            profile.State,
            profile.City,
            profile.CreatedAt);

    private static Dictionary<string, string[]> ToValidationErrors(IReadOnlyList<AccountError>? errors) =>
        errors is null || errors.Count == 0
            ? new Dictionary<string, string[]> { ["account"] = ["The request could not be completed."] }
            : errors.GroupBy(error => error.Code)
                .ToDictionary(group => group.Key, group => group.Select(error => error.Description).ToArray());
}
