 backup-rashmina-before-sync


using System.Text;
using System.Text.Json;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
 develop
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.IdentityModel.Tokens;
using Reqviora.Application.Common.Interfaces;
using Reqviora.Application.Features.Authentication.Interfaces;
using Reqviora.Application.Features.Projects.Interfaces;
using Reqviora.Application.Features.RequirementReview;
using Reqviora.Application.Features.AIOrchestration;
using Reqviora.Application.Features.VoiceProcessing;
using Reqviora.Application.Features.DocumentIntelligence;
using Reqviora.Application.Features.Mcp;
using Reqviora.Application.Features.Exports;
using Reqviora.Application.Features.Validation;
using Reqviora.Application.Features.PlatformSettings;
using Reqviora.Application.Features.Incidents;
using Reqviora.Application.Features.AdminProfile;
using Reqviora.Application.Features.Sharing;
using Reqviora.Application.Features.AdminHealth;
using Reqviora.Application.Features.Billing;
using Reqviora.Infrastructure.Authentication;
using Reqviora.Infrastructure.Authorization;
using Reqviora.Infrastructure.Persistence;
using Reqviora.Infrastructure.Repositories;
using Reqviora.Infrastructure.Services;
using Reqviora.Infrastructure.Security;
using Reqviora.Review.Persistence;

