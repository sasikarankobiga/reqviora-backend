
using Microsoft.EntityFrameworkCore;
using Reqviora.Domain.Entities;

namespace Reqviora.Infrastructure.Persistence;

public sealed class ReqvioraDbContext(
    DbContextOptions<ReqvioraDbContext> options) : DbContext(options)
{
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
    public DbSet<ProjectDocument> ProjectDocuments => Set<ProjectDocument>();
    public DbSet<Requirement> Requirements => Set<Requirement>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<Role> Roles => Set<Role>();
    public DbSet<Screen> Screens => Set<Screen>();
    public DbSet<User> Users => Set<User>();

    // Rashmina - Database Entities
    public DbSet<Workspace> Workspaces => Set<Workspace>();
    public DbSet<ProjectMember> ProjectMembers => Set<ProjectMember>();
    public DbSet<ProjectDraft> ProjectDrafts => Set<ProjectDraft>();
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

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // Existing User Configuration
        modelBuilder.Entity<User>(entity =>
        {
            entity.HasIndex(user => user.NormalizedEmail).IsUnique();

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
        });

        // Existing RefreshToken Configuration
        modelBuilder.Entity<RefreshToken>(entity =>
        {
            entity.HasIndex(token => token.TokenHash).IsUnique();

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

            entity.HasOne(token => token.User)
                .WithMany()
                .HasForeignKey(token => token.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        // Existing Role Configuration
        modelBuilder.Entity<Role>(entity =>
        {
            entity.HasIndex(role => role.Name).IsUnique();

            entity.Property(role => role.Name)
                .HasMaxLength(100)
                .IsRequired();
        });

        // Project Configuration
        modelBuilder.Entity<Project>(entity =>
        {
            entity.HasIndex(project => project.OwnerId);

            entity.Property(project => project.Name)
                .HasMaxLength(200)
                .IsRequired();

            entity.Property(project => project.Description)
                .HasMaxLength(4000);

            entity.HasOne<User>()
                .WithMany()
                .HasForeignKey(project => project.OwnerId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne<Workspace>()
                .WithMany()
                .HasForeignKey(project => project.WorkspaceId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        // Workspace Configuration
        modelBuilder.Entity<Workspace>(entity =>
        {
            entity.HasKey(workspace => workspace.Id);

            entity.Property(workspace => workspace.Name)
                .HasMaxLength(150)
                .IsRequired();

            entity.HasOne<User>()
                .WithMany()
                .HasForeignKey(workspace => workspace.OwnerUserId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        // Project Member Configuration
        modelBuilder.Entity<ProjectMember>(entity =>
        {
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
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne<User>()
                .WithMany()
                .HasForeignKey(member => member.UserId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        // Project Draft Configuration - Rashmina Task 3
        modelBuilder.Entity<ProjectDraft>(entity =>
        {
            entity.HasKey(draft => draft.Id);

            // One current draft per project
            entity.HasIndex(draft => draft.ProjectId)
                .IsUnique();

            entity.Property(draft => draft.DraftJson)
                .IsRequired();

            entity.Property(draft => draft.Version)
                .IsRequired();

            entity.Property(draft => draft.ConcurrencyToken)
                .IsConcurrencyToken()
                .IsRequired();

            entity.Property(draft => draft.UpdatedAtUtc)
                .IsRequired();

            entity.HasOne<Project>()
                .WithMany()
                .HasForeignKey(draft => draft.ProjectId)
                .OnDelete(DeleteBehavior.Cascade);
        });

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
        {
            entity.Property(document => document.FileName)
                .HasMaxLength(255)
                .IsRequired();

            entity.Property(document => document.StoragePath)
                .HasMaxLength(1000)
                .IsRequired();
        });

        modelBuilder.Entity<Requirement>()
            .Property(requirement => requirement.Title)
            .HasMaxLength(300)
            .IsRequired();

        modelBuilder.Entity<Screen>()
            .Property(screen => screen.Name)
            .HasMaxLength(200)
            .IsRequired();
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
