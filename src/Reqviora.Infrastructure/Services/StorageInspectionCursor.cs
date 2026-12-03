using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;

namespace Reqviora.Infrastructure.Services;

internal sealed record StorageInspectionCursor(Guid Actor, DateOnly Day, string Scope, int PageSize,
    bool RecordQuarantine, string Continuation, string? LastKey, long ExpiresUnix)
{
    private const string Purpose = "Reqviora.Storage.OrphanPage.v1";

    internal string Protect(IDataProtectionProvider protection) =>
        protection.CreateProtector(Purpose).Protect(JsonSerializer.Serialize(this));

    internal static StorageInspectionCursor Read(IDataProtectionProvider protection, string token,
        Guid actor, DateOnly day, string scope, int pageSize, bool record, DateTimeOffset now)
    {
        const string message = "The storage cursor is invalid or expired. Start a new inspection.";
        try
        {
            if (token.Length > 4096) throw new ArgumentException(message);
            var cursor = JsonSerializer.Deserialize<StorageInspectionCursor>(protection.CreateProtector(Purpose).Unprotect(token));
            if (cursor is null || cursor.Actor != actor || cursor.Day != day || cursor.Scope != scope ||
                cursor.PageSize != pageSize || cursor.RecordQuarantine != record || cursor.ExpiresUnix <= now.ToUnixTimeSeconds() ||
                cursor.Continuation is not { Length: > 0 and <= 2048 })
                throw new ArgumentException(message);
            return cursor;
        }
        catch (Exception exception) when (exception is CryptographicException or JsonException or FormatException)
        {
            throw new ArgumentException(message);
        }
    }
}
