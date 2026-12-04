using Microsoft.EntityFrameworkCore;
using Reqviora.Domain.Entities;

namespace Reqviora.Infrastructure.Persistence;

public class ReqvioraDbContext : DbContext
{
    public ReqvioraDbContext(DbContextOptions<ReqvioraDbContext> options) : base(options) { }

    protected ReqvioraDbContext(DbContextOptions options) : base(options) { }

    public DbSet<Approval> Approvals => Set<Approval>();
    // Rashmina - Approved Revision Snapshot (Task 8)
    public DbSet<ApprovedRevision> ApprovedRevisions
        => Set<ApprovedRevision>();
    public DbSet<Blueprint> Blueprints => Set<Blueprint>();

    // Rashmina - Blueprint Version History (Task 6)
    public DbSet<BlueprintVersion> BlueprintVersions
        => Set<BlueprintVersion>();
    public DbSet<ValidationRun> ValidationRuns => Set<ValidationRun>();
    public DbSet<ValidationFinding> ValidationFindings => Set<ValidationFinding>();
    public DbSet<Component> Components => Set<Component>();
    public DbSet<Feature> Features => Set<Feature>();
    public DbSet<NavigationRoute> NavigationRoutes => Set<NavigationRoute>();
    public DbSet<Project> Projects => Set<Project>();
    public DbSet<ProjectPaymentOrder> ProjectPaymentOrders => Set<ProjectPaymentOrder>();
    public DbSet<PaymentRefundRequest> PaymentRefundRequests => Set<PaymentRefundRequest>();
    public DbSet<ProjectDocument> ProjectDocuments => Set<ProjectDocument>();
    public DbSet<ProjectDocumentSegment> ProjectDocumentSegments => Set<ProjectDocumentSegment>();
    public DbSet<Requirement> Requirements => Set<Requirement>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<AccountActionToken> AccountActionTokens => Set<AccountActionToken>();
    public DbSet<Role> Roles => Set<Role>();
    public DbSet<Screen> Screens => Set<Screen>();
    public DbSet<User> Users => Set<User>();
    public DbSet<LoginAudit> LoginAudits => Set<LoginAudit>();
    public DbSet<AuditEvent> AuditEvents => Set<AuditEvent>();
    public DbSet<AiJob> AiJobs => Set<AiJob>();
    public DbSet<AiUsageAttempt> AiUsageAttempts => Set<AiUsageAttempt>();
    public DbSet<PrivacyRequest> PrivacyRequests => Set<PrivacyRequest>();
    public DbSet<RateLimitBucket> RateLimitBuckets => Set<RateLimitBucket>();
    public DbSet<StorageOrphanObservation> StorageOrphanObservations => Set<StorageOrphanObservation>();
    public DbSet<StorageOrphanEvent> StorageOrphanEvents => Set<StorageOrphanEvent>();
    public DbSet<VoiceTranscript> VoiceTranscripts => Set<VoiceTranscript>();
    public DbSet<VoiceTranscriptSegment> VoiceTranscriptSegments => Set<VoiceTranscriptSegment>();

    public DbSet<Workspace> Workspaces => Set<Workspace>();
    public DbSet<WorkspaceMember> WorkspaceMembers => Set<WorkspaceMember>();
    public DbSet<ProjectMember> ProjectMembers => Set<ProjectMember>();
    public DbSet<ProjectInvitation> ProjectInvitations => Set<ProjectInvitation>();
    public DbSet<ProjectDraft> ProjectDrafts => Set<ProjectDraft>();
 rashmina-integration
    // Rashmina - Draft Revision History (Task 9)
    public DbSet<DesignDraftVersion> DesignDraftVersions
        => Set<DesignDraftVersion>();
    // Rashmina - Requirement Traceability (Task 4)
    public DbSet<RequirementFeature> RequirementFeatures
        => Set<RequirementFeature>();

    // Rashmina - Feature and Screen Relationship (Task 5)
    public DbSet<FeatureScreen> FeatureScreens
        => Set<FeatureScreen>();

    public DbSet<ScreenAction> ScreenActions
        => Set<ScreenAction>();

    public DbSet<NavigationEdge> NavigationEdges
        => Set<NavigationEdge>();

