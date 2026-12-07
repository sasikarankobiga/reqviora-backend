using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.Extensions.Options;
using Reqviora.Application.Common.Interfaces;
using Reqviora.Infrastructure.Services;
using Xunit.Sdk;

namespace Reqviora.Infrastructure.Tests;

public sealed partial class LiveInputProviderAcceptanceTests
{
    private const string AcceptanceBucket = "reqviora-acceptance";

    [LiveProviderFact("supabase")]
    public async Task Supabase_private_bucket_round_trip()
    {
        var endpoint = Required("SUPABASE_ACCEPTANCE_URL");
        if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var origin) ||
            origin.AbsolutePath != "/" || origin.Scheme != Uri.UriSchemeHttps ||
            !origin.IsDefaultPort || origin.UserInfo.Length != 0 ||
            origin.Query.Length != 0 || origin.Fragment.Length != 0 ||
            !origin.IdnHost.EndsWith(".supabase.co", StringComparison.Ordinal))
            throw new XunitException("An explicitly authorized hosted Supabase staging origin is required.");
        var key = Required("SUPABASE_ACCEPTANCE_SERVICE_KEY");
        using var http = Client(endpoint);
        using var anonymous = Client(endpoint);
        var options = Options.Create(new StorageOptions
        {
            Provider = "Supabase", SupabaseBucket = AcceptanceBucket, SupabaseServiceKey = key,
            MaxFileBytes = 4096, SignedUrlSeconds = 60, RequireAntivirus = true
        });
        var storage = new SupabaseFileStorageService(http, options, new SyntheticOnlyScanner());
        await SafeStage("Supabase private bucket preflight", async ct =>
        {
            using var request = AuthorizedFixtureRequest("storage/v1/bucket/" + AcceptanceBucket, key);
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
            response.EnsureSuccessStatusCode();
            var body = await ExternalProviderProtocol.ReadBoundedAsync(response.Content, "Storage", 32_000, ct);
            using var json = JsonDocument.Parse(body);
            if (json.RootElement.GetProperty("id").GetString() != AcceptanceBucket ||
                json.RootElement.GetProperty("public").ValueKind != JsonValueKind.False)
                throw new InvalidDataException();
        });

        string? path = null;
        var payload = Guid.NewGuid().ToByteArray();
        try
        {
            await SafeStage("Supabase private upload and download", async ct =>
            {
                using var source = new MemoryStream(payload);
                path = await storage.SaveAsync(source, "synthetic-acceptance.bin", ct);
                await using var downloaded = await storage.OpenReadAsync(path, ct);
                using var copy = new MemoryStream();
                await downloaded.CopyToAsync(copy, ct);
                if (!copy.ToArray().AsSpan().SequenceEqual(payload))
                    throw new InvalidDataException();

                // Establish that both fresh-read routes work for this exact object
                // before relying on their absence responses during cleanup.
                using var metadata = FreshFixtureRequest(
                    $"storage/v1/object/info/{AcceptanceBucket}/{path}", key);
                using var present = await http.SendAsync(metadata, HttpCompletionOption.ResponseHeadersRead, ct);
                present.EnsureSuccessStatusCode();
                using var fresh = FreshFixtureRequest(
                    $"storage/v1/object/{AcceptanceBucket}/{path}", key);
                using var freshResponse = await http.SendAsync(fresh, HttpCompletionOption.ResponseHeadersRead, ct);
                freshResponse.EnsureSuccessStatusCode();
                await using var freshStream = await freshResponse.Content.ReadAsStreamAsync(ct);
                var freshBytes = new byte[payload.Length + 1];
                var freshCount = await freshStream.ReadAtLeastAsync(freshBytes, freshBytes.Length, false, ct);
                if (freshCount != payload.Length || !freshBytes.AsSpan(0, freshCount).SequenceEqual(payload))
                    throw new InvalidDataException();
            });

            await SafeStage("Supabase anonymous denial and signed read", async ct =>
            {
                foreach (var route in new[] { "storage/v1/object/public/", "storage/v1/object/" })
                {
                    using var denied = await anonymous.GetAsync(
                        $"{route}{AcceptanceBucket}/{path}", HttpCompletionOption.ResponseHeadersRead, ct);
                    if (denied.StatusCode is not (HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized or
                        HttpStatusCode.Forbidden or HttpStatusCode.NotFound))
                        throw new InvalidDataException();
                }

                var signed = await storage.CreateSignedReadUrlAsync(path!, TimeSpan.FromSeconds(60), ct);
                if (signed is null || signed.Scheme != Uri.UriSchemeHttps ||
                    signed.IdnHost != origin.IdnHost || !signed.IsDefaultPort || signed.UserInfo.Length != 0 ||
                    signed.Fragment.Length != 0 ||
                    signed.AbsolutePath != $"/storage/v1/object/sign/{AcceptanceBucket}/{path}" ||
                    string.IsNullOrEmpty(signed.Query))
                    throw new InvalidDataException();
                using var result = await anonymous.GetAsync(signed, HttpCompletionOption.ResponseHeadersRead, ct);
                result.EnsureSuccessStatusCode();
                await using var stream = await result.Content.ReadAsStreamAsync(ct);
                var received = new byte[payload.Length + 1];
                var count = await stream.ReadAtLeastAsync(received, received.Length, false, ct);
                if (count != payload.Length || !received.AsSpan(0, count).SequenceEqual(payload))
                    throw new InvalidDataException();
            });

            await SafeStage("Supabase paginated private inventory", async ct =>
            {
                var day = DateOnly.ParseExact(path![..10], "yyyy/MM/dd", CultureInfo.InvariantCulture);
                string? cursor = null;
                for (var page = 0; page < 10; page++)
                {
                    var batch = await storage.ListPageAsync(day, 100, cursor, ct);
                    if (batch.Objects.Any(item => item.Key == path)) return;
                    cursor = batch.Continuation;
                    if (cursor is null) break;
                }
                throw new InvalidDataException();
            });
        }
        finally
        {
            // Only the exact object returned by this run is eligible for cleanup.
            // Never delete pre-existing objects in the staging bucket.
            if (path is not null)
                await SafeStage("Supabase synthetic object cleanup", async ct =>
                {
                    await storage.DeleteAsync(path!, ct);
                    // A previously downloaded object can still be served by the CDN.
                    // Check the metadata and a fresh, cache-busted object read; a successful
                    // DELETE alone is not sufficient. Keep retries bounded and fail closed.
                    for (var attempt = 0; attempt <= 12; attempt++)
                    {
                        using var metadata = FreshFixtureRequest(
                            $"storage/v1/object/info/{AcceptanceBucket}/{path}", key);
                        using var info = await http.SendAsync(metadata, HttpCompletionOption.ResponseHeadersRead, ct);
                        using var request = FreshFixtureRequest(
                            $"storage/v1/object/{AcceptanceBucket}/{path}", key);
                        using var missing = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
                        var metadataMissing = IsFixtureMissing(info.StatusCode);
                        var objectMissing = IsFixtureMissing(missing.StatusCode);
                        if (metadataMissing && objectMissing) return;
                        if ((!metadataMissing && !info.IsSuccessStatusCode) ||
                            (!objectMissing && !missing.IsSuccessStatusCode))
                            throw new InvalidDataException();
                        if (attempt < 12) await Task.Delay(TimeSpan.FromSeconds(5), ct);
                    }
                    throw new InvalidDataException("Deleted synthetic object remains accessible through fresh reads.");
                });
        }
    }

    private static HttpRequestMessage AuthorizedFixtureRequest(string route, string key)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, route);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        request.Headers.TryAddWithoutValidation("apikey", key);
        return request;
    }

    private static HttpRequestMessage FreshFixtureRequest(string route, string key)
    {
        var request = AuthorizedFixtureRequest($"{route}?cacheNonce={Guid.NewGuid():N}", key);
        request.Headers.CacheControl = new CacheControlHeaderValue { NoCache = true, NoStore = true };
        return request;
    }

    private static bool IsFixtureMissing(HttpStatusCode status) =>
        status is HttpStatusCode.BadRequest or HttpStatusCode.NotFound;

    // Only a locally generated 16-byte fixture is supplied. Real antivirus
    // behavior is exercised by the independent isolated ClamAV CI test.
    private sealed class SyntheticOnlyScanner : IFileThreatScanner
    {
        public Task<FileThreatScanResult> ScanAsync(Stream content, CancellationToken cancellationToken = default)
            => Task.FromResult(new FileThreatScanResult(content.Length == 16
                ? FileThreatScanStatus.Clean : FileThreatScanStatus.Unavailable));
    }
}
