using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Reqviora.Infrastructure.Services;

public sealed record InventoryObject(string Key, DateTimeOffset ModifiedAt, string Version);
public sealed record PrivateInventoryPage(string Scope, InventoryObject[] Objects, int Ignored, bool Truncated);
public sealed record PrivateInventoryBatch(InventoryObject[] Objects, int Ignored, string? Continuation);

public interface IPrivateObjectInventory
{
    string InventoryScope { get; }
    Task<PrivateInventoryPage> ListAsync(DateOnly day, CancellationToken ct);
    Task<PrivateInventoryBatch> ListPageAsync(DateOnly day, int limit, string? continuation, CancellationToken ct);
}

internal static partial class StorageInventoryRules
{
    internal const int MaxEntries = 500;

    internal static string Prefix(DateOnly day) => day.ToString("yyyy/MM/dd", CultureInfo.InvariantCulture);
    internal static string Hash(string input) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(input)));

    [GeneratedRegex(@"\A[a-fA-F0-9]{32}(\.[A-Za-z0-9]{1,12})?\z", RegexOptions.CultureInvariant)]
    internal static partial Regex ManagedFileName();
}