    public DbSet<DesignDraftVersion> DesignDraftVersions => Set<DesignDraftVersion>();
    public DbSet<DraftRequirement> DraftRequirements => Set<DraftRequirement>();
    public DbSet<RequirementSourceEvidence> RequirementSourceEvidence => Set<RequirementSourceEvidence>();
    public DbSet<DraftFeature> DraftFeatures => Set<DraftFeature>();
    public DbSet<DraftFeatureRequirement> DraftFeatureRequirements => Set<DraftFeatureRequirement>();
    public DbSet<DraftScreen> DraftScreens => Set<DraftScreen>();
    public DbSet<DraftScreenFeature> DraftScreenFeatures => Set<DraftScreenFeature>();
    public DbSet<ScreenAction> ScreenActions => Set<ScreenAction>();
    public DbSet<NavigationEdge> NavigationEdges => Set<NavigationEdge>();
    public DbSet<ValidationRun> ValidationRuns => Set<ValidationRun>();
    public DbSet<ValidationTelemetry> ValidationTelemetry => Set<ValidationTelemetry>();
    public DbSet<PlatformSettingRevision> PlatformSettingRevisions => Set<PlatformSettingRevision>();
    public DbSet<ValidationFinding> ValidationFindings => Set<ValidationFinding>();
    public DbSet<ApprovedRevision> ApprovedRevisions => Set<ApprovedRevision>();
    public DbSet<ExportRecord> ExportRecords => Set<ExportRecord>();
    public DbSet<ExportJobDiagnostic> ExportJobDiagnostics => Set<ExportJobDiagnostic>();
    public DbSet<McpAccessGrant> McpAccessGrants => Set<McpAccessGrant>();
    public DbSet<SupportIncident> SupportIncidents => Set<SupportIncident>();
    public DbSet<SupportIncidentHistory> SupportIncidentHistory => Set<SupportIncidentHistory>();
    public DbSet<ProjectPricing> ProjectPricing => Set<ProjectPricing>();
    public DbSet<PaymentOrder> PaymentOrders => Set<PaymentOrder>();
    public DbSet<PaymentTransaction> PaymentTransactions => Set<PaymentTransaction>();
    public DbSet<ProjectEntitlement> ProjectEntitlements => Set<ProjectEntitlement>();
    public DbSet<PaymentRefund> PaymentRefunds => Set<PaymentRefund>();
    public DbSet<PaymentAuditRecord> PaymentAuditRecords => Set<PaymentAuditRecord>();
 develop

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.Entity<PrivacyRequest>(entity =>
        {
            entity.Property(x => x.Revision).IsConcurrencyToken();
            entity.HasIndex(x => new { x.UserId, x.Kind, x.Slot }).IsUnique();
            entity.HasIndex(x => new { x.State, x.ExpiresUnix });
            entity.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<AiUsageAttempt>(entity =>
        {
            entity.Property(x => x.Provider).HasMaxLength(40).IsRequired();
            entity.Property(x => x.Operation).HasMaxLength(80).IsRequired();
            entity.Property(x => x.Outcome).HasMaxLength(24).IsRequired();
            entity.HasIndex(x => new { x.ProjectId, x.StartedUnix });
            entity.HasIndex(x => x.RequestId);
            entity.HasIndex(x => x.StartedUnix);
        });
        modelBuilder.Entity<RateLimitBucket>(entity =>
        {
            entity.Property(x => x.Bucket).HasMaxLength(64);
            entity.HasKey(x => new { x.Bucket, x.Window });
            entity.HasIndex(x => x.Window);
        });
        modelBuilder.Entity<StorageOrphanObservation>(entity =>
        {
            entity.HasKey(x => x.ObjectId);
            entity.Property(x => x.ObjectId).HasMaxLength(64).IsUnicode(false);
            entity.Property(x => x.Scope).HasMaxLength(64).IsUnicode(false);
            entity.Property(x => x.Version).HasMaxLength(64).IsUnicode(false);
            entity.Property(x => x.Revision).IsConcurrencyToken();
            entity.HasIndex(x => new { x.Scope, x.DayNumber });
        });
        modelBuilder.Entity<StorageOrphanEvent>(entity =>
        {
            entity.Property(x => x.ObjectId).HasMaxLength(64).IsUnicode(false).IsRequired();
            entity.Property(x => x.Version).HasMaxLength(64).IsUnicode(false).IsRequired();
            entity.Property(x => x.PreviousVersion).HasMaxLength(64).IsUnicode(false);
            entity.HasIndex(x => new { x.ObjectId, x.OccurredUnix });
            entity.HasOne<StorageOrphanObservation>().WithMany().HasForeignKey(x => x.ObjectId)
                .OnDelete(DeleteBehavior.Restrict);
        });
        BusinessReferenceConfiguration.Configure(modelBuilder, Database.IsNpgsql(), Database.IsSqlServer());
        DraftPersistenceConfiguration.Configure(modelBuilder, Database.IsSqlServer());
        BillingPersistenceConfiguration.Configure(modelBuilder, Database.IsSqlServer());
        modelBuilder.Entity<PlatformSettingRevision>(entity =>
        {
            entity.HasKey(x => new { x.Key, x.Revision });
            entity.Property(x => x.Key).HasMaxLength(80);
            entity.Property(x => x.Reason).HasMaxLength(500);
            entity.HasOne<User>().WithMany().HasForeignKey(x => x.ChangedBy).OnDelete(DeleteBehavior.NoAction);
        });
        modelBuilder.Entity<SupportIncident>(entity =>
        {
            entity.HasIndex(x => x.Reference).IsUnique();
            entity.HasIndex(x => new { x.Status, x.Priority, x.UpdatedAtUnixTimeMilliseconds });
            entity.HasIndex(x => x.AssignedAdminId);
            entity.Property(x => x.Reference).HasMaxLength(30).IsRequired();
            entity.Property(x => x.Category).HasMaxLength(80).IsRequired();
            entity.Property(x => x.Priority).HasMaxLength(20).IsRequired();
            entity.Property(x => x.Status).HasMaxLength(20).IsRequired();
            entity.Property(x => x.CorrelationId).HasMaxLength(100);
            entity.Property(x => x.ResolutionNotes).HasMaxLength(1000);
            entity.Property(x => x.ConcurrencyToken).IsConcurrencyToken();
            entity.HasOne<User>().WithMany().HasForeignKey(x => x.ReporterId).OnDelete(DeleteBehavior.NoAction);
            entity.HasOne<User>().WithMany().HasForeignKey(x => x.AssignedAdminId).OnDelete(DeleteBehavior.NoAction);
        });
        modelBuilder.Entity<SupportIncidentHistory>(entity =>
        {
            entity.HasIndex(x => new { x.IncidentId, x.ChangedAtUnixTimeMilliseconds });
            entity.Property(x => x.Action).HasMaxLength(40).IsRequired();
            entity.Property(x => x.PreviousValue).HasMaxLength(100);
            entity.Property(x => x.NewValue).HasMaxLength(100);
            entity.Property(x => x.Notes).HasMaxLength(1000);
            entity.HasOne<SupportIncident>().WithMany().HasForeignKey(x => x.IncidentId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<User>().WithMany().HasForeignKey(x => x.ChangedBy).OnDelete(DeleteBehavior.NoAction);
        });
        ConfigureBilling(modelBuilder);
        modelBuilder.Entity<ProjectInvitation>(entity =>
        {
            var statusColumn = Database.IsSqlServer() ? "[Status]" : "\"Status\"";
            var roleColumn = Database.IsSqlServer() ? "[Role]" : "\"Role\"";
            entity.ToTable(table =>
            {
                table.HasCheckConstraint("CK_ProjectInvitations_Status",
                    $"{statusColumn} IN ('Pending','Accepted','Rejected','Revoked','Expired')");
                table.HasCheckConstraint("CK_ProjectInvitations_Role",
                    $"{roleColumn} IN ('Viewer','Editor')");
            });
            entity.HasIndex(x => x.TokenHash).IsUnique();
            entity.HasIndex(x => x.PendingRecipientKey).IsUnique()
                .HasFilter(Database.IsSqlServer()
                    ? "[PendingRecipientKey] IS NOT NULL"
                    : "\"PendingRecipientKey\" IS NOT NULL");
            entity.HasIndex(x => new { x.ProjectId, x.CreatedAtUnixTimeMilliseconds });
            entity.HasIndex(x => new { x.NormalizedRecipientEmail, x.Status });
            entity.Property(x => x.RecipientEmail).HasMaxLength(320).IsRequired();
            entity.Property(x => x.NormalizedRecipientEmail).HasMaxLength(320).IsRequired();
            entity.Property(x => x.Role).HasMaxLength(30).IsRequired();
            entity.Property(x => x.TokenHash).HasMaxLength(64).IsUnicode(false).IsRequired();
            entity.Property(x => x.PendingRecipientKey).HasMaxLength(353);
            entity.Property(x => x.Status).HasMaxLength(20).IsRequired();
            entity.Property(x => x.ConcurrencyToken).IsConcurrencyToken();
            entity.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<User>().WithMany().HasForeignKey(x => x.CreatedBy).OnDelete(DeleteBehavior.NoAction);
            entity.HasOne<User>().WithMany().HasForeignKey(x => x.AcceptedBy).OnDelete(DeleteBehavior.NoAction);
            entity.HasOne<User>().WithMany().HasForeignKey(x => x.RejectedBy).OnDelete(DeleteBehavior.NoAction);
            entity.HasOne<User>().WithMany().HasForeignKey(x => x.RevokedBy).OnDelete(DeleteBehavior.NoAction);
            entity.HasOne<ProjectInvitation>().WithMany().HasForeignKey(x => x.SupersedesInvitationId)
                .OnDelete(DeleteBehavior.NoAction);
        });

        modelBuilder.Entity<User>(entity =>
        {
            entity.HasIndex(user => user.NormalizedEmail).IsUnique();
rashmina-integration

            entity.Property(user => user.Email)
                .HasMaxLength(320)
                .IsRequired();

            entity.Property(user => user.NormalizedEmail)
                .HasMaxLength(320)
                .IsRequired();

            entity.Property(user => user.PasswordHash)
                .HasMaxLength(512)
                .IsRequired();

            entity.Property(user => user.DisplayName)
                .HasMaxLength(200)
                .IsRequired();

            entity.Property(user => user.Email).HasMaxLength(320).IsRequired();
            entity.Property(user => user.NormalizedEmail).HasMaxLength(320).IsRequired();
            entity.Property(user => user.PasswordHash).HasMaxLength(512).IsRequired();
            entity.Property(user => user.DisplayName).HasMaxLength(200).IsRequired();
            entity.Property(user => user.EmailVerified).HasDefaultValue(false);
            entity.Property(user => user.SessionVersion).HasDefaultValue(0);
            entity.Property(user => user.IsDisabled).HasDefaultValue(false);
            entity.Property(user => user.DisabledReason).HasMaxLength(500);
            entity.Property(user => user.RecoveryCodeHashes).IsConcurrencyToken();
            entity.Property(user => user.ProfileImageStoragePath).HasMaxLength(1000).IsConcurrencyToken();
            entity.Property(user => user.ProfileImageMediaType).HasMaxLength(100);
 develop
        });

        modelBuilder.Entity<RefreshToken>(entity =>
        {
            entity.HasIndex(token => token.TokenHash).IsUnique();
 rashmina-integration

            entity.HasIndex(token => new
            {
                token.UserId,
                token.ExpiresAt
            });

            entity.Property(token => token.TokenHash)
                .HasMaxLength(64)
                .IsRequired();

            entity.Property(token => token.ReplacedByTokenHash)
                .HasMaxLength(64);

            entity.HasIndex(token => new { token.UserId, token.ExpiresAt });
            entity.Property(token => token.TokenHash).HasMaxLength(64).IsRequired();
            entity.Property(token => token.ReplacedByTokenHash).HasMaxLength(64);
            entity.Property(token => token.RevokedAt).IsConcurrencyToken();
            entity.HasOne(token => token.User)
                .WithMany()
                .HasForeignKey(token => token.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });
 develop

        modelBuilder.Entity<AccountActionToken>(entity =>
        {
            entity.HasIndex(token => token.TokenHash).IsUnique();
            entity.HasIndex(token => new { token.UserId, token.Purpose, token.ExpiresAt });
            entity.Property(token => token.TokenHash).HasMaxLength(64).IsRequired();
            entity.Property(token => token.TargetValue).HasMaxLength(1000);
            entity.Property(token => token.AttemptCount).HasDefaultValue(0).IsConcurrencyToken();
            entity.Property(token => token.ConsumedAt).IsConcurrencyToken();
            entity.HasOne(token => token.User)
                .WithMany()
                .HasForeignKey(token => token.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Role>(entity =>
        {
            entity.HasIndex(role => role.Name).IsUnique();

            entity.Property(role => role.Name)
                .HasMaxLength(100)
                .IsRequired();
        });

        modelBuilder.Entity<Project>(entity =>
        {
            entity.HasIndex(project => project.OwnerId);
            entity.Property(project => project.Name).HasMaxLength(200).IsRequired();
            entity.Property(project => project.Description).HasMaxLength(4000);
            entity.Property(project => project.Industry).HasMaxLength(120);
            entity.Property(project => project.TargetAudience).HasMaxLength(500);
            entity.Property(project => project.ProjectType).HasMaxLength(120);
            entity.Property(project => project.PrimaryPlatform).HasMaxLength(50).IsRequired();
            entity.Property(project => project.TechnologyPreferences).HasMaxLength(2000);
            entity.Property(project => project.Constraints).HasMaxLength(4000);
            entity.Property(project => project.Integrations).HasMaxLength(4000);
        });

        modelBuilder.Entity<Approval>().Property(approval => approval.Status).HasMaxLength(50).IsRequired();
        modelBuilder.Entity<Blueprint>().Property(blueprint => blueprint.Name).HasMaxLength(200).IsRequired();
        modelBuilder.Entity<Component>().Property(component => component.Type).HasMaxLength(100).IsRequired();
        modelBuilder.Entity<Feature>().Property(feature => feature.Name).HasMaxLength(200).IsRequired();
        modelBuilder.Entity<NavigationRoute>().Property(route => route.Path).HasMaxLength(500).IsRequired();
        modelBuilder.Entity<ProjectDocument>(entity =>
        {
            entity.HasIndex(document => new { document.ProjectId, document.Sha256 }).IsUnique()
                .HasFilter(Database.IsSqlServer() ? "[Sha256] IS NOT NULL" : "\"Sha256\" IS NOT NULL");
            entity.HasIndex(document => new { document.ProjectId, document.ParsingStatus });
            entity.Property(document => document.FileName).HasMaxLength(255).IsRequired();
            entity.Property(document => document.StoragePath).HasMaxLength(1000).IsRequired();
            entity.Property(document => document.MediaType).HasMaxLength(150).IsRequired();
            entity.Property(document => document.Sha256).HasMaxLength(64);
            entity.Property(document => document.ParsingStatus).HasMaxLength(30).HasDefaultValue("pending").IsRequired();
            entity.Property(document => document.ParseErrorCode).HasMaxLength(100);
            entity.Property(document => document.ParsingWarningsJson).HasDefaultValue("[]").IsRequired();
            entity.Property(document => document.ConcurrencyToken).IsConcurrencyToken();
        });
        modelBuilder.Entity<ProjectDocumentSegment>(entity =>
 rashmina-integration
            entity.HasKey(member => member.Id);

            entity.HasIndex(member => new
            {
                member.ProjectId,
                member.UserId
            }).IsUnique();

            entity.Property(member => member.Role)
                .HasMaxLength(30)
                .IsRequired();

            entity.HasOne<Project>()
                .WithMany()
       .HasForeignKey(member => member.ProjectId)

            entity.HasIndex(segment => new { segment.ProjectDocumentId, segment.Sequence }).IsUnique();
            entity.Property(segment => segment.Text).IsRequired();
            entity.Property(segment => segment.SourceId).HasMaxLength(100).IsRequired();
            entity.Property(segment => segment.Locator).HasMaxLength(500).IsRequired();
            entity.HasOne<ProjectDocument>().WithMany().HasForeignKey(segment => segment.ProjectDocumentId)
 develop
                .OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<Requirement>().Property(requirement => requirement.Title).HasMaxLength(300).IsRequired();
        modelBuilder.Entity<Screen>().Property(screen => screen.Name).HasMaxLength(200).IsRequired();

        modelBuilder.Entity<WorkspaceMember>(entity =>
        {
            entity.HasIndex(x => new { x.WorkspaceId, x.UserId }).IsUnique();
            entity.Property(x => x.Role).HasMaxLength(50).IsRequired();
            entity.HasOne<Workspace>().WithMany().HasForeignKey(x => x.WorkspaceId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.NoAction);
        });
        modelBuilder.Entity<LoginAudit>(entity =>
        {
            entity.HasIndex(x => new { x.UserId, x.OccurredAt });
            entity.Property(x => x.NormalizedEmail).HasMaxLength(320).IsRequired();
            entity.Property(x => x.IpAddress).HasMaxLength(64).IsRequired();
            entity.Property(x => x.DeviceId).HasMaxLength(200).IsRequired();
            entity.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.SetNull);
        });
        modelBuilder.Entity<AuditEvent>(entity =>
        {
            entity.HasIndex(x => x.OccurredAt);
            entity.Property(x => x.Method).HasMaxLength(16).IsRequired();
            entity.Property(x => x.Path).HasMaxLength(1000).IsRequired();
            entity.Property(x => x.IpAddress).HasMaxLength(64).IsRequired();
        });
        modelBuilder.Entity<AiJob>(entity =>
        {
            entity.HasIndex(job => new { job.OwnerId, job.ProjectId, job.IdempotencyKey }).IsUnique();
            entity.HasIndex(job => new
            {
                job.State,
                job.AvailableAtUnixTimeMilliseconds,
                job.LeaseExpiresAtUnixTimeMilliseconds
            });
            entity.Property(job => job.Prompt).IsRequired();
            entity.Property(job => job.IdempotencyKey).HasMaxLength(128).IsRequired();
            entity.Property(job => job.State).HasConversion<string>().HasMaxLength(20).IsRequired();
            entity.Property(job => job.LeaseOwner).HasMaxLength(300);
            entity.Property(job => job.ErrorCode).HasMaxLength(100);
            entity.Property(job => job.ErrorMessage).HasMaxLength(500);
            entity.Property(job => job.ConcurrencyToken).IsConcurrencyToken();
            entity.HasOne<Project>().WithMany().HasForeignKey(job => job.ProjectId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<User>().WithMany().HasForeignKey(job => job.OwnerId)
                .OnDelete(DeleteBehavior.NoAction);
        });
rashmina-integration

        // Rashmina - Requirement Traceability (Task 4)
        modelBuilder.Entity<RequirementFeature>(entity =>
        {
            entity.HasKey(link => link.Id);

            // Prevent duplicate Requirement-Feature links
            entity.HasIndex(link => new
            {
                link.RequirementId,
                link.FeatureId
            }).IsUnique();

            entity.HasOne<Requirement>()
                .WithMany()
                .HasForeignKey(link => link.RequirementId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne<Feature>()
                .WithMany()
                .HasForeignKey(link => link.FeatureId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        // Rashmina - Feature and Screen Relationship (Task 5)
        modelBuilder.Entity<FeatureScreen>(entity =>
        {
            entity.HasKey(link => link.Id);

            // Prevent duplicate Feature-Screen links
            entity.HasIndex(link => new
            {
                link.FeatureId,
                link.ScreenId
            }).IsUnique();

            // Feature Foreign Key
            entity.HasOne<Feature>()
                .WithMany()
                .HasForeignKey(link => link.FeatureId)
                .OnDelete(DeleteBehavior.Cascade);

            // Screen Foreign Key
            entity.HasOne<Screen>()
                .WithMany()
                .HasForeignKey(link => link.ScreenId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        // Rashmina - Screen Actions (Task 5)
        modelBuilder.Entity<ScreenAction>(entity =>
        {
            entity.HasKey(action => action.Id);

            entity.Property(action => action.Name)
                .HasMaxLength(150)
                .IsRequired();

            entity.Property(action => action.ActionType)
                .HasMaxLength(50)
                .IsRequired();

            entity.Property(action => action.Description)
                .HasMaxLength(1000);

            entity.Property(action => action.IsRequired)
                .IsRequired();

            entity.HasIndex(action => action.ScreenId);

            entity.HasOne<Screen>()
                .WithMany()
                .HasForeignKey(action => action.ScreenId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        // Rashmina - Navigation Edges (Task 5)
        modelBuilder.Entity<NavigationEdge>(entity =>
        {
            entity.HasKey(edge => edge.Id);

            entity.Property(edge => edge.Trigger)
                .HasMaxLength(150)
                .IsRequired();

            entity.Property(edge => edge.Condition)
                .HasMaxLength(1000);

            entity.HasIndex(edge => edge.ProjectId);

            // Starting screen
            entity.HasOne<Screen>()
                .WithMany()
                .HasForeignKey(edge => edge.FromScreenId)
                .OnDelete(DeleteBehavior.Restrict);

            // Destination screen
            entity.HasOne<Screen>()
                .WithMany()
                .HasForeignKey(edge => edge.ToScreenId)
                .OnDelete(DeleteBehavior.Restrict);

            // Project relationship
            entity.HasOne<Project>()
                .WithMany()
                .HasForeignKey(edge => edge.ProjectId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        // Rashmina - Blueprint Version History (Task 6)
        modelBuilder.Entity<BlueprintVersion>(entity =>
        {
            entity.HasKey(version => version.Id);

            // One Blueprint cannot have duplicate version numbers
            entity.HasIndex(version => new
            {
                version.BlueprintId,
                version.VersionNumber
            }).IsUnique();

            entity.Property(version => version.VersionNumber)
                .IsRequired();

            entity.Property(version => version.DefinitionJson)
                .IsRequired();

            entity.Property(version => version.CreatedAtUtc)
                .IsRequired();

            entity.Property(version => version.ChangeSummary)
                .HasMaxLength(1000);

            // Relationship with existing Blueprint
            entity.HasOne<Blueprint>()
                .WithMany()
                .HasForeignKey(version => version.BlueprintId)
                .OnDelete(DeleteBehavior.Cascade);
        });


        // Rashmina - Validation Runs (Task 7)
        modelBuilder.Entity<ValidationRun>(entity =>
        {
            entity.HasKey(run => run.Id);

            entity.Property(run => run.Status)
                .HasMaxLength(30)
                .IsRequired();

            entity.Property(run => run.StartedAtUtc)
                .IsRequired();

            entity.Property(run => run.CompletedAtUtc);

            entity.HasIndex(run => run.ProjectId);

            entity.HasOne<Project>()
                .WithMany()
                .HasForeignKey(run => run.ProjectId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne<BlueprintVersion>()
                .WithMany()
                .HasForeignKey(run => run.BlueprintVersionId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        // Rashmina - Validation Findings (Task 7)
        modelBuilder.Entity<ValidationFinding>(entity =>
        {
            entity.HasKey(finding => finding.Id);

            entity.Property(finding => finding.RuleCode)
                .HasMaxLength(50)
                .IsRequired();

            entity.Property(finding => finding.Severity)
                .HasMaxLength(20)
                .IsRequired();

            entity.Property(finding => finding.Message)
                .HasMaxLength(2000)
                .IsRequired();

            entity.Property(finding => finding.TargetPath)
                .HasMaxLength(1000);

            entity.Property(finding => finding.CreatedAtUtc)
                .IsRequired();

            entity.HasIndex(finding => finding.ValidationRunId);

            entity.HasOne<ValidationRun>()
                .WithMany()
                .HasForeignKey(finding => finding.ValidationRunId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        // Rashmina - Approved Revision Snapshot (Task 8)
        modelBuilder.Entity<ApprovedRevision>(entity =>
        {
            entity.HasKey(revision => revision.Id);

            // One Approval can have only one snapshot
            entity.HasIndex(revision => revision.ApprovalId)
                .IsUnique();

            entity.Property(revision => revision.SnapshotJson)
                .IsRequired();

            entity.Property(revision => revision.ApprovedAtUtc)
                .IsRequired();

            // Project relationship
            entity.HasOne<Project>()
                .WithMany()
                .HasForeignKey(revision => revision.ProjectId)
                .OnDelete(DeleteBehavior.Restrict);

            // Blueprint Version relationship
            entity.HasOne<BlueprintVersion>()
                .WithMany()
                .HasForeignKey(revision => revision.BlueprintVersionId)
                .OnDelete(DeleteBehavior.Restrict);

            // Approval relationship
            entity.HasOne<Approval>()
                .WithMany()
                .HasForeignKey(revision => revision.ApprovalId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        // Rashmina - Draft Revision History (Task 9)
        modelBuilder.Entity<DesignDraftVersion>(entity =>
        {
            entity.HasKey(version => version.Id);

            // Prevent duplicate version numbers per draft
            entity.HasIndex(version => new
            {
                version.ProjectDraftId,
                version.Version
            }).IsUnique();

            entity.Property(version => version.Version)
                .IsRequired();

            entity.Property(version => version.DraftJson)
                .IsRequired();

            entity.Property(version => version.BlueprintJson);

            entity.Property(version => version.SavedAt)
                .IsRequired();

            // Relationship with Project Draft
            entity.HasOne<ProjectDraft>()
                .WithMany()
                .HasForeignKey(version => version.ProjectDraftId)
                .OnDelete(DeleteBehavior.Restrict);

            // Relationship with Project
            entity.HasOne<Project>()
                .WithMany()
                .HasForeignKey(version => version.ProjectId)
                .OnDelete(DeleteBehavior.Restrict);

            // Reference to previous revision
            entity.HasOne<DesignDraftVersion>()
                .WithMany()
                .HasForeignKey(version => version.BasedOnRevisionId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        // Existing Team Configurations
        modelBuilder.Entity<Approval>()
            .Property(approval => approval.Status)
            .HasMaxLength(50)
            .IsRequired();

        modelBuilder.Entity<Blueprint>()
            .Property(blueprint => blueprint.Name)
            .HasMaxLength(200)
            .IsRequired();

        modelBuilder.Entity<Component>()
            .Property(component => component.Type)
            .HasMaxLength(100)
            .IsRequired();

        modelBuilder.Entity<Feature>()
            .Property(feature => feature.Name)
            .HasMaxLength(200)
            .IsRequired();

        modelBuilder.Entity<NavigationRoute>()
            .Property(route => route.Path)
            .HasMaxLength(500)
            .IsRequired();

        modelBuilder.Entity<ProjectDocument>(entity =>

        modelBuilder.Entity<VoiceTranscript>(entity =>
 develop
        {
            entity.HasIndex(transcript => new { transcript.ProjectId, transcript.CreatedAt });
            entity.HasIndex(transcript => transcript.AudioFileId).IsUnique();
            entity.Property(transcript => transcript.AudioStoragePath).HasMaxLength(1000).IsRequired();
            entity.Property(transcript => transcript.MediaType).HasMaxLength(100).IsRequired();
            entity.Property(transcript => transcript.LanguageCode).HasMaxLength(10).IsRequired();
            entity.Property(transcript => transcript.OriginalText).IsRequired();
            entity.Property(transcript => transcript.EditableText).IsRequired();
            entity.Property(transcript => transcript.Status).HasMaxLength(30).HasDefaultValue("draft").IsRequired();
            entity.Property(transcript => transcript.ConcurrencyToken).IsConcurrencyToken();
            entity.HasOne<Project>().WithMany().HasForeignKey(transcript => transcript.ProjectId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<User>().WithMany().HasForeignKey(transcript => transcript.ReviewedBy)
                .OnDelete(DeleteBehavior.NoAction);
        });
        modelBuilder.Entity<VoiceTranscriptSegment>(entity =>
        {
            entity.HasIndex(segment => new { segment.VoiceTranscriptId, segment.Sequence }).IsUnique();
            entity.Property(segment => segment.Text).IsRequired();
            entity.HasOne<VoiceTranscript>().WithMany().HasForeignKey(segment => segment.VoiceTranscriptId)
                .OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<McpAccessGrant>(entity =>
        {
            entity.HasIndex(grant => grant.SecretHash).IsUnique();
            entity.HasIndex(grant => new { grant.ProjectId, grant.CreatedAt });
            entity.HasIndex(grant => new { grant.RevokedAt, grant.ExpiresAt });
            entity.Property(grant => grant.SecretHash).HasMaxLength(64).IsUnicode(false).IsRequired();
            entity.Property(grant => grant.RevocationReason).HasMaxLength(500);
            entity.Property(grant => grant.ConcurrencyToken).IsConcurrencyToken();
            entity.HasOne<Project>().WithMany().HasForeignKey(grant => grant.ProjectId)
                .OnDelete(DeleteBehavior.NoAction);
            entity.HasOne<ApprovedRevision>().WithMany()
                .HasForeignKey(grant => new { grant.ApprovedRevisionId, grant.ProjectId })
                .HasPrincipalKey(revision => new { revision.Id, revision.ProjectId })
                .OnDelete(DeleteBehavior.NoAction);
            entity.HasOne<User>().WithMany().HasForeignKey(grant => grant.OwnerId)
                .OnDelete(DeleteBehavior.NoAction);
            entity.HasOne<User>().WithMany().HasForeignKey(grant => grant.RevokedBy)
                .OnDelete(DeleteBehavior.NoAction);
        });
    }

    private void ConfigureBilling(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ProjectPricing>(entity =>
        {
            entity.HasIndex(x => new { x.ProjectId, x.IsActive }).IsUnique()
                .HasFilter(Database.IsSqlServer() ? "[IsActive] = 1" : "\"IsActive\" = TRUE");
            entity.Property(x => x.Currency).HasMaxLength(3).IsUnicode(false).IsRequired();
            entity.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<User>().WithMany().HasForeignKey(x => x.CreatedBy).OnDelete(DeleteBehavior.NoAction);
        });
        modelBuilder.Entity<PaymentOrder>(entity =>
        {
            entity.HasIndex(x => x.OrderNumber).IsUnique();
            entity.HasIndex(x => new { x.ProjectId, x.CreatedAt });
            entity.HasIndex(x => x.ProviderPaymentId).IsUnique()
                .HasFilter(Database.IsSqlServer() ? "[ProviderPaymentId] IS NOT NULL" : "\"ProviderPaymentId\" IS NOT NULL");
            entity.Property(x => x.OrderNumber).HasMaxLength(64).IsUnicode(false).IsRequired();
            entity.Property(x => x.Currency).HasMaxLength(3).IsUnicode(false).IsRequired();
            entity.Property(x => x.Status).HasMaxLength(20).IsRequired();
            entity.Property(x => x.ProviderPaymentId).HasMaxLength(100);
            entity.Property(x => x.ConcurrencyToken).IsConcurrencyToken();
            entity.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.NoAction);
            entity.HasOne<User>().WithMany().HasForeignKey(x => x.RequestedBy).OnDelete(DeleteBehavior.NoAction);
        });
        modelBuilder.Entity<PaymentTransaction>(entity =>
        {
            entity.HasIndex(x => x.EventKey).IsUnique();
            entity.HasIndex(x => x.ProviderPaymentId);
            entity.Property(x => x.Provider).HasMaxLength(30).IsRequired();
            entity.Property(x => x.ProviderPaymentId).HasMaxLength(100);
            entity.Property(x => x.EventKey).HasMaxLength(64).IsUnicode(false).IsRequired();
            entity.Property(x => x.Status).HasMaxLength(20).IsRequired();
            entity.Property(x => x.ProviderStatusCode).HasMaxLength(10).IsRequired();
            entity.Property(x => x.Currency).HasMaxLength(3).IsUnicode(false).IsRequired();
            entity.Property(x => x.PaymentMethod).HasMaxLength(30);
            entity.Property(x => x.StatusMessage).HasMaxLength(500);
            entity.Property(x => x.PayloadSha256).HasMaxLength(64).IsUnicode(false).IsRequired();
            entity.HasOne<PaymentOrder>().WithMany().HasForeignKey(x => x.PaymentOrderId).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<ProjectEntitlement>(entity =>
        {
            entity.HasIndex(x => x.ProjectId).IsUnique();
            entity.HasIndex(x => x.PaymentOrderId).IsUnique();
            entity.Property(x => x.Status).HasMaxLength(20).IsRequired();
            entity.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.NoAction);
            entity.HasOne<PaymentOrder>().WithMany().HasForeignKey(x => x.PaymentOrderId).OnDelete(DeleteBehavior.NoAction);
        });
        modelBuilder.Entity<PaymentRefund>(entity =>
        {
            entity.HasIndex(x => x.PaymentOrderId).IsUnique();
            entity.HasIndex(x => x.ProviderRefundId).IsUnique()
                .HasFilter(Database.IsSqlServer() ? "[ProviderRefundId] IS NOT NULL" : "\"ProviderRefundId\" IS NOT NULL");
            entity.Property(x => x.ProviderRefundId).HasMaxLength(100);
            entity.Property(x => x.Currency).HasMaxLength(3).IsUnicode(false).IsRequired();
            entity.Property(x => x.Status).HasMaxLength(20).IsRequired();
            entity.Property(x => x.Reason).HasMaxLength(500).IsRequired();
            entity.HasOne<PaymentOrder>().WithMany().HasForeignKey(x => x.PaymentOrderId).OnDelete(DeleteBehavior.NoAction);
            entity.HasOne<User>().WithMany().HasForeignKey(x => x.RequestedBy).OnDelete(DeleteBehavior.NoAction);
        });
        modelBuilder.Entity<PaymentAuditRecord>(entity =>
        {
            entity.HasIndex(x => new { x.PaymentOrderId, x.OccurredAt });
            entity.Property(x => x.Action).HasMaxLength(50).IsRequired();
            entity.Property(x => x.Outcome).HasMaxLength(30).IsRequired();
            entity.Property(x => x.Details).HasMaxLength(500);
            entity.HasOne<PaymentOrder>().WithMany().HasForeignKey(x => x.PaymentOrderId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<User>().WithMany().HasForeignKey(x => x.ActorId).OnDelete(DeleteBehavior.NoAction);
        });
    }

    // Task 8 - Protect Approved Revision Snapshots
    private void PreventApprovedRevisionChanges()
    {
        var modifiedSnapshots = ChangeTracker
            .Entries<ApprovedRevision>()
            .Where(entry =>
                entry.State == EntityState.Modified ||
                entry.State == EntityState.Deleted)
            .ToList();

        if (modifiedSnapshots.Count > 0)
        {
            throw new InvalidOperationException(
                "Approved revision snapshots cannot be modified or deleted.");
        }
    }

    public override int SaveChanges()
    {
        PreventApprovedRevisionChanges();
        return base.SaveChanges();
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        PreventApprovedRevisionChanges();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(
        CancellationToken cancellationToken = default)
    {
        PreventApprovedRevisionChanges();
        return base.SaveChangesAsync(cancellationToken);
    }

    public override Task<int> SaveChangesAsync(
        bool acceptAllChangesOnSuccess,
        CancellationToken cancellationToken = default)
    {
        PreventApprovedRevisionChanges();
        return base.SaveChangesAsync(
            acceptAllChangesOnSuccess,
            cancellationToken);
    }

}
