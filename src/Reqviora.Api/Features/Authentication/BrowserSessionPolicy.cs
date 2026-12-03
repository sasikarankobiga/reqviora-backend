namespace Reqviora.Api.Features.Authentication;

public static class BrowserSessionPolicy
{
    public static bool Allows(HttpRequest request, IReadOnlyCollection<string> allowedOrigins)
    {
        // Browser-controlled Origin plus a required non-simple request header:
        // HTML forms cannot submit this header, and CORS preflight is exact-origin only.
        if (!request.IsHttps || request.Headers.Origin.Count != 1 ||
            request.Headers["X-Reqviora-Browser"].Count != 1 ||
            request.Headers["X-Reqviora-Browser"].ToString() != "1")
            return false;
        var origin = request.Headers.Origin.ToString();
        return Uri.TryCreate(origin, UriKind.Absolute, out var uri) &&
            uri.Scheme == Uri.UriSchemeHttps &&
            string.IsNullOrEmpty(uri.UserInfo) &&
            origin == uri.GetLeftPart(UriPartial.Authority) &&
            allowedOrigins.Contains(origin, StringComparer.Ordinal);
    }

    public static CookieOptions Cookie(DateTimeOffset? expires = null) => new()
    {
        HttpOnly = true,
        Secure = true,
        SameSite = SameSiteMode.Strict,
        Path = "/",
        IsEssential = true,
        Expires = expires
    };
}
