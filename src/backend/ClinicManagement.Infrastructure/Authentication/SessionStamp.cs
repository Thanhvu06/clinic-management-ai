using System.Security.Claims;
using ClinicManagement.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ClinicManagement.Infrastructure.Authentication;

public static class SessionStamp
{
    public const string ClaimType = "sstamp";

    public static Claim CreateClaim(string? securityStamp) => new(ClaimType, securityStamp ?? string.Empty);

    // A token is only valid while its stamp matches the user's current security stamp, so changing or
    // resetting the password (which rotates the stamp) revokes every token issued before it.
    public static async Task<bool> IsCurrentAsync(AppDbContext db, ClaimsPrincipal? principal, CancellationToken cancellationToken)
    {
        var subject = principal?.FindFirst(ClaimTypes.NameIdentifier)?.Value
            ?? principal?.FindFirst(System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames.Sub)?.Value;
        var tokenStamp = principal?.FindFirst(ClaimType)?.Value;
        if (!Guid.TryParse(subject, out var userId) || tokenStamp is null)
            return false;

        var currentStamp = await db.Users.AsNoTracking()
            .Where(u => u.Id == userId && u.IsActive)
            .Select(u => u.SecurityStamp ?? string.Empty)
            .FirstOrDefaultAsync(cancellationToken);
        return currentStamp is not null && string.Equals(currentStamp, tokenStamp, StringComparison.Ordinal);
    }
}
