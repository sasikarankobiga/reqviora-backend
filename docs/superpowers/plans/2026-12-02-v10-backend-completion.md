# REQVIORA V10 Backend Completion Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Close the verified V10 backend gap, prove the existing V10 persistence and approval boundary, and deliver complete integration evidence on `Kobiga`.

**Architecture:** Extend the existing user aggregate and private file-storage abstraction for profile images. Preserve generic `studioV7` draft state for editor restoration while retaining typed guided-builder and Blueprint validation as the approval/export boundary.

**Tech Stack:** ASP.NET Core 10, C# 14, EF Core 10, PostgreSQL, SQL Server, SQLite integration tests, xUnit, Swagger/OpenAPI, Supabase Storage.

**Spec:** `docs/superpowers/specs/2026-12-02-v10-backend-completion-design.md`

## Global Constraints

- Work exclusively on `Kobiga`; never stage the local `global.json` SDK downgrade.
- Do not modify frontend sources, weaken auth/authorization/validation/concurrency, or invent AI results.
- Reuse existing services and preserve API compatibility.
- PostgreSQL and SQL Server schema models must remain aligned.
- Every production behavior change follows red-green-refactor.
- Do not apply migrations to shared or production databases.

## Review Focus

- A valid declared media type with invalid bytes must be rejected without storing an object.
- Replacement persistence failure must not lose the previous image or leak the new object.
- An authenticated user must never read or delete another user's image.
- `studioV7` arbitrary editor state must round-trip without becoming an approval bypass.
- A local-only SDK override or secret-bearing configuration must never enter a commit.

---

### Task 1: V10 compatibility evidence

**Files:**
- Create: `docs/V10_BACKEND_COMPATIBILITY_MATRIX.md`
- Create: `docs/V10_FRONTEND_API_INTEGRATION_GUIDE.md`

**Interfaces:**
- Consumes: locked V10 Dart repositories/models/tests and current ASP.NET controllers/contracts.
- Produces: a feature-to-endpoint matrix with DTO, auth, persistence, gap, change, and test status.

- [ ] Map every V10 repository/API operation to the current backend route and contract.
- [ ] Classify each feature as implemented, partially implemented, missing, incompatible, or not applicable.
- [ ] Record profile-image lifecycle as the verified missing implementation and provider credentials/live AI as external verification constraints.
- [ ] Commit the audit separately after checking it contains no machine paths or secrets.

### Task 2: Profile-image contract tests (RED)

**Files:**
- Create: `tests/Reqviora.Api.IntegrationTests/UserProfileImageEndpointsTests.cs`
- Modify: `tests/Reqviora.Api.IntegrationTests/AccountSecurityEndpointsTests.cs` only if shared factory support is required.

**Interfaces:**
- Consumes: bearer authentication, `IFileStorageService`, `GET /api/users/me`.
- Produces: executable expectations for `POST|GET|DELETE /api/users/me/profile-image` and nullable `avatarUrl`.

- [ ] Write a test that unauthenticated image operations return `401`.
- [ ] Write a test that a real PNG upload persists a private identifier and returns an absolute `avatarUrl`.
- [ ] Write a test that retrieval returns the uploaded bytes and verified content type.
- [ ] Write a test that replacement deletes the old object and removal deletes the current object.
- [ ] Write tests for empty, oversized, invalid-signature, and declared-type-mismatch files.
- [ ] Run the focused test and confirm failures are caused by the missing endpoint/model.

### Task 3: Secure image inspection and lifecycle (GREEN)

**Files:**
- Create: `src/Reqviora.Api/Features/Profiles/ProfileImageInspector.cs`
- Modify: `src/Reqviora.Api/Controllers/UsersController.cs`
- Modify: `src/Reqviora.Domain/Entities/User.cs`
- Modify: `src/Reqviora.Application/Features/Authentication/DTOs/UserProfileDto.cs`
- Modify: `src/Reqviora.Infrastructure/Persistence/ReqvioraDbContext.cs`

