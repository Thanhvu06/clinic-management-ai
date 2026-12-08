using ClinicManagement.Infrastructure.Authentication;
using ClinicManagement.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication.JwtBearer;

namespace ClinicManagement.Api.Authentication;

public static class SessionStampTokenValidation
{
    public const string LoggerCategory = "ClinicManagement.Api.Authentication.SessionStampTokenValidation";

    public static async Task ValidateAsync(TokenValidatedContext context)
    {
        var requestAborted = context.HttpContext.RequestAborted;
        var services = context.HttpContext.RequestServices;
        bool isCurrent;
        try
        {
            var db = services.GetRequiredService<AppDbContext>();
            isCurrent = await SessionStamp.IsCurrentAsync(db, context.Principal, requestAborted);
        }
        catch (OperationCanceledException) when (requestAborted.IsCancellationRequested)
        {
            // Letting this escape makes JwtBearerHandler log it as an error, yet the client is already gone.
            services.GetRequiredService<ILoggerFactory>().CreateLogger(LoggerCategory)
                .LogDebug("Session stamp check stopped because the client aborted the request.");
            context.Fail("Request aborted.");
            return;
        }

        if (!isCurrent)
            context.Fail("Invalid user.");
    }
}
