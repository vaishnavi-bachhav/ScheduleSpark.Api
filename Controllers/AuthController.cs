using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using ScheduleSpark.Api.Services;
using System.Security.Claims;

namespace ScheduleSpark.Api.Controllers;

[ApiController, Route("api/auth")]
public sealed class AuthController(IAuthenticationService authentication) : ControllerBase
{
    [AllowAnonymous, HttpPost("google"), EnableRateLimiting("google-login")]
    public async Task<IActionResult> Google([FromBody] GoogleLoginRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Credential)) return BadRequest(new { message = "A Google credential is required." });
        try { return Ok(await authentication.LoginWithGoogleAsync(request.Credential)); }
        catch (Exception exception) when (exception is global::Google.Apis.Auth.InvalidJwtException or Microsoft.IdentityModel.Tokens.SecurityTokenException)
        { return Unauthorized(new { message = "Google sign-in could not be verified. Please try again." }); }
    }

    [HttpGet("me")]
    public IActionResult Me() => Ok(new { id = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub"), name = User.FindFirstValue("name"), email = User.FindFirstValue("email"), profilePicture = User.FindFirstValue("picture") });

    [HttpPost("logout")]
    public IActionResult Logout() => NoContent();
}