**Interfaces:**
- Consumes: `IFileStorageService.SaveAsync`, `OpenReadAsync`, `DeleteAsync`, `CreateSignedReadUrlAsync`.
- Produces: `ProfileImageInspector.Inspect(Stream,string,long,CancellationToken)`, persisted storage path/media type, and V10-compatible profile responses.

- [ ] Implement the minimal signature inspector for PNG, JPEG, and WebP using canonical extensions.
- [ ] Implement authenticated upload with size checks, compensating cleanup, and replacement cleanup.
- [ ] Implement authenticated streaming retrieval and delete.
- [ ] Add optional `AvatarUrl` to `UserProfileDto` without changing existing required constructor parameters.
- [ ] Run focused tests until green; refactor only with the focused and existing account tests green.

### Task 4: Provider-compatible migrations

**Files:**
- Create/modify: latest PostgreSQL migration, designer, and `ReqvioraDbContextModelSnapshot.cs`.
- Create/modify: latest SQL Server migration, designer, and `SqlServerReqvioraDbContextModelSnapshot.cs`.
- Modify: migration/model tests in `tests/Reqviora.Infrastructure.Tests/ProjectDraftServiceTests.cs` or a focused persistence test.

**Interfaces:**
- Produces: nullable `ProfileImageStoragePath` (max 1000) and `ProfileImageMediaType` (max 100) columns for both providers.

- [ ] Write model/migration assertions first and verify they fail for missing columns/pending changes.
- [ ] Generate or author equivalent provider migrations without applying them to shared databases.
- [ ] Run provider migration/model checks and confirm no pending model changes where the environment supports them.

### Task 5: V10 draft and approval regression

**Files:**
- Modify: `tests/Reqviora.Infrastructure.Tests/ProjectDraftServiceTests.cs`

**Interfaces:**
- Consumes: `ProjectDraftService.SaveAsync`, `ResumeAsync`, `ValidateAsync`.
- Produces: regression evidence for representative V10 `studioV7` state and the typed approval boundary.

- [ ] Write a test with theme tokens, components/children, screens/canvas coordinates, navigation routes, interactions, and preview metadata.
- [ ] Verify exact JSON round-trip and stale concurrency-token rejection.
- [ ] Verify the editor state alone cannot satisfy complete guided-builder/Blueprint approval validation.
- [ ] Run the focused test against available providers.

### Task 6: Integration, setup, test, and handover documentation

**Files:**
- Create: `docs/V10_BACKEND_SETUP.md`
- Create: `docs/V10_BACKEND_TEST_REPORT.md`
- Create: `docs/V10_BACKEND_HANDOVER.md`
- Update: `docs/V10_FRONTEND_API_INTEGRATION_GUIDE.md`

**Interfaces:**
- Produces: clone/run/configuration commands and exact auth, profile, project, input, AI, builder, theme, component, navigation, draft, preview, approval, export, concurrency, and error workflows.

- [ ] Document SDK `10.0.401`, local-only `10.0.400` workaround, environment variables, database/migration commands, base/Swagger URLs, and provider limitations.
- [ ] Include request/response/status examples for every frontend-required workflow.
- [ ] Record executed test commands with exact passed/failed/skipped counts; distinguish static audit from live provider verification.

### Task 7: Full verification, commits, push, and CI

**Files:** all intended changes only.

- [ ] Run `dotnet restore`, `dotnet build --no-restore`, and `dotnet test --no-build --no-restore`, using existing restored assets if storage prevents restore.
- [ ] Start the API with isolated configuration and verify the health endpoint, Swagger JSON, and Swagger UI.
- [ ] Inspect `git diff`, `git status`, and staged content; confirm `global.json`, secrets, build outputs, and frontend files are excluded.
- [ ] Create logical, truthful commits for audit, feature/migrations/tests, and documentation.
- [ ] Push `Kobiga` without force and verify `origin/Kobiga` equals local HEAD.
- [ ] Inspect GitHub Actions; if it fails, diagnose, test, correct, commit, push, and re-check.
