using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Google.Apis.Auth;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using MongoDB.Driver;
using ScheduleSpark.Api.Infrastructure;
using ScheduleSpark.Api.Models;

namespace ScheduleSpark.Api.Services;

public sealed class GoogleAuthSettings { public string ClientId { get; set; } = ""; }
public sealed class SessionSettings { public string SigningKey { get; set; } = ""; public string Issuer { get; set; } = "ScheduleSpark"; public string Audience { get; set; } = "ScheduleSpark.Web"; public int AccessTokenMinutes { get; set; } = 30; }
public sealed record GoogleIdentity(string Subject, string Email, bool EmailVerified, string Name, string Picture);
public sealed record AuthSession(string AccessToken, DateTime ExpiresAtUtc, object User);
public sealed record GoogleLoginRequest(string Credential);

public interface IGoogleIdentityVerifier { Task<GoogleIdentity> VerifyAsync(string credential); }
public interface IUserRepository { Task<ApplicationUser> FindOrCreateLoginAsync(GoogleIdentity identity, DateTime now); }
public interface IApplicationSessionIssuer { AuthSession Issue(ApplicationUser user); }
public interface IAuthenticationService { Task<AuthSession> LoginWithGoogleAsync(string credential); }

public sealed class GoogleIdentityVerifier(IOptions<GoogleAuthSettings> settings) : IGoogleIdentityVerifier
{
    public async Task<GoogleIdentity> VerifyAsync(string credential)
    {
        if (string.IsNullOrWhiteSpace(settings.Value.ClientId)) throw new InvalidOperationException("Google authentication is not configured.");
        var payload = await GoogleJsonWebSignature.ValidateAsync(credential, new GoogleJsonWebSignature.ValidationSettings { Audience = [settings.Value.ClientId] });
        return new GoogleIdentity(payload.Subject, payload.Email, payload.EmailVerified, payload.Name ?? "", payload.Picture ?? "");
    }
}

public sealed class UserRepository(MongoDbContext db) : IUserRepository
{
    public async Task<ApplicationUser> FindOrCreateLoginAsync(GoogleIdentity identity, DateTime now)
    {
        var filter = Builders<ApplicationUser>.Filter.Eq(item => item.GoogleSubjectId, identity.Subject);
        var update = Builders<ApplicationUser>.Update.SetOnInsert(item => item.GoogleSubjectId, identity.Subject)
            .SetOnInsert(item => item.CreatedAt, now).Set(item => item.Email, identity.Email)
            .Set(item => item.EmailVerified, identity.EmailVerified).Set(item => item.Name, identity.Name)
            .Set(item => item.ProfilePicture, identity.Picture).Set(item => item.LastLoginAt, now);
        try
        {
            return await db.Users.FindOneAndUpdateAsync(filter, update, new FindOneAndUpdateOptions<ApplicationUser> { IsUpsert = true, ReturnDocument = ReturnDocument.After });
        }
        catch (MongoWriteException exception) when (exception.WriteError?.Category == ServerErrorCategory.DuplicateKey)
        {
            return await db.Users.FindOneAndUpdateAsync(filter, update, new FindOneAndUpdateOptions<ApplicationUser> { ReturnDocument = ReturnDocument.After });
        }
    }
}

public sealed class ApplicationSessionIssuer(IOptions<SessionSettings> settings) : IApplicationSessionIssuer
{
    public AuthSession Issue(ApplicationUser user)
    {
        var config = settings.Value;
        if (Encoding.UTF8.GetByteCount(config.SigningKey) < 32) throw new InvalidOperationException("Session signing is not configured.");
        var expires = DateTime.UtcNow.AddMinutes(Math.Clamp(config.AccessTokenMinutes, 5, 60));
        var claims = new[] { new Claim(JwtRegisteredClaimNames.Sub, user.Id), new Claim(JwtRegisteredClaimNames.Email, user.Email), new Claim("name", user.Name), new Claim("picture", user.ProfilePicture) };
        var credentials = new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(config.SigningKey)), SecurityAlgorithms.HmacSha256);
        var token = new JwtSecurityToken(config.Issuer, config.Audience, claims, expires: expires, signingCredentials: credentials);
        return new AuthSession(new JwtSecurityTokenHandler().WriteToken(token), expires, new { id = user.Id, name = user.Name, email = user.Email, profilePicture = user.ProfilePicture });
    }
}

public sealed class AuthenticationService(IGoogleIdentityVerifier verifier, IUserRepository users, IApplicationSessionIssuer sessions) : IAuthenticationService
{
    public async Task<AuthSession> LoginWithGoogleAsync(string credential)
    {
        var identity = await verifier.VerifyAsync(credential);
        if (string.IsNullOrWhiteSpace(identity.Subject) || string.IsNullOrWhiteSpace(identity.Email) || !identity.EmailVerified)
            throw new SecurityTokenException("Google account could not be verified.");
        var user = await users.FindOrCreateLoginAsync(identity, DateTime.UtcNow);
        return sessions.Issue(user);
    }
}
