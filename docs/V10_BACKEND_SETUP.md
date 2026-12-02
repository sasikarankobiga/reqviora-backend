# V10 backend setup

Clone the Kobiga branch, not main or develop. Use the SDK pinned by global.json (10.0.401 at the time of writing). A local SDK override must not be committed.

```powershell
git clone --branch Kobiga https://github.com/sasikarankobiga/reqviora-backend.git
cd reqviora-backend
dotnet restore
dotnet tool restore
dotnet build --no-restore
dotnet test --no-build --no-restore
```

Configure a dedicated development database and a randomly generated signing key using dotnet user-secrets or environment variables. Never commit credentials. Configuration keys are defined in src/Reqviora.Api/appsettings.json.

| Configuration group | Keys / purpose |
| --- | --- |
| Database | ConnectionStrings__ReqvioraDatabase, Database__Provider |
| Authentication | Jwt__Key, Jwt__Issuer, Jwt__Audience |
| Web | Cors__AllowedOrigins__0, AccountLinks__BaseUrl |
| Storage | Storage__Provider, Storage__RootPath, Storage__MaxFileBytes, Storage__RequireAntivirus |
| Supabase private storage | Storage__SupabaseUrl, Storage__SupabaseBucket, Storage__SupabaseServiceKey, Storage__SignedUrlSeconds |
| Email | Smtp__Host, Smtp__Port, Smtp__UserName, Smtp__Password, Smtp__FromAddress |
| AI | AI__Enabled, AI__Provider, AI__Endpoint, AI__ApiKey, AI__Model, AI__TranscriptionModel |
| OCR | OCR__Enabled, OCR__Endpoint, OCR__ApiKey, OCR__Provider |
| Billing | See the Billing and PayHere sections of appsettings.json |
| Data protection | Configure persistent protected keys for production as described in the repository README |

For a dedicated PostgreSQL development database only, review the migration history, back up any existing data, and run:

```powershell
dotnet ef database update --project src/Reqviora.Infrastructure --startup-project src/Reqviora.Api
```

Apply the matching review-store schema scripts described in the root README if not already applied. For SQL Server use the separate SQL Server migration project and its documented design-time connection setting. Do not use these commands against a shared or production database without authorization and a reviewed deployment plan.

The new profile migration adds two nullable columns to Users and must be applied before running the new API against an existing database. No existing avatar data is required.

```powershell
$env:ASPNETCORE_ENVIRONMENT = "Development"
dotnet run --project src/Reqviora.Api --no-build --no-restore --urls http://localhost:5264
```

Keep the backend process running. Check http://localhost:5264/health/live, /health/ready, /swagger/index.html and /swagger/v1/swagger.json. A healthy liveness response alone does not establish database or external-provider readiness.

Configure the Flutter client base URL and disable local demo mode using the defines actually supported by the client. The development CORS policy already includes localhost and 127.0.0.1 on port 5311. Use HTTPS and appropriate production CORS settings in deployed environments.
