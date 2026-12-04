# Gemini and Stitch integration

## Backend configuration

- Gemini uses Google's native `generateContent` endpoint. Set `AI__Enabled=true`, `AI__Provider=Gemini`, `AI__GeminiModel` to a model authorized for your account, and inject `AI__GeminiApiKey` through the backend secret store. Create or select an authorized API key in [Google AI Studio](https://aistudio.google.com/apikey). Existing timeout, retry, response-size and worker settings apply. [Gemini API reference](https://ai.google.dev/api/generate-content)
- Sign in to Google Stitch with the authorized integration account. Open the profile menu, select **Stitch settings**, find the **API key** section, and select **Create key**. Inject the generated key as `Stitch__ApiKey` and set `Stitch__Enabled=true` on the isolated backend instance. `Stitch__TimeoutSeconds` defaults to 180 and supports 10–600 seconds. For local ASP.NET user secrets the corresponding names are `AI:GeminiApiKey` and `Stitch:ApiKey`. Keep the Data Protection key ring shared and persistent across backend instances so issued design references remain usable. [Google Stitch key setup](https://codelabs.developers.google.com/design-to-code-with-antigravity-stitch) · [Google Stitch SDK](https://github.com/google-labs-code/stitch-sdk)
- All routes below require backend bearer authentication. Design routes require write access to the indicated project. Never send provider credentials from Flutter.

## Gemini frontend contract

| Method and route | Request | Response |
| --- | --- | --- |
| `POST /api/ai/jobs/builder-assist` | `Idempotency-Key` header (up to 113 characters) and JSON `{projectId, context, consentGranted:true}`. Context is capped at 20,000 UTF-16 code units. | 202 with `{id,state,referenceId,created}` and a Location header |
| `GET /api/ai/jobs/{id}` | Job owner's bearer token | 200 `AiJobStatus`. The `result` property holds a JSON string when complete. |
| `POST /api/ai/jobs/{id}/cancel` | Job owner's bearer token | 202 `AiJobStatus` |
| `POST /api/projects/{projectId}/input-intelligence/requirements/extract` | `{languageCode,inputText,consentGranted:true,evidence:[{sourceId,locator,quote,pageNumber?,startOffset?,endOffset?}]}` | 200 existing `RequirementExtractionPayload`. Candidates receive server IDs and are stored as suggested. |

Builder result fields are `schemaVersion:"1.0"`, `audiences`, `roles`, `features`, `screens`, `navigation`, and `nextSteps`. Each list has at most 30 entries. Navigation entries have `from`, `to`, and `trigger`, with endpoints matching returned screen names. All other entries are strings of at most 200 characters. Studio applies suggestions through its normal edit flow. The worker rejects unknown fields, duplicates, missing fields, and invalid navigation references.

Requirement extraction keeps the existing evidence validator and candidate review workflow. Read the stored suggestions from `GET /api/projects/{projectId}/requirements/candidates`, then use the existing review endpoints before generating a Blueprint from confirmed requirements.

## Stitch frontend contract

Prefix all routes in this table with `/api/projects/{projectId}/stitch/designs`.

| Method and route | JSON request | Success response |
| --- | --- | --- |
| `POST /generate` | `{prompt,deviceType,consentGranted:true}` | 200 array of `{designRef,name}` |
| `POST /regenerate` | `{designRef,prompt,deviceType,consentGranted:true}` | 200 array of `{designRef,name}` for generated variants |
| `POST /retrieve` | `{designRef}` | 200 `{designRef,name}` |
| `POST /import-preview` | `{designRef}` | 200 editable Studio screen |
| `POST /import` | `{designRef,expectedConcurrencyToken}` | 200 existing `ProjectDraftResponse` with the Studio screen appended |

`deviceType` is `MOBILE`, `DESKTOP`, `TABLET`, or `AGNOSTIC`. Prompts are capped at 8,000 characters. A `designRef` is an opaque backend-issued reference bound to the REQVIORA project. Keep it with the design card for later retrieval or regeneration.

The import preview returns `{id,name,features,elements,properties,generated}`. `elements` holds Studio component labels and `properties[label]` contains `{kind,label}`. Import selects supported semantic HTML elements and extracts plain text. Styling, pixel positions, assets, scripts, and interactions are outside this mapper. Save an initialized Studio draft before calling import. Reimporting an existing screen ID preserves its edits. A stale token or locked draft returns 409.

Failures include 400 for invalid input or missing consent, 401 for missing authentication, 403 for denied project access, 404 for an invalid or foreign reference, 429 for throttling, 502 for invalid provider output or unavailable design artifacts, 503 for unavailable provider access, and 504 for provider timeout. Provider failures expose a sanitized problem `code`. Generate and regenerate have no automatic retries and can incur provider usage even if the client disconnects.

`GET /api/admin/ai-jobs/capabilities` reports configuration, and `GET /api/admin/ai-jobs/capabilities/stitch-probe` performs read-only MCP tool discovery. A successful probe confirms reachability and available tools. HTML artifact access is verified separately when importing.

The legacy `POST /api/projects/{projectId}/stitch/generate` route uses the same MCP transport. Its body remains `{prompt,deviceType,confirmExternalProcessing:true}` and its success response remains `{provider,status,requiresUserConfirmation,providerProjectId,screens}`. It reports HTTP 429 for upstream quota rejection and checks current external AI consent before dispatch and before returning a candidate.

## Isolated live acceptance

1. Configure provider secrets on an isolated backend with authorized test data. Verify the admin capabilities and probe routes.
2. Submit a consented Gemini builder job, poll it to completion, and verify the result schema. Extract a requirement from a short fixture with exact evidence, reload the candidate list from Studio, and confirm it through the existing review flow.
3. Generate a Stitch screen, retrieve it by reference, generate a variant, then preview and import that variant into a saved Studio draft. Edit a component and repeat the import with the latest token to confirm the edit survives. Record timestamps, HTTP statuses and correlation IDs. Keep secrets, prompts and signed download URLs out of acceptance logs.
