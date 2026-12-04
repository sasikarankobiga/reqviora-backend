using System.Net;
using Reqviora.Infrastructure.Services;

namespace Reqviora.Infrastructure.Tests;

public sealed class StitchAssetRefreshTests
{
    private const string Original = "https://storage.googleapis.com/fixture?signature=old";

    [Theory]
    [InlineData(Original, "HTTP_401_LINK_UNCHANGED", 1)]
    [InlineData(null, "HTTP_401_LINK_MISSING", 1)]
    [InlineData("https://storage.googleapis.com/fixture?signature=new", "HTTP_401_AFTER_REFRESH", 2)]
    [InlineData("https://storage.googleapis.com/fixture#extra", "UNSUPPORTED_HOST", 1)]
    public async Task Rejected_links_are_refreshed_once_without_disclosing_urls(
        string? replacement, string reason, int requests)
    {
        var handler = new RejectedAsset(HttpStatusCode.Unauthorized);
        using var client = new HttpClient(handler);
        var refreshes = 0;
        var error = await Assert.ThrowsAsync<ExternalProviderException>(() =>
            StitchHtmlAssetClient.ReadAsync(client, Original, _ =>
            {
                refreshes++;
                return Task.FromResult(replacement);
            }, default));
        Assert.Equal(1, refreshes);
        Assert.Equal(requests, handler.Requests);
        Assert.Equal("STITCH_ASSET_UNAVAILABLE", error.Code);
        Assert.Equal($"Stitch HTML unavailable ({reason}).", error.Message);
    }

    [Fact]
    public async Task Rate_limit_is_reported_without_an_automatic_refresh()
    {
        var handler = new RejectedAsset(HttpStatusCode.TooManyRequests);
        using var client = new HttpClient(handler);
        var error = await Assert.ThrowsAsync<ExternalProviderException>(() =>
            StitchHtmlAssetClient.ReadAsync(client, Original, _ => throw new InvalidOperationException(), default));
        Assert.Equal("Stitch HTML unavailable (HTTP_429).", error.Message);
        Assert.Equal(1, handler.Requests);
    }

    private sealed class RejectedAsset(HttpStatusCode status) : HttpMessageHandler
    {
        public int Requests { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Requests++;
            Assert.Null(request.Headers.Authorization);
            Assert.False(request.Headers.Contains("X-Goog-Api-Key"));
            Assert.False(request.Headers.Contains("Cookie"));
            return Task.FromResult(new HttpResponseMessage(status)
            {
                Content = new StringContent("Private provider response")
            });
        }
    }
}
