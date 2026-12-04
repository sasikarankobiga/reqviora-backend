namespace Reqviora.Infrastructure.Services;

internal static class StitchHtmlAssetClient
{
    // The signed URL is the credential for the download. MCP headers and cookies belong to
    // the MCP client only. The dedicated asset client also disables automatic redirects and logging.
    internal static async Task<string> ReadAsync(HttpClient assets, string? value,
        Func<CancellationToken, Task<string?>>? refresh, CancellationToken ct)
    {
        var first = ParseUrl(value);
        var result = await DownloadAsync(assets, first, ct);
        if (result.Html is { } html) return html;

        if (refresh is null || result.Status is not (401 or 403 or 404 or 410))
            throw Failure($"HTTP_{result.Status}");

        // Re-fetch the same screen through its authorized MCP session. Never re-sign a URL
        // ourselves, repeat generation, or retry identical links that the asset endpoint rejected.
        var replacement = await refresh(ct);
        if (string.IsNullOrWhiteSpace(replacement))
            throw Failure($"HTTP_{result.Status}_LINK_MISSING");
        var next = ParseUrl(replacement);
        ValidateUrl(next);
        if (first.Equals(next))
            throw Failure($"HTTP_{result.Status}_LINK_UNCHANGED");

        var refreshed = await DownloadAsync(assets, next, ct);
        return refreshed.Html ?? throw Failure($"HTTP_{refreshed.Status}_AFTER_REFRESH");
    }

    internal static Task<string> ReadAsync(HttpClient assets, string? value, CancellationToken ct) =>
        ReadAsync(assets, value, null, ct);

    private static async Task<(string? Html, int Status)> DownloadAsync(HttpClient assets, Uri uri,
        CancellationToken ct)
    {
        for (var hop = 0; hop <= 3; hop++)
        {
            ValidateUrl(uri);
            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            request.Headers.Accept.ParseAdd("text/html");
            request.Headers.Accept.ParseAdd("application/octet-stream");
            request.Headers.Accept.ParseAdd("text/plain;q=0.8");
            using var response = await assets.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
            var status = (int)response.StatusCode;
            if (status is 301 or 302 or 303 or 307 or 308)
            {
                if (hop == 3) throw Failure("REDIRECT_LIMIT");
                if (response.Headers.Location is not { } location || !Uri.TryCreate(uri, location, out var next))
                    throw Failure("INVALID_REDIRECT");
                uri = next;
                continue;
            }
            if (status != 200) return (null, status);

            var media = response.Content.Headers.ContentType?.MediaType?.ToLowerInvariant();
            if (media is not ("text/html" or "application/octet-stream" or "text/plain"))
                throw Failure("UNSUPPORTED_CONTENT_TYPE");
            var html = await ExternalProviderProtocol.ReadBoundedAsync(response.Content, "Stitch", 500_000, ct);
            if (!html.TrimStart().StartsWith('<')) throw Failure("NOT_HTML");
            return (html, status);
        }
        throw Failure("REDIRECT_LIMIT");
    }

    private static Uri ParseUrl(string? value)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri)) throw Failure("MISSING_URL");
        return uri;
    }

    private static void ValidateUrl(Uri uri)
    {
        if (uri.Scheme == Uri.UriSchemeHttps && uri.IdnHost == "accounts.google.com")
            throw Failure("SIGN_IN_REQUIRED");
        if (uri.Scheme != Uri.UriSchemeHttps || !uri.IsDefaultPort || uri.UserInfo.Length != 0 ||
            uri.Fragment.Length != 0 || uri.IdnHost is not
            ("storage.googleapis.com" or "stitch.googleapis.com" or "stitch.google.com" or
             "stitch.withgoogle.com" or "contribution.usercontent.google.com"))
            throw Failure("UNSUPPORTED_HOST");
    }

    private static ExternalProviderException Failure(string reason) =>
        new("STITCH_ASSET_UNAVAILABLE", $"Stitch HTML unavailable ({reason}).");
}
