# Shared project ownership transfer design

Status: non-destructive proposal/acceptance orchestration implemented; ownership mutation remains executor-gated and disabled.

The privacy API can record a transfer proposal for a verified, active existing viewer or editor. The recipient explicitly accepts with a revision token. Cancellation retires proposed and accepted plans atomically. Acceptance records intent while leaving `Project.OwnerId` and memberships in place. Applying a transfer remains policy-blocked.

The current model has one `Project.OwnerId`, optional workspace ownership, `ProjectMember` viewer/editor roles, pending invitations, and many project-scoped documents, requirements, drafts, blueprints, AI jobs, grants, exports, billing records, and audits. Several user relationships are deliberately restrictive. Silently changing `OwnerId` would not define who assumes billing, workspace, consent, provider, or legal responsibilities.

## Proposed invariant-preserving transaction

After owner approval of the business rules, a transfer should:

1. authenticate the existing owner, require recent reauthentication, and verify a concurrency token;
2. require the new owner to be a verified active user and an accepted project member (not only an invited email);
3. require explicit acceptance by the new owner and record both actors;
4. block while another transfer is active, a deletion request affects either party, or a legal/billing hold requires review;
5. lock the project and relevant membership/transfer rows in one database transaction;
6. set the new owner, convert/remove their member row, and add the old owner as the approved viewer/editor role or remove them according to the accepted choice;
7. preserve project IDs and all project-scoped documents, requirements, drafts, blueprints, jobs, grants, exports, payments, and audit history;
8. revoke or reissue owner-only MCP grants and idempotency credentials;
9. record immutable before/after owner IDs, consent, reason, correlation ID, and notification outcome;
10. commit once, then send notifications through a retryable outbox; retries must not repeat the ownership mutation.

## Owner/legal decisions required

- May ownership transfer between unrelated accounts, workspace members only, or organization members only?
- Must the new owner accept billing terms, AI/provider consent, privacy terms, and outstanding charges?
- What happens to the old owner: editor, viewer, removed, or owner-selected?
- Are pending invitations retained, cancelled, or reissued?
- Does workspace ownership also transfer, and what if other projects share that workspace?
- Who may transfer projects with completed payments, refunds, disputes, legal holds, or regulated content?
- Which notifications are mandatory and what is the dispute/reversal window?
- Can an administrator initiate/reverse a transfer, and which MFA/separation-of-duty rule applies?
- How should account deletion choose a replacement owner when multiple eligible members exist?

Until these decisions are approved and covered by native transaction/concurrency tests, account deletion remains unable to execute for an owner of shared projects even when a recipient has accepted.

## Deletion/ownership execution guard verification

Existing lifecycle coverage includes the policy-blocked executor, concurrent workers, cancellation races, lease expiry and bounded retries. Verify proposal authorization, acceptance versus cancellation or rejection, and native-provider concurrency before release.
