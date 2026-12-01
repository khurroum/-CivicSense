
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using CivicSense.DataAccess;
using CivicSense.Entities;
using CivicSense.Facade.Interface;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace CivicSense.API.Security;

public sealed class CivicServiceAuthHandler
    : AuthenticationHandler<AuthenticationSchemeOptions>
{
    public const string Scheme = "CivicService";

    private readonly IConfiguration _configuration;
    private readonly ApplicationDbContext _db;
    private readonly IPermissionService _permissions;

    public CivicServiceAuthHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder,
        IConfiguration configuration,
        ApplicationDbContext db,
        IPermissionService permissions)
        : base(options, logger, encoder)
    {
        _configuration = configuration;
        _db = db;
        _permissions = permissions;
    }

    protected override async Task<AuthenticateResult>
        HandleAuthenticateAsync()
    {
        string? expectedKey =
            _configuration["AiApi:ServiceKey"];

        string suppliedKey =
            Request.Headers[
                "X-CivicSense-Service-Key"].ToString();

        if (string.IsNullOrWhiteSpace(expectedKey) ||
            string.IsNullOrWhiteSpace(suppliedKey))
        {
            return AuthenticateResult.Fail(
                "Service credentials are missing.");
        }

        byte[] expected =
            Encoding.UTF8.GetBytes(expectedKey);

        byte[] supplied =
            Encoding.UTF8.GetBytes(suppliedKey);

        if (!CryptographicOperations.FixedTimeEquals(
            expected, supplied))
        {
            return AuthenticateResult.Fail(
                "Invalid service credentials.");
        }

        string actorValue =
            Request.Headers[
                "X-CivicSense-Actor-Id"].ToString();

        if (!int.TryParse(actorValue, out int actorId) ||
            actorId <= 0)
        {
            return AuthenticateResult.Fail(
                "Invalid user identity.");
        }

        bool activeAdmin = await _db.Users
            .AsNoTracking()
            .AnyAsync(
                u => u.Id == actorId &&
                     u.IsActive &&
                     u.Role == UserRoleLookup.Admin,
                Context.RequestAborted);

        if (!activeAdmin)
        {
            return AuthenticateResult.Fail(
                "An active Admin account is required.");
        }

        bool canModerate =
            await _permissions.HasPermissionAsync(
                actorId,
                PermissionCodes.ModerateIssues);

        if (!canModerate)
        {
            return AuthenticateResult.Fail(
                "Issue moderation permission is required.");
        }

        var claims = new[]
        {
            new Claim(
                ClaimTypes.NameIdentifier,
                actorId.ToString()),

            new Claim(
                ClaimTypes.Role,
                "Admin"),

            new Claim(
                "permission",
                PermissionCodes.ModerateIssues)
        };

        var identity = new ClaimsIdentity(
            claims,
            Scheme);

        var principal = new ClaimsPrincipal(identity);

        return AuthenticateResult.Success(
            new AuthenticationTicket(
                principal,
                Scheme));
    }
}
