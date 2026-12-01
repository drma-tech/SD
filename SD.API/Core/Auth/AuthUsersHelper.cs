using Clerk.BackendAPI.Helpers.Jwks;
using Microsoft.Azure.Functions.Worker.Http;
using System.Globalization;
using System.Security.Claims;
using System.Text.Json;

namespace SD.API.Core.Auth;

public static class AuthUsersHelper
{
    public static async Task<string> GetUserIdAsync(this HttpRequestData req)
    {
        var principal = await req.ParseAndValidateJwtAsync();

        var id = principal?.Claims.FirstOrDefault(w => string.Equals(w.Type, "user_id", StringComparison.OrdinalIgnoreCase))?.Value;

        return id ?? throw new UnauthorizedAccessException("unauthenticated user");
    }

    public static async Task<string> GetUserEmailAsync(this HttpRequestData req)
    {
        var principal = await req.ParseAndValidateJwtAsync();

        var email = principal?.Claims.FirstOrDefault(w => string.Equals(w.Type, "email", StringComparison.OrdinalIgnoreCase))?.Value;

        return email ?? throw new UnauthorizedAccessException("unauthenticated user");
    }

    public static async Task<string> GetDisplayNameAsync(this HttpRequestData req)
    {
        var principal = await req.ParseAndValidateJwtAsync();

        var displayName = principal?.Claims.FirstOrDefault(w => string.Equals(w.Type, "name", StringComparison.OrdinalIgnoreCase))?.Value;

        return displayName ?? throw new UnauthorizedAccessException("unauthenticated user");
    }

    public static string? GetUserIP(this HttpRequestData req, bool includePort)
    {
        if (req.Headers.TryGetValues("X-Forwarded-For", out var values))
        {
            if (includePort)
                return values.FirstOrDefault()?.Split(',')[0];

            return values.FirstOrDefault()?.Split(',')[0].Split(':')[0];
        }

        if (string.Equals(Environment.GetEnvironmentVariable("AZURE_FUNCTIONS_ENVIRONMENT"), "Development", StringComparison.OrdinalIgnoreCase))
        {
            return "127.0.0.1";
        }

        return null;
    }

    public static CultureInfo? GetUserCulture(this HttpRequestData req)
    {
        var language = "en";

        if (req.Headers.TryGetValues("Referer", out var referers))
        {
            var referer = referers.FirstOrDefault();

            if (Uri.TryCreate(referer, UriKind.Absolute, out var uri))
            {
                var segments = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);

                if (segments.Length > 0 && ConfigurationsStatic.SupportedLanguages.Contains(segments[0], StringComparer.OrdinalIgnoreCase))
                {
                    language = segments[0];
                }
            }
        }

        return CultureInfo.GetCultureInfo(language);
    }

    public static async Task ValidateAdminAsync(this HttpRequestData req)
    {
        var principal = await req.ParseAndValidateJwtAsync() ?? throw new UnauthorizedAccessException("unauthorized");

        if (!principal.IsInRole("administrator"))
        {
            throw new UnauthorizedAccessException("forbidden");
        }
    }

    private static async Task<ClaimsPrincipal?> ParseAndValidateJwtAsync(this HttpRequestData req)
    {
        if (req.Headers.TryGetValues("X-Clerk-Token", out var headerClerk))
        {
            var authHeader = headerClerk.LastOrDefault();

            if (!string.IsNullOrEmpty(authHeader) && authHeader.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
            {
                var token = authHeader["Bearer ".Length..];

                string[] authorizedParties = string.Equals(Environment.GetEnvironmentVariable("AZURE_FUNCTIONS_ENVIRONMENT"), "Development", StringComparison.OrdinalIgnoreCase)
                    ? ["https://localhost:7272", "https://streamingdiscovery.com"]
                    : ["https://streamingdiscovery.com"];

                var options = new VerifyTokenOptions(
                    secretKey: ApiStartup.Configurations.ClerkAuth?.SecretKey,
                    authorizedParties: authorizedParties,
                    clockSkewInMs: 10_000
                );

                var result = await VerifyToken.VerifyTokenAsync(token, options);

                var claims = new List<Claim>
                {
                    new("user_id", result.Claims.FirstOrDefault(c => string.Equals(c.Type, ClaimTypes.NameIdentifier, StringComparison.OrdinalIgnoreCase))?.Value ?? ""),
                    new("email", result.Claims.FirstOrDefault(c => string.Equals(c.Type, ClaimTypes.Email, StringComparison.OrdinalIgnoreCase))?.Value ?? ""),
                    new("name", result.Claims.FirstOrDefault(c => string.Equals(c.Type, "name", StringComparison.OrdinalIgnoreCase))?.Value ?? ""),
                };

                var metadata = result.Claims.FirstOrDefault(c => string.Equals(c.Type, "metadata", StringComparison.OrdinalIgnoreCase))?.Value;

                if (metadata is not null)
                {
                    using var document = JsonDocument.Parse(metadata);

                    if (document.RootElement.TryGetProperty("role", out var role))
                    {
                        var roleValue = role.GetString();

                        if (!string.IsNullOrWhiteSpace(roleValue))
                        {
                            claims.Add(new Claim(ClaimTypes.Role, roleValue));
                        }
                    }
                }

                return new ClaimsPrincipal(new ClaimsIdentity(claims, "clerk"));
            }
        }

        return null;
    }
}