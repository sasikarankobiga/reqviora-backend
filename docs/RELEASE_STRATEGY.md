# Release strategy

Status: engineering release procedure; an owner-designated release approver must authorize each production release.

Evidence rechecked on 2026-12-05 (Asia/Colombo):

- PR #69 was merged into `develop` on 2026-12-05 as `c3bb55c00005a916d6fa35a77d59db226e051931`. GitHub returned no submitted reviews for that PR; therefore its merge did not satisfy the independent-review recommendation described below.
- Follow-up branch: `workstreams/backend-autonomous-completion-20261205`, based on the PR #69 merge commit. PR [#70](https://github.com/sasikarankobiga/reqviora-backend/pull/70) was merged to `develop` at `7b79aa122d6c9335966ed3f9ec3076852ef3b5e2`. Exact PR head passed CI run [#299](https://github.com/sasikarankobiga/reqviora-backend/actions/runs/47490668947), but GitHub shows no submitted PR reviews. Its merge therefore did not meet the independent-review gate in this strategy. This agent did not invoke the merge operation; a post-merge documentation reconciliation is proposed separately for review.

- `main`: `228def0e124d1ce68e629ab9245a18052d466469` (`chore: initialize repository`).
- `develop`: `dd6a8e886d512dd9cb755a620b63930f5582dc1d` (merge of PR #68).
- GitHub comparison reports `develop` is 297 commits ahead and 0 behind `main`; the merge base is the current `main` commit.
- PR #68 is merged. Its exact head `2b7d1893a30331af91ef7872f598fc384ea92fd5` passed Backend CI run [#292](https://github.com/sasikarankobiga/reqviora-backend/actions/runs/47479700950). The resulting `develop` merge commit passed run [#293](https://github.com/sasikarankobiga/reqviora-backend/actions/runs/47482208327).
- No open pull requests were returned during the recheck. PR #68 had no submitted review or requested reviewer at merge time.
- The connected GitHub account has repository admin permission, but the GitHub App cannot read branch-protection endpoints (`403 Resource not accessible by integration`). Repository rulesets returned an empty list. Protection is therefore **not verified**, and this work does not claim it is configured.

## Branch roles

- `main`: immutable, production-releasable history only. It is not a daily integration target.
- `develop`: protected integration branch. Feature and fix PRs target it after tests and review.
- `feature/<topic>` or `fix/<topic>`: short-lived independent work from current `develop`.
- `hotfix/<version>-<topic>`: urgent correction branched from the current production tag on `main`.

## Initial release from the current history

Do not blindly merge 297 commits into `main`. Use a release PR so the entire delta is visible and independently approved:

1. Owner names a release approver, release window, semantic version, migration operator, rollback owner, and staging environment.
2. Create `release/v1.0.0` from the exact reviewed `develop` SHA. Freeze feature merges or require the release branch to receive only reviewed fixes.
3. Restore a production-like backup into isolated staging. Apply migrations there, run PostgreSQL/SQL Server checks applicable to the deployment, RLS/grant tests, API tests, performance tests, and backup/restore rehearsal.
4. Generate release notes from `main...release/v1.0.0`, including migrations, configuration changes, provider dependencies, known limitations, and rollback constraints.
5. Open `release/v1.0.0 -> main`. Require successful `build-and-test` and `secret-scan`, at least one independent approval, resolved conversations, and no force update.
6. Merge using the repository's approved merge method. Create annotated tag `v1.0.0` on the resulting `main` commit only after verifying its exact CI checks.
7. Deployment remains a separate approved operation. Record artifact digest, migration result, health checks, smoke checks, and release decision.
8. Merge `main` back into `develop` through a PR if the release merge or release-only fixes changed history.

Versioning follows SemVer: major for incompatible API/data behavior, minor for backward-compatible features, patch for backward-compatible fixes. Pre-release staging tags may use `v1.0.0-rc.1`; never reuse or move a published tag.

## Hotfix

1. Branch `hotfix/vX.Y.Z-topic` from the affected production tag, not from unshipped `develop`.
2. Make the smallest TDD-backed correction and any strictly required compatible migration.
3. PR to `main` with the same required checks and independent approval.
4. Tag the patch release after merge and exact-head verification.
5. PR the hotfix commit back to `develop`; resolve divergence explicitly.

## Rollback

- Prefer application rollback to the prior immutable artifact while retaining forward-compatible schema changes.
- Never run a migration `Down` against production merely because application rollback is requested. Review data loss, lock, and compatibility effects first.
- For a destructive or incompatible schema incident, stop writes, preserve evidence, restore the approved backup into a new environment, validate integrity, then switch through the deployment process.
- Revoke compromised credentials and disable affected integrations independently of code rollback.

## Required branch protection configuration

An administrator must configure both `main` and `develop` in GitHub Settings > Branches (or repository rulesets):

- require a pull request before merging;
- require at least 1 independent approving review and dismiss stale approvals on new commits;
- require conversation resolution;
- require status checks `build-and-test` and `secret-scan` and require the branch to be current before merge;
- prevent force pushes and branch deletion;
- apply the rule to administrators; do not add bypass actors except an owner-approved emergency role with audit procedure.

After saving, validate with a disposable test PR: direct push rejected, force push rejected, deletion rejected, merge blocked without review/checks, and merge enabled only after all gates pass. The GitHub App used for this audit cannot configure or read these admin endpoints, so human verification evidence is still required.
