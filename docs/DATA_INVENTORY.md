# Data inventory

| System/area | Principal data | Sensitivity | Primary owner/scope |
| --- | --- | --- | --- |
| `Users`, `Roles` | identity, contact, password hash, MFA/recovery state, profile image reference, status | High | account user; admin role management |
| `RefreshTokens`, `AccountActionTokens`, `LoginAudits` | session/token hashes, protected challenges, IP/device/login history | High | account user/security operations |
| `Projects`, workspaces, members, invitations | project metadata, owners, collaborators, invitation state | Confidential | project/workspace owner and authorized members |
| Draft/design/Blueprint/revision/approval tables | product requirements and generated design state | Confidential/IP | authorized project members |
| Requirements/reviews/clarifications | user/business requirements, evidence and decisions | Confidential/IP | authorized project members |
| Documents/segments/voice transcripts | filenames, private object paths, hashes, extracted text, audio/transcript content | Potentially sensitive | authorized project members |
| AI jobs/usage | prompts, outputs, provider/model, token/attempt outcomes | Potentially sensitive | submitting user/project; authorized admins for operational metadata |
| Exports/MCP grants | generated packages, diagnostics, scoped credential hashes | High | project owner/member according to route policy |
| Billing/refunds/payment audit | prices, payer reference, provider transaction IDs/status, disputes/refunds | Financial | payer/project; MFA-protected admins |
| Privacy requests/packages | encrypted export package, request state/revision/approval | High | account user; MFA-protected privacy admins |
| Audit/incidents/settings/validation/storage review | paths, status, IP, operational decisions and observations | Security/operations | MFA-protected admins |

Credentials, API keys, SMTP secrets, database strings, PayHere secrets and Supabase service keys are configuration secrets and must remain outside tracked files and exports.
