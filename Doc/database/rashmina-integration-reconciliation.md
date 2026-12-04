# Rashmina integration reconciliation — PR #61

The original design document remains in this directory unchanged. The complete original implementation and its seven test files are retained in the parent commit [d8037bd](https://github.com/sasikarankobiga/reqviora-backend/commit/d8037bdd18da4e245f777d7feafb0a1a190833a8) and its ancestors. This correction does not rewrite that history.

## Resolution

The previous merge concatenated competing implementations and left literal branch labels in C# files. The incoming standalone services use mutable, project-global GUID links and a parallel blueprint version/approval model. The existing backend instead persists an immutable, revision-scoped graph and binds validation, approval and export to the same draft revision. Compiling both would duplicate entity names, introduce inconsistent contracts and cause migration drift. Restore the canonical production source from the reviewed develop baseline [f57300d](https://github.com/sasikarankobiga/reqviora-backend/commit/f57300d3c3b059fcffc158e544edcaa31bf66c12); do not add the competing schema or services.

| Original task | Canonical implementation and verification |
| --- | --- |
| Workspace and project relationships | DraftPersistenceConfiguration; ProjectDraftServiceTests.Workspace_membership_rejects_duplicates_and_missing_users |
| Draft save/resume and revision history | ProjectDraftService, DesignDraftVersion; ProjectDraftServiceTests.Save_and_resume_preserve_identity_and_reject_stale_updates and Approval_is_bound_to_current_validation_and_exports_the_frozen_graph |
| Requirement traceability | DraftRequirement, DraftFeatureRequirement, RequirementSourceEvidence; canonical graph tests |
| Feature-screen mapping | DraftScreenFeature; canonical graph tests |
| Navigation validation | ScreenAction, NavigationEdge and BlueprintContractValidator; canonical graph tests |
| Blueprint version history | Canonical DesignDraftVersion.BlueprintJson and GetDraftHistoryAsync; Generic_draft_save_preserves_the_current_blueprint |
| Validation runs and findings | ProjectDraftService.ValidateAsync and ProjectRevision.cs; Guided_builder_must_be_complete_before_approval_validation_passes |
| Approved snapshots | ProjectDraftService.ApproveAsync and ApprovedRevision; Approval_is_bound_to_current_validation_and_exports_the_frozen_graph, native immutability checks |

The new RashminaRevisionGraphTests ports duplicate-link and cross-revision relationship checks to the actual canonical entities and existing SQLite/PostgreSQL/SQL Server test infrastructure. Existing develop tests remain unchanged. The seven incompatible incoming test files are superseded, not counted as passing. Their original contents remain available in the parent commit; this is not a one-to-one port of every assertion. Standalone mutable BlueprintVersionService, ValidationRunService and ApprovedRevisionService are not introduced; their distinct APIs or lifecycle semantics would require a separately reviewed design if still required.

No database migration or runtime configuration change is required for this correction. No live database, provider or deployment was modified. CI must validate the corrected branch before merge. Local .NET execution was unavailable during this repair.
