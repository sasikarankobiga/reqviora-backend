using Reqviora.Domain.Common;

namespace Reqviora.Domain.Entities;

public sealed class User : AggregateRoot, IBusinessReference
{
    public string? ReferenceId { get; private set; }
    public string Email { get; set; } = string.Empty;
    public string NormalizedEmail { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string? ProfileImageStoragePath { get; set; }
    public string? ProfileImageMediaType { get; set; }
    public bool EmailVerified { get; set; }
    public Guid? RoleId { get; set; }
    public bool MfaEnabled { get; set; }
    public string? MfaSecretProtected { get; set; }
    public string? RecoveryCodeHashes { get; set; }
    public int SessionVersion { get; set; }
    public bool IsDisabled { get; set; }
    public DateTimeOffset? DisabledAt { get; set; }
    public string? DisabledReason { get; set; }
}
