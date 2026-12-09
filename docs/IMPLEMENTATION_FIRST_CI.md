# Temporary implementation-first CI mode

Branch: Kobiga only. Started 2026-12-09. Do not merge this temporary configuration into develop/main.

- Kobiga pushes use the lightweight Release solution compilation and existing secret scan; full suites are deferred.
- Full original test steps and fixtures are unchanged; pull requests and other branches retain existing full checks. Existing manual workflows remain enabled. Frontend main CI additionally declares workflow_dispatch; GitHub may require the declaration on the default branch before it offers that manual trigger.
- Before final acceptance, remove the temporary implementation-build job and the Kobiga push guard from the full CI job. Keep backend secret-scan and all original full CI steps. Commit the restored workflow together with the final candidate or immediately after the last implementation commit, then verify exact candidate full CI and paired integration. Never merge with temporary guards in place.
- No test case, fixture, release security gate, or branch protection change is authorized by this mode. Existing operational and policy holds remain in force.

Original workflow baseline: 9dcdf277592698252d4516da1552297f839d1a42.