namespace Reqviora.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
 backup-rashmina-before-sync
        IConfiguration configuration)
    {
        var connectionString =
            configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException(
                "Connection string 'DefaultConnection' not found.");

        services.AddDbContext<ReqvioraDbContext>(options =>
            options.UseSqlServer(connectionString));

        services.AddSingleton<IUserRepository, UserRepository>();
        services.AddSingleton<IProjectRepository, ProjectRepository>();
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<ITokenService, JwtTokenService>();
        services.AddScoped<IEmailService, EmailService>();
        services.AddScoped<IFileStorageService, FileStorageService>();
        services.AddScoped<IAIService, AIService>();

        return services;

        IConfiguration configuration,
        IHostEnvironment environment)
    {
        const string workerOptOutKey = "Development:DisableBackgroundWorkers";
        var disableBackgroundWorkers = false;
        if (environment.IsDevelopment() &&
            configuration[workerOptOutKey] is { } workerOptOut &&
            !bool.TryParse(workerOptOut, out disableBackgroundWorkers))
        {
            throw new InvalidOperationException($"'{workerOptOutKey}' must be true or false.");
        }

        var connectionString = configuration.GetConnectionString("ReqvioraDatabase");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                "Connection string 'ReqvioraDatabase' is required. Configure it with user secrets or an environment variable.");
        }

        var databaseProvider = configuration["Database:Provider"] ?? "PostgreSql";
        services.AddDbContext<ReqvioraDbContext>(options =>
        {
            if (databaseProvider.Equals("SqlServer", StringComparison.OrdinalIgnoreCase))
                options.UseSqlServer(connectionString, sql => sql.MigrationsAssembly("Reqviora.SqlServer.Persistence"));
            else
                options.UseNpgsql(connectionString, npgsql =>
                    npgsql.MigrationsAssembly(typeof(ReqvioraDbContext).Assembly.FullName));
        });

        var healthChecks = services.AddHealthChecks()
            .AddDbContextCheck<ReqvioraDbContext>(
                name: databaseProvider,
                tags: ["ready"])
            .AddCheck<ReviewSchemaHealthCheck>("review-schema", tags: ["ready"],
                timeout: TimeSpan.FromSeconds(15));

        var smtp = configuration.GetSection(SmtpOptions.SectionName).Get<SmtpOptions>() ?? new SmtpOptions();
        if (!string.IsNullOrWhiteSpace(smtp.Host))
            healthChecks.AddCheck("smtp", new TcpEndpointHealthCheck(smtp.Host, smtp.Port), tags: ["ready"]);
        var storage = configuration.GetSection(StorageOptions.SectionName).Get<StorageOptions>() ?? new StorageOptions();
        if (storage.RequireAntivirus)
            healthChecks.AddCheck("antivirus", new TcpEndpointHealthCheck(storage.ClamAvHost, storage.ClamAvPort), tags: ["ready"]);

        var jwtSection = configuration.GetSection(JwtOptions.SectionName);
        var jwtOptions = jwtSection.Get<JwtOptions>()
            ?? throw new InvalidOperationException("JWT configuration is required.");
        if (string.IsNullOrWhiteSpace(jwtOptions.Issuer) ||
            string.IsNullOrWhiteSpace(jwtOptions.Audience) ||
            jwtOptions.Key.Length < 32 ||
            jwtOptions.AccessTokenMinutes is < 1 or > 60 ||
            jwtOptions.RefreshTokenDays is < 1 or > 90)
        {
            throw new InvalidOperationException(
                "JWT configuration is invalid. Use a secret key of at least 32 characters and supported token lifetimes.");
        }

        services.Configure<JwtOptions>(jwtSection);
        services.AddSingleton(TimeProvider.System);
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                options.MapInboundClaims = false;
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = jwtOptions.Issuer,
                    ValidateAudience = true,
                    ValidAudience = jwtOptions.Audience,
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtOptions.Key)),
                    ValidateLifetime = true,
                    ClockSkew = TimeSpan.FromSeconds(30),
                    NameClaimType = ClaimTypes.Name,
                    RoleClaimType = ClaimTypes.Role
                };
                options.Events = new JwtBearerEvents
                {
                    OnTokenValidated = async context =>
                    {
                        var subject = context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier)
                            ?? context.Principal?.FindFirstValue("sub");
                        var presented = context.Principal?.FindFirstValue(SessionFingerprint.ClaimType);
                        if (!Guid.TryParse(subject, out var userId) || string.IsNullOrWhiteSpace(presented))
                        {
                            context.Fail("The session is no longer valid.");
                            return;
                        }

                        var db = context.HttpContext.RequestServices.GetRequiredService<ReqvioraDbContext>();
                        var state = await db.Users.AsNoTracking()
                            .Where(user => user.Id == userId)
                            .Select(user => new
                            {
                                user.SessionVersion,
                                user.Email,
                                user.IsDisabled,
                                user.MfaEnabled,
                                user.MfaSecretProtected,
                                RoleName = user.RoleId == null ? null : db.Roles
                                    .Where(role => role.Id == user.RoleId)
                                    .Select(role => role.Name)
                                    .SingleOrDefault()
                            })
                            .SingleOrDefaultAsync(context.HttpContext.RequestAborted);
                        if (state is null || state.IsDisabled ||
                            !SessionFingerprint.Matches(presented, state.SessionVersion))
                        {
                            context.Fail("The session is no longer valid.");
                            return;
                        }

                        var sessionClaim = context.Principal?.FindFirstValue(TokenClaimTypes.SessionId);
                        if (sessionClaim is not null)
                        {
                            var sessionNow = context.HttpContext.RequestServices
                                .GetRequiredService<TimeProvider>().GetUtcNow();
                            if (!Guid.TryParse(sessionClaim, out var sessionId))
                            {
                                context.Fail("The session is no longer valid.");
                                return;
                            }
                            var session = await db.RefreshTokens.AsNoTracking()
                                .Where(token => token.Id == sessionId && token.UserId == userId)
                                .Select(token => new { token.RevokedAt, token.ExpiresAt })
                                .SingleOrDefaultAsync(context.HttpContext.RequestAborted);
                            if (session is null || session.RevokedAt is not null || session.ExpiresAt <= sessionNow)
                            {
                                context.Fail("The session is no longer valid.");
                                return;
                            }
                        }

                        if (context.Principal?.Identity is ClaimsIdentity identity)
                        {
                            if (!string.IsNullOrWhiteSpace(state.RoleName) && !identity.HasClaim(ClaimTypes.Role, state.RoleName))
                                identity.AddClaim(new Claim(ClaimTypes.Role, state.RoleName));
                            var adminEmails = configuration.GetSection("Security:AdminEmails").Get<string[]>() ?? [];
                            if (adminEmails.Contains(state.Email, StringComparer.OrdinalIgnoreCase) &&
                                !identity.HasClaim(ClaimTypes.Role, "Administrator"))
                                identity.AddClaim(new Claim(ClaimTypes.Role, "Administrator"));
                            if (state.MfaEnabled && !string.IsNullOrWhiteSpace(state.MfaSecretProtected) &&
                                !identity.HasClaim(TokenClaimTypes.AdministratorMfa, "true"))
                                identity.AddClaim(new Claim(TokenClaimTypes.AdministratorMfa, "true"));
                        }
                    },
                    OnChallenge = async context =>
                    {
                        if (context.Response.HasStarted) return;
                        context.HandleResponse();
                        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                        context.Response.ContentType = "application/problem+json";
                        await context.Response.WriteAsync(JsonSerializer.Serialize(new
                        {
                            type = "https://httpstatuses.com/401",
                            title = "Authentication is required.",
                            status = StatusCodes.Status401Unauthorized,
                            instance = context.Request.Path.Value,
                            correlationId = context.HttpContext.TraceIdentifier
                        }), context.HttpContext.RequestAborted);
                    },
                    OnForbidden = async context =>
                    {
                        if (context.Response.HasStarted) return;
                        context.Response.StatusCode = StatusCodes.Status403Forbidden;
                        context.Response.ContentType = "application/problem+json";
                        await context.Response.WriteAsync(JsonSerializer.Serialize(new
                        {
                            type = "https://httpstatuses.com/403",
                            title = "Authorization is denied.",
                            status = StatusCodes.Status403Forbidden,
                            instance = context.Request.Path.Value,
                            correlationId = context.HttpContext.TraceIdentifier
                        }), context.HttpContext.RequestAborted);
                    }
                };
            });
        services.AddAuthorization(options =>
        {
            options.FallbackPolicy = new AuthorizationPolicyBuilder()
                .RequireAuthenticatedUser()
                .Build();
            options.AddPolicy("Administrator", policy =>
                policy.RequireAuthenticatedUser()
                    .RequireRole("Admin", "Administrator")
                    .RequireClaim(TokenClaimTypes.AdministratorMfa, "true"));
        });
        services.AddReqvioraDataProtection(configuration);
        services.AddScoped<LoginSecurityService>();
        services.AddScoped<ILoginSecurityService>(sp => sp.GetRequiredService<LoginSecurityService>());

        services.Configure<SmtpOptions>(configuration.GetSection(SmtpOptions.SectionName));
        services.Configure<StorageOptions>(configuration.GetSection(StorageOptions.SectionName));
        services.Configure<AiOptions>(configuration.GetSection(AiOptions.SectionName));
        services.Configure<StitchOptions>(configuration.GetSection("Stitch"));
        services.AddHttpClient<StitchMcpClient>(client => client.Timeout = Timeout.InfiniteTimeSpan)
            .RedactLoggedHeaders(["X-Goog-Api-Key", "Mcp-Session-Id"])
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });
        services.AddHttpClient("StitchAssets", client => client.Timeout = Timeout.InfiniteTimeSpan)
            .RemoveAllLoggers()
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });
        services.AddScoped<StitchDesignService>();
        services.Configure<AiJobOptions>(configuration.GetSection(AiJobOptions.SectionName));
        services.Configure<OcrOptions>(configuration.GetSection(OcrOptions.SectionName));
        services.Configure<ProjectInvitationOptions>(configuration.GetSection(ProjectInvitationOptions.SectionName));
        services.Configure<BillingOptions>(configuration.GetSection(BillingOptions.SectionName));
        var ai = configuration.GetSection(AiOptions.SectionName).Get<AiOptions>() ?? new AiOptions();
        if (ai.UsesGemini)
            services.AddHttpClient<IAIService, GeminiAiService>(client => client.Timeout = Timeout.InfiniteTimeSpan)
                .RedactLoggedHeaders(["x-goog-api-key"])
                .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
        else if (string.Equals(ai.Provider, "OpenAICompatible", StringComparison.OrdinalIgnoreCase))
            services.AddHttpClient<IAIService, AIService>(client =>
            {
                client.BaseAddress = new Uri(ai.Endpoint, UriKind.Absolute);
                client.Timeout = TimeSpan.FromSeconds(Math.Clamp(ai.TimeoutSeconds, 10, 600));
            }).RemoveAllLoggers()
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });
        else
        {
            throw new InvalidOperationException("AI:Provider must be OpenAICompatible or Gemini.");
        }
        services.AddScoped<IStructuredAiProvider, StructuredAiProvider>();
        services.AddScoped<StitchCandidateService>();
        services.AddHttpClient<IVoiceTranscriber, OpenAiCompatibleVoiceTranscriber>(client =>
        {
            client.BaseAddress = new Uri(ai.Endpoint, UriKind.Absolute);
            client.Timeout = TimeSpan.FromSeconds(Math.Clamp(ai.TimeoutSeconds, 10, 600));
        }).RemoveAllLoggers()
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });
        var ocr = configuration.GetSection(OcrOptions.SectionName).Get<OcrOptions>() ?? new OcrOptions();
        services.AddHttpClient<IDocumentOcrProvider, HttpDocumentOcrProvider>(client =>
        {
            client.BaseAddress = Uri.TryCreate(ocr.Endpoint, UriKind.Absolute, out var endpoint)
                ? endpoint
                : new Uri("https://localhost/");
            client.Timeout = TimeSpan.FromSeconds(Math.Clamp(ocr.TimeoutSeconds, 10, 600));
        }).RemoveAllLoggers()
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });
        if (storage.Provider.Equals("Supabase", StringComparison.OrdinalIgnoreCase))
        {
            services.AddHttpClient<SupabaseFileStorageService>(client =>
            {
                client.BaseAddress = new Uri(storage.SupabaseUrl, UriKind.Absolute);
                client.Timeout = TimeSpan.FromSeconds(120);
            }).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false })
                .RedactLoggedHeaders(["apikey", "Authorization"]);
        }
        var billing = configuration.GetSection(BillingOptions.SectionName).Get<BillingOptions>() ?? new BillingOptions();
        services.AddHttpClient<IPayHereRefundGateway, PayHereRefundGateway>(client =>
        {
            client.BaseAddress = new Uri(billing.Sandbox
                ? "https://sandbox.payhere.lk/merchant/v1/"
                : "https://www.payhere.lk/merchant/v1/");
            client.Timeout = TimeSpan.FromSeconds(30);
        });
        services.AddScoped<IAiJobRepository, AiJobRepository>();
        services.AddScoped<Reqviora.Application.Features.Billing.IProjectCheckoutOrders, Reqviora.Infrastructure.Services.ProjectCheckoutOrders>();
        services.AddScoped<Reqviora.Application.Features.Billing.IPaymentNotificationService, Reqviora.Infrastructure.Services.PaymentNotificationService>();
        services.AddScoped<Reqviora.Application.Features.Billing.IProjectBillingAccess, Reqviora.Infrastructure.Services.ProjectBillingAccessService>();
        services.AddScoped<Reqviora.Application.Features.Billing.IProjectPaymentHistory, Reqviora.Infrastructure.Services.ProjectPaymentHistoryService>();
        services.AddScoped<Reqviora.Application.Features.Billing.IAdminBillingService, Reqviora.Infrastructure.Services.AdminBillingService>();
        services.AddScoped<Reqviora.Application.Features.Billing.IPaymentRefundService, Reqviora.Infrastructure.Services.PaymentRefundService>();
        services.AddSingleton<AiWorkerSignal>();
        services.AddScoped<IAiQueueMonitoring, AiQueueMonitoring>();
        services.AddScoped<IAIJobQueue, PersistentAiJobService>();
        if (!disableBackgroundWorkers)
        {
            services.AddHostedService<AiJobWorker>();
            services.AddHostedService<RetentionWorker>();
        }

        return services
            .AddScoped<IUserRepository, UserRepository>()
            .AddScoped<IProjectRepository, ProjectRepository>()
            .AddScoped<IRequirementReviewAccessPolicy, ProjectOwnerRequirementReviewAccessPolicy>()
            .AddScoped<IRequirementReviewStore>(_ => databaseProvider.Equals("SqlServer", StringComparison.OrdinalIgnoreCase)
                ? new SqlServerRequirementReviewStore(connectionString)
                : new PostgresRequirementReviewStore(connectionString))
            .AddScoped<IClarificationStore>(_ => new ClarificationStore(connectionString,
                databaseProvider.Equals("SqlServer", StringComparison.OrdinalIgnoreCase)))
            .AddScoped<IRequirementCandidateStore>(_ => new RequirementCandidateStore(connectionString,
                databaseProvider.Equals("SqlServer", StringComparison.OrdinalIgnoreCase)))
            .AddScoped<IUnitOfWork, UnitOfWork>()
            .AddScoped<ProjectDraftService>()
            .AddScoped<IValidationHealth, ValidationHealth>()
            .AddScoped<IAdminSystemHealth, AdminSystemHealth>()
            .AddScoped<IPlatformSettings, PlatformSettingsService>()
            .AddScoped<IIncidentManagement, IncidentManagementService>()
            .AddScoped<IAdminProfileService, AdminProfileService>()
            .AddScoped<IProjectInvitationRepository, ProjectInvitationRepository>()
            .AddScoped<IProjectInvitationService, ProjectInvitationService>()
            .AddScoped<IBillingService, BillingService>()
            .AddScoped<ProjectExportService>()
            .AddScoped<IMcpGrantService, McpGrantService>()
            .AddScoped<IExportDiagnosticsService, ExportDiagnosticsService>()
            .AddScoped<ITokenService, JwtTokenService>()
            .AddScoped<IEmailTransport, SmtpEmailTransport>()
            .AddScoped<IEmailService, EmailService>()
            .AddScoped<IDocumentTextParser, DocumentTextParser>()
            .AddScoped<IFileThreatScanner, ClamAvFileThreatScanner>()
            .AddScoped<IFileStorageService>(serviceProvider =>
                storage.Provider.Equals("Supabase", StringComparison.OrdinalIgnoreCase)
                    ? serviceProvider.GetRequiredService<SupabaseFileStorageService>()
                    : serviceProvider.GetRequiredService<FileStorageService>())
            .AddScoped<FileStorageService>()
            .AddScoped<IPrivateObjectInventory>(provider => storage.Provider.Equals("Supabase", StringComparison.OrdinalIgnoreCase)
                ? provider.GetRequiredService<SupabaseFileStorageService>()
                : provider.GetRequiredService<FileStorageService>())
            .AddScoped<StorageOrphanReview>();
develop
    }
}
