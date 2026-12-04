"""Verify rendered Compose settings without printing configuration or secrets.

Use only synthetic CI values. This is a configuration check, not live acceptance.
"""
import json
import sys

settings = json.load(sys.stdin)["services"]["api"]["environment"]
expected = {
    "RateLimiting__Mode": "Local",
    "RateLimiting__AiRequestsPerMinute": "10",
    "RateLimiting__StitchRequestsPerMinute": "6",
    "Storage__Provider": "Local",
    "Storage__SupabaseUrl": "",
    "Storage__SupabaseBucket": "",
    "Storage__SupabaseServiceKey": "",
    "Storage__SignedUrlSeconds": "300",
    "Storage__ClamAvHost": "clamav",
    "Storage__ClamAvPort": "3310",
    "Storage__RequireAntivirus": "true",
}
if sys.argv[1:] == ["overrides"]:
    expected.update({
        "RateLimiting__Mode": "Database",
        "RateLimiting__AiRequestsPerMinute": "12",
        "RateLimiting__StitchRequestsPerMinute": "7",
        "Storage__Provider": "Supabase",
        "Storage__SupabaseUrl": "https://storage.example.test",
        "Storage__SupabaseBucket": "isolated-fixture",
        "Storage__SupabaseServiceKey": "synthetic-compose-fixture",
        "Storage__SignedUrlSeconds": "120",
    })
elif sys.argv[1:] != ["defaults"]:
    raise SystemExit("Select defaults or overrides.")
for name, value in expected.items():
    if settings.get(name) != value:
        raise SystemExit(f"Incorrect rendered setting: {name}")
print("Compose provider and rate-limit settings verified (synthetic configuration only).")
