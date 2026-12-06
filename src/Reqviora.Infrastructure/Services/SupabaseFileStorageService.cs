using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Options;
using Reqviora.Application.Common.Interfaces;

namespace Reqviora.Infrastructure.Services;

public sealed class SupabaseFileStorageService(
    HttpClient http,
    IOptions<StorageOptions> options,
    IFileThreatScanner threatScanner) : IFileStorageService, IPrivateObjectInventory
{
    public string InventoryScope => StorageInventoryRules.Hash("supabase\n" + http.BaseAddress + "\n" + options.Value.SupabaseBucket);

    public async Task<string> SaveAsync(Stream content, string fileName, CancellationToken cancellationToken = default)
    {
        var value = ValidateOptions();
        using var buffer = await StorageUploadBuffer.ReadAsync(content, value.MaxFileBytes, cancellationToken);
        var scan = await threatScanner.ScanAsync(buffer, cancellationToken);
        if (scan.Status == FileThreatScanStatus.Infected)
            throw new InvalidDataException("File was rejected by antivirus scanning.");
        if (scan.Status == FileThreatScanStatus.Unavailable && value.RequireAntivirus)
            throw new IOException("The antivirus scanner is unavailable.");

        var extension = Path.GetExtension(Path.GetFileName(fileName));
        var prefix = StorageInventoryRules.Prefix(DateOnly.FromDateTime(DateTime.UtcNow));
        var path = $"{prefix}/{Guid.NewGuid():N}{extension}";
        buffer.Position = 0;
        using var request = Authorized(HttpMethod.Post, ObjectRoute(value, path), value);
        request.Headers.TryAddWithoutValidation("x-upsert", "false");
        request.Content = new StreamContent(buffer);
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        if (!response.IsSuccessStatusCode)
            throw new IOException($"Private object upload failed with status {(int)response.StatusCode}.");
        return path;
    }

    public async Task<Stream> OpenReadAsync(string storagePath, CancellationToken cancellationToken = default)
    {
        var value = ValidateOptions();
        using var request = Authorized(HttpMethod.Get, ObjectRoute(value, ValidatePath(storagePath)), value);
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        if (!response.IsSuccessStatusCode)
            throw new IOException($"Private object download failed with status {(int)response.StatusCode}.");
        await using var remote = await response.Content.ReadAsStreamAsync(cancellationToken);
        var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = await remote.ReadAsync(chunk, cancellationToken)) > 0)
        {
            if (buffer.Length + read > value.MaxFileBytes)
            {
                await buffer.DisposeAsync();
                throw new InvalidDataException("Stored object exceeds the configured size limit.");
            }
            await buffer.WriteAsync(chunk.AsMemory(0, read), cancellationToken);
        }
        buffer.Position = 0;
        return buffer;
    }

    public async Task DeleteAsync(string storagePath, CancellationToken cancellationToken = default)
    {
        var value = ValidateOptions();
        using var request = Authorized(HttpMethod.Delete,
            $"storage/v1/object/{Escape(value.SupabaseBucket)}", value);
        request.Content = JsonContent.Create(new { prefixes = new[] { ValidatePath(storagePath) } });
        using var response = await http.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode && response.StatusCode != System.Net.HttpStatusCode.NotFound)
            throw new IOException($"Private object deletion failed with status {(int)response.StatusCode}.");
    }

    public async Task<Uri?> CreateSignedReadUrlAsync(
        string storagePath,
        TimeSpan lifetime,
        CancellationToken cancellationToken = default)
    {
        var value = ValidateOptions();
        var seconds = (int)Math.Clamp(lifetime.TotalSeconds, 30, value.SignedUrlSeconds);
        using var request = Authorized(HttpMethod.Post,
            $"storage/v1/object/sign/{Escape(value.SupabaseBucket)}/{EscapePath(ValidatePath(storagePath))}", value);
        request.Content = JsonContent.Create(new { expiresIn = seconds });
        using var response = await http.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
            throw new IOException($"Signed URL creation failed with status {(int)response.StatusCode}.");
        using var json = await JsonDocument.ParseAsync(
            await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
        var signed = json.RootElement.GetProperty("signedURL").GetString();
        if (string.IsNullOrWhiteSpace(signed)) throw new InvalidDataException("Storage returned no signed URL.");
        var expectedPath = $"/storage/v1/object/sign/{Escape(value.SupabaseBucket)}/{EscapePath(ValidatePath(storagePath))}";
        var relative = signed.StartsWith("/storage/v1/", StringComparison.Ordinal)
            ? signed : "/storage/v1" + signed;
        if (!Uri.TryCreate(http.BaseAddress!, relative, out var url) ||
            url.Scheme != Uri.UriSchemeHttps ||
            !string.Equals(url.Authority, http.BaseAddress!.Authority, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(url.AbsolutePath, expectedPath, StringComparison.Ordinal) ||
            !url.Query.StartsWith("?token=", StringComparison.Ordinal) ||
            url.Query.Length <= "?token=".Length || url.Fragment.Length != 0)
            throw new InvalidDataException("Storage returned an invalid signed URL.");
        return url;
    }

    public async Task<PrivateInventoryPage> ListAsync(DateOnly day, CancellationToken ct)
    {
        var value = ValidateOptions();
        var prefix = StorageInventoryRules.Prefix(day);
        var scope = InventoryScope;
        const int pageSize = 100;
        var objects = new List<InventoryObject>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var ignored = 0;
        for (var offset = 0; offset <= StorageInventoryRules.MaxEntries; offset += pageSize)
        {
            using var request = Authorized(HttpMethod.Post, $"storage/v1/object/list/{Escape(value.SupabaseBucket)}", value);
            request.Content = JsonContent.Create(new { prefix, limit = pageSize, offset,
                sortBy = new { column = "name", order = "asc" } });
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
            if (!response.IsSuccessStatusCode) throw new IOException($"Private inventory returned HTTP {(int)response.StatusCode}.");
            var body = await ExternalProviderProtocol.ReadBoundedAsync(response.Content, "Storage", 2_000_000, ct);
            using var json = JsonDocument.Parse(body, new JsonDocumentOptions { MaxDepth = 24, AllowDuplicateProperties = false });
            if (json.RootElement.ValueKind != JsonValueKind.Array || json.RootElement.GetArrayLength() > pageSize)
                throw new InvalidDataException("Invalid private inventory response.");
            foreach (var item in json.RootElement.EnumerateArray())
            {
                if (objects.Count + ignored == StorageInventoryRules.MaxEntries)
                    return new(scope, objects.ToArray(), ignored, true);
                if (item.ValueKind != JsonValueKind.Object || !item.TryGetProperty("name", out var name) ||
                    name.ValueKind != JsonValueKind.String || !StorageInventoryRules.ManagedFileName().IsMatch(name.GetString()!) ||
                    !item.TryGetProperty("id", out var id) || id.ValueKind != JsonValueKind.String ||
                    !id.TryGetGuid(out var objectId) || !item.TryGetProperty("updated_at", out var date) ||
                    date.ValueKind != JsonValueKind.String || !date.TryGetDateTimeOffset(out var changed))
                {
                    ignored++;
                    continue;
                }
                var key = prefix + "/" + name.GetString();
                if (!seen.Add(key)) throw new InvalidDataException("Private inventory changed while paging.");
                if (item.TryGetProperty("created_at", out var created) && created.ValueKind == JsonValueKind.String &&
                    created.TryGetDateTimeOffset(out var createdAt) && createdAt > changed)
                    changed = createdAt;
                objects.Add(new(key, changed, $"{objectId:N}:{changed.UtcTicks}"));
            }
            if (json.RootElement.GetArrayLength() < pageSize) return new(scope, objects.ToArray(), ignored, false);
        }
        return new(scope, objects.ToArray(), ignored, true);
    }

    public async Task<PrivateInventoryBatch> ListPageAsync(DateOnly day, int limit, string? continuation, CancellationToken ct)
    {
        var value = ValidateOptions();
        var prefix = StorageInventoryRules.Prefix(day) + "/";
        using var request = Authorized(HttpMethod.Post, $"storage/v1/object/list-v2/{Escape(value.SupabaseBucket)}", value);
        request.Content = JsonContent.Create(new { prefix, limit, cursor = continuation, with_delimiter = false,
            sortBy = new { column = "name", order = "asc" } },
            options: new JsonSerializerOptions(JsonSerializerDefaults.Web)
                { DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull });
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        if (!response.IsSuccessStatusCode)
            throw new IOException($"Paginated private inventory returned HTTP {(int)response.StatusCode}.");
        var body = await ExternalProviderProtocol.ReadBoundedAsync(response.Content, "Storage", 2_000_000, ct);
        using var json = JsonDocument.Parse(body, new JsonDocumentOptions { MaxDepth = 24, AllowDuplicateProperties = false });
        var root = json.RootElement;
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("objects", out var rows) ||
            rows.ValueKind != JsonValueKind.Array || rows.GetArrayLength() > limit ||
            !root.TryGetProperty("hasNext", out var more) || more.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            throw new InvalidDataException("Invalid paginated private inventory response.");

        string? next = null;
        if (more.GetBoolean())
        {
            if (!root.TryGetProperty("nextCursor", out var cursor) || cursor.ValueKind != JsonValueKind.String ||
                cursor.GetString() is not { Length: > 0 and <= 2048 } nextValue || nextValue == continuation)
                throw new InvalidDataException("Invalid private inventory continuation.");
            next = nextValue;
        }
        var objects = new List<InventoryObject>();
        var ignored = 0;
        foreach (var row in rows.EnumerateArray())
        {
            if (row.ValueKind != JsonValueKind.Object || !row.TryGetProperty("name", out var name) ||
                name.ValueKind != JsonValueKind.String || name.GetString() is not { } key ||
                !key.StartsWith(prefix, StringComparison.Ordinal) || !StorageInventoryRules.ManagedFileName().IsMatch(key[prefix.Length..]) ||
                !row.TryGetProperty("id", out var id) || id.ValueKind != JsonValueKind.String || !id.TryGetGuid(out var objectId) ||
                !row.TryGetProperty("updated_at", out var date) || date.ValueKind != JsonValueKind.String ||
                !date.TryGetDateTimeOffset(out var changed))
            {
                ignored++;
                continue;
            }
            if (row.TryGetProperty("created_at", out var created) && created.ValueKind == JsonValueKind.String &&
                created.TryGetDateTimeOffset(out var createdAt) && createdAt > changed)
                changed = createdAt;
            objects.Add(new(key, changed, $"{objectId:N}:{changed.UtcTicks}"));
        }
        return new(objects.ToArray(), ignored, next);
    }

    private StorageOptions ValidateOptions()
    {
        var value = options.Value;
        if (http.BaseAddress is null || http.BaseAddress.Scheme != Uri.UriSchemeHttps ||
            string.IsNullOrWhiteSpace(value.SupabaseBucket) || string.IsNullOrWhiteSpace(value.SupabaseServiceKey) ||
            value.SignedUrlSeconds is < 30 or > 900)
            throw new InvalidOperationException("Supabase private storage is not securely configured.");
        return value;
    }

    private HttpRequestMessage Authorized(HttpMethod method, string route, StorageOptions value)
    {
        var request = new HttpRequestMessage(method, route);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", value.SupabaseServiceKey);
        request.Headers.TryAddWithoutValidation("apikey", value.SupabaseServiceKey);
        return request;
    }

    private static string ObjectRoute(StorageOptions value, string path) =>
        $"storage/v1/object/{Escape(value.SupabaseBucket)}/{EscapePath(path)}";
    private static string Escape(string value) => Uri.EscapeDataString(value);
    private static string EscapePath(string path) => string.Join('/', path.Split('/').Select(Escape));
    private static string ValidatePath(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || path.Contains('\\') || Path.IsPathRooted(path) ||
            path.Split('/').Any(part => part is "" or "." or ".."))
            throw new InvalidDataException("Invalid storage path.");
        return path;
    }
}
