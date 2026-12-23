using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Reqviora.Api.Features.Authentication;
using Reqviora.Application.Common.Interfaces;
using Reqviora.Application.Features.Billing;
using Reqviora.Domain.Entities;
using Reqviora.Infrastructure.Authentication;
using Reqviora.Infrastructure.Persistence;
using Reqviora.Infrastructure.Security;
using Reqviora.Infrastructure.Services;
using Xunit;

namespace Reqviora.Api.IntegrationTests;

public sealed partial class AccountSecurityEndpointsTests
{
    [Fact]
    public async Task Unpublished_policy_cannot_be_accepted()
    {
        using var factory = new AccountApiFactory();
        factory.VerifySeedUser();
        using var client = factory.AuthenticatedClient();
        using var list = await client.GetAsync("/api/policies");
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        using var body = JsonDocument.Parse(await list.Content.ReadAsStringAsync());
        Assert.Empty(body.RootElement.EnumerateArray());
        using var decision = await client.PostAsJsonAsync("/api/policies/me", new
        { key = "terms", version = "1", sha256 = new string('a', 64), accepted = true });
        Assert.Equal(HttpStatusCode.Conflict, decision.StatusCode);
    }

    [Fact]
    public async Task PayHere_callback_applies_checkout_orders_once_without_legacy_checkout_enabled()
    {
        var merchantSecret = Guid.NewGuid().ToString("N");
        var options = new BillingOptions
        {
            Enabled = true, Sandbox = true, MerchantId = "synthetic-merchant", MerchantSecret = merchantSecret,
            DefaultProjectPriceUsdMinor = 12_500,
            ReturnUrl = "https://app.example.test/payment/return",
            CancelUrl = "https://app.example.test/payment/cancel",
            NotifyUrl = "https://api.example.test/api/billing/payhere/notify"
        };
        using var factory = new AccountApiFactory(billing: options);
        using var client = factory.CreateClient();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ReqvioraDbContext>();
        var project = new Project { Name = "Checkout fixture", OwnerId = factory.User.Id };
        db.Projects.Add(project);
        await db.SaveChangesAsync();
        var checkout = await scope.ServiceProvider.GetRequiredService<IBillingService>().CreateCheckoutAsync(
            project.Id, factory.User.Id, new BillingCheckoutContact("Test", "Buyer", "buyer@example.test",
                "0700000000", "Test Road", "Colombo", "Sri Lanka"), default);

        var signatureMessage = options.MerchantId + checkout.OrderId + "125.00USD2" +
            Convert.ToHexString(MD5.HashData(System.Text.Encoding.UTF8.GetBytes(merchantSecret)));
        var signature = Convert.ToHexString(MD5.HashData(System.Text.Encoding.UTF8.GetBytes(signatureMessage)));
        foreach (var proof in new[] { new string('0', 32), signature, signature })
        {
            using var form = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["merchant_id"] = options.MerchantId, ["order_id"] = checkout.OrderId,
                ["payment_id"] = "synthetic-payment", ["payhere_amount"] = "125.00",
                ["payhere_currency"] = "USD", ["status_code"] = "2", ["md5sig"] = proof
            });
            using var response = await client.PostAsync("/api/billing/payhere/notify", form);
            Assert.Equal(proof == signature ? HttpStatusCode.OK : HttpStatusCode.BadRequest, response.StatusCode);
        }

        Assert.Equal(checkout.PaymentId, (await db.ProjectEntitlements.AsNoTracking().SingleAsync()).PaymentOrderId);
        Assert.Equal(1, await db.PaymentTransactions.CountAsync());
    }

    [Theory]
    [InlineData("/api/projects", false, HttpStatusCode.Unauthorized)]
    [InlineData("/api/missing-route", true, HttpStatusCode.NotFound)]
    public async Task Api_error_responses_prohibit_storage_and_content_sniffing(
        string route, bool authenticated, HttpStatusCode expectedStatus)
    {
        using var factory = new AccountApiFactory();
        factory.VerifySeedUser();
        using var client = authenticated ? factory.AuthenticatedClient() : factory.CreateClient();
        using var response = await client.GetAsync(route);

        Assert.Equal(expectedStatus, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore ?? false);
        Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
    }

    [Fact]
    public async Task Request_audit_does_not_save_uncommitted_business_changes()
    {
        using var factory = new AccountApiFactory();
        using var request = factory.Services.CreateScope();
        var db = request.ServiceProvider.GetRequiredService<ReqvioraDbContext>();
        var middleware = new Reqviora.Api.Middleware.AuditMiddleware(async _ =>
        {
            var user = await db.Users.SingleAsync(item => item.Id == factory.User.Id);
            user.DisplayName = "Uncommitted request change";
        });
        var context = new DefaultHttpContext { RequestServices = request.ServiceProvider };
        context.Request.Method = "POST";
        context.Request.Path = "/api/test-audit";
        await middleware.InvokeAsync(context,
            request.ServiceProvider.GetRequiredService<IServiceScopeFactory>(),
            TimeProvider.System,
            request.ServiceProvider.GetRequiredService<Microsoft.Extensions.Configuration.IConfiguration>(),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<Reqviora.Api.Middleware.AuditMiddleware>.Instance);

        Assert.Equal(factory.User.DisplayName, factory.ReadUser().DisplayName);
        Assert.Contains(factory.ReadAuditEvents(), item => item.Path == "/api/test-audit");
    }

    [Theory]
    [InlineData("/api/auth/login")]
    [InlineData("/api/auth/refresh")]
    public async Task Responses_containing_session_credentials_prohibit_caching(string endpoint)
    {
        using var factory = new AccountApiFactory();
        factory.VerifySeedUser();
        using var client = factory.CreateClient();
        using var challenge = await client.PostAsJsonAsync("/api/auth/login",
            new { email = factory.User.Email, password = "Initial-Password-123!" });
        Assert.Equal(HttpStatusCode.Unauthorized, challenge.StatusCode);
        using var login = await client.PostAsJsonAsync("/api/auth/login",
            new { email = factory.User.Email, password = "Initial-Password-123!", otpCode = factory.Email.LastBody() });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        if (endpoint == "/api/auth/login")
        {
            Assert.True(login.Headers.CacheControl?.NoStore ?? false);
            return;
        }

        using var credentials = JsonDocument.Parse(await login.Content.ReadAsStringAsync());
        var refreshToken = credentials.RootElement.GetProperty("refreshToken").GetString();
        using var refresh = await client.PostAsJsonAsync(endpoint, new { refreshToken });
        Assert.Equal(HttpStatusCode.OK, refresh.StatusCode);
        Assert.True(refresh.Headers.CacheControl?.NoStore ?? false);
    }

    [Fact]
    public async Task Registration_sends_verification_without_session_and_login_requires_confirmation()
    {
        using var factory = new AccountApiFactory();
        using var client = factory.CreateClient();
        var credentials = new { email = "new@example.test", password = "Initial-Password-123!" };
        using var registered = await client.PostAsJsonAsync("/api/auth/register", new
        { credentials.email, credentials.password, displayName = "New Person" });
        Assert.True(registered.StatusCode == HttpStatusCode.Created, await registered.Content.ReadAsStringAsync());
        using var json = JsonDocument.Parse(await registered.Content.ReadAsStringAsync());
        Assert.True(json.RootElement.GetProperty("verificationEmailSent").GetBoolean());
        Assert.False(json.RootElement.GetProperty("emailVerified").GetBoolean());
        Assert.False(json.RootElement.TryGetProperty("accessToken", out _));
        Assert.False(json.RootElement.TryGetProperty("refreshToken", out _));
        using var blocked = await client.PostAsJsonAsync("/api/auth/login", credentials);
        Assert.Equal(HttpStatusCode.Unauthorized, blocked.StatusCode);
        using var confirmed = await client.PostAsJsonAsync("/api/account-security/email-verification/confirm", new { token = factory.Email.LastToken() });
        Assert.Equal(HttpStatusCode.NoContent, confirmed.StatusCode);
        using var challenge = await client.PostAsJsonAsync("/api/auth/login", credentials);
        Assert.Equal(HttpStatusCode.Unauthorized, challenge.StatusCode);
        using var login = await client.PostAsJsonAsync("/api/auth/login", new
        { credentials.email, credentials.password, otpCode = factory.Email.LastBody() });
        Assert.True(login.StatusCode == HttpStatusCode.OK, await login.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData("SMTP_550", false)]
    [InlineData("SMTP_TIMEOUT", true)]
    public async Task Registration_preserves_unverified_account_and_allows_resend_after_delivery_failure(
        string errorCode, bool isTransient)
    {
        using var factory = new AccountApiFactory();
        factory.Email.NextFailure = new EmailDeliveryException(errorCode, isTransient);
        using var client = factory.CreateClient();
        const string email = "delivery-failure@example.test";
        var request = new { email, password = "Initial-Password-123!", displayName = "Delivery Test" };

        using var registered = await client.PostAsJsonAsync("/api/auth/register", request);
        Assert.Equal(HttpStatusCode.Created, registered.StatusCode);
        using var body = JsonDocument.Parse(await registered.Content.ReadAsStringAsync());
        Assert.False(body.RootElement.GetProperty("verificationEmailSent").GetBoolean());
        Assert.False(body.RootElement.GetProperty("emailVerified").GetBoolean());
        Assert.Equal(0, factory.Email.Count);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ReqvioraDbContext>();
        var user = Assert.Single(await db.Users.AsNoTracking()
            .Where(x => x.NormalizedEmail == email.ToUpperInvariant()).ToListAsync());
        Assert.Equal(body.RootElement.GetProperty("userId").GetGuid(), user.Id);
        Assert.False(user.EmailVerified);
        var failedToken = Assert.Single(await db.AccountActionTokens.AsNoTracking()
            .Where(x => x.UserId == user.Id).ToListAsync());
        Assert.Equal(AccountActionPurpose.EmailVerification, failedToken.Purpose);
        Assert.NotNull(failedToken.ConsumedAt);

        using var blocked = await client.PostAsJsonAsync("/api/auth/login", request);
        Assert.Equal(HttpStatusCode.Unauthorized, blocked.StatusCode);
        using var resend = await client.PostAsJsonAsync("/api/account-security/email-verification/resend", new { email });
        Assert.Equal(HttpStatusCode.Accepted, resend.StatusCode);
        Assert.Equal(1, factory.Email.Count);
        using var confirmed = await client.PostAsJsonAsync("/api/account-security/email-verification/confirm",
            new { token = factory.Email.LastToken() });
        Assert.Equal(HttpStatusCode.NoContent, confirmed.StatusCode);
        Assert.True(await db.Users.AsNoTracking().Where(x => x.Id == user.Id).Select(x => x.EmailVerified).SingleAsync());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Registration_rejects_normalized_duplicates(bool verified)
    {
        using var factory = new AccountApiFactory();
        if (verified) factory.VerifySeedUser();
        using var client = factory.CreateClient();
        using var response = await client.PostAsJsonAsync("/api/auth/register", new
        {
            email = $"  {factory.User.Email.ToUpperInvariant()}  ",
            password = "Initial-Password-123!",
            displayName = "Duplicate Test"
        });
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("Email is already registered.", body.RootElement.GetProperty("title").GetString());
        Assert.Equal(0, factory.Email.Count);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ReqvioraDbContext>();
        Assert.Equal(factory.User.Id, (await db.Users.AsNoTracking().SingleAsync()).Id);
        Assert.Equal(verified, factory.ReadUser().EmailVerified);
    }

    [Fact]
    public async Task Registration_does_not_report_success_if_verification_token_persistence_fails()
    {
        using var factory = new AccountApiFactory(failVerificationTokenSave: true);
        using var client = factory.CreateClient();
        using var response = await client.PostAsJsonAsync("/api/auth/register", new
        {
            email = "token-save-failure@example.test",
            password = "Initial-Password-123!",
            displayName = "Persistence Test"
        });
        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal(0, factory.Email.Count);
    }

    [Fact]
    public async Task Delivery_cancellation_propagates_from_verification_sender()
    {
        using var factory = new AccountApiFactory();
        using var cancellation = new CancellationTokenSource();
        factory.Email.BeforeSend = cancellation.Cancel;
        using var scope = factory.Services.CreateScope();
        var sender = scope.ServiceProvider.GetRequiredService<EmailVerificationSender>();

        var error = await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => sender.SendAsync(factory.User, cancellation.Token));
        Assert.Equal(cancellation.Token, error.CancellationToken);
        Assert.Equal(0, factory.Email.Count);
    }

    [Fact]
    public async Task Fresh_account_login_points_to_email_verification_only_after_correct_password()
    {
        using var factory = new AccountApiFactory();
        using var client = factory.CreateClient();
        const string email = "new-login@example.test";
        const string password = "Initial-Password-123!";
        using var registration = await client.PostAsJsonAsync("/api/auth/register",
            new { email, password, displayName = "New Login" });
        Assert.Equal(HttpStatusCode.Created, registration.StatusCode);

        using var incorrect = await client.PostAsJsonAsync("/api/auth/login/challenge",
            new { email, password = "Wrong-password-123!" });
        Assert.Equal(HttpStatusCode.Unauthorized, incorrect.StatusCode);
        using var incorrectBody = JsonDocument.Parse(await incorrect.Content.ReadAsStringAsync());
        Assert.Equal("login_challenge_unavailable", incorrectBody.RootElement.GetProperty("code").GetString());

        using var unverified = await client.PostAsJsonAsync("/api/auth/login/challenge", new { email, password });
        Assert.Equal(HttpStatusCode.Unauthorized, unverified.StatusCode);
        using var unverifiedBody = JsonDocument.Parse(await unverified.Content.ReadAsStringAsync());
        Assert.Equal("email_verification_required", unverifiedBody.RootElement.GetProperty("code").GetString());
        Assert.False(unverifiedBody.RootElement.TryGetProperty("challengeId", out _));
        Assert.False(unverified.Headers.Contains("Set-Cookie"));
        Assert.Equal(1, factory.Email.Count);
    }

    [Fact]
    public async Task Dedicated_email_challenge_returns_metadata_and_verifies_bound_id_once()
    {
        using var factory = new AccountApiFactory();
        factory.VerifySeedUser();
        using var client = factory.CreateClient();
        var credentials = new { email = factory.User.Email, password = "Initial-Password-123!", deviceId = "dedicated-otp" };
        using var denied = await client.PostAsJsonAsync("/api/auth/login/challenge",
            new { credentials.email, password = "Wrong-password-123!", credentials.deviceId });
        Assert.Equal(HttpStatusCode.Unauthorized, denied.StatusCode);
        using var start = await client.PostAsJsonAsync("/api/auth/login/challenge", credentials);
        Assert.Equal(HttpStatusCode.Accepted, start.StatusCode);
        using var body = JsonDocument.Parse(await start.Content.ReadAsStringAsync());
        Assert.Equal("email_otp_required", body.RootElement.GetProperty("code").GetString());
        var challengeId = body.RootElement.GetProperty("challengeId").GetGuid();
        Assert.Equal(5, body.RootElement.GetProperty("attemptsRemaining").GetInt32());
        var otp = factory.Email.LastBody();
        using var incorrect = await client.PostAsJsonAsync("/api/auth/login/challenge/verify",
            new { credentials.email, credentials.password, credentials.deviceId, otpCode = otp, challengeId = Guid.NewGuid() });
        Assert.Equal(HttpStatusCode.Unauthorized, incorrect.StatusCode);
        var verification = new { credentials.email, credentials.password, credentials.deviceId, otpCode = otp, challengeId };
        using var verified = await client.PostAsJsonAsync("/api/auth/login/challenge/verify", verification);
        Assert.Equal(HttpStatusCode.OK, verified.StatusCode);
        using var replay = await client.PostAsJsonAsync("/api/auth/login/challenge/verify", verification);
        Assert.Equal(HttpStatusCode.Unauthorized, replay.StatusCode);
    }

    [Fact]
    public async Task Every_ordinary_login_uses_a_single_use_email_code()
    {
        using var factory = new AccountApiFactory();
        factory.VerifySeedUser();
        using var client = factory.CreateClient();
        var address = factory.User.Email;
        const string password = "Initial-Password-123!";
        async Task<HttpResponseMessage> Login(string device, string? code = null) =>
            await client.PostAsJsonAsync("/api/auth/login", new { email = address, password, deviceId = device, otpCode = code });
        using var first = await Login("known-device");
        Assert.Equal(HttpStatusCode.Unauthorized, first.StatusCode);
        Assert.Equal(1, factory.Email.Count);
        var otp = factory.Email.LastBody();
        Assert.Matches("^[0-9]{6}$", otp);
        using var wrongDevice = await Login("another-device", otp);
        Assert.Equal(HttpStatusCode.Unauthorized, wrongDevice.StatusCode);
        using var accepted = await Login("known-device", otp);
        Assert.True(accepted.StatusCode == HttpStatusCode.OK, await accepted.Content.ReadAsStringAsync());
        using var replay = await Login("known-device", otp);
        Assert.Equal(HttpStatusCode.Unauthorized, replay.StatusCode);
        using var nextLogin = await Login("known-device");
        Assert.Equal(HttpStatusCode.Unauthorized, nextLogin.StatusCode);
        Assert.Equal(2, factory.Email.Count);
    }

    [Fact]
    public async Task Ordinary_user_with_totp_enrolled_still_requires_email_otp()
    {
        using var factory = new AccountApiFactory();
        factory.EnableSeedMfa();
        using var client = factory.CreateClient();
        var request = new
        {
            email = factory.User.Email,
            password = "Initial-Password-123!",
            deviceId = "ordinary-with-totp"
        };
        using var challenge = await client.PostAsJsonAsync("/api/auth/login", request);
        Assert.Equal(HttpStatusCode.Unauthorized, challenge.StatusCode);
        Assert.Equal(1, factory.Email.Count);
        using var accepted = await client.PostAsJsonAsync("/api/auth/login", new
        { request.email, request.password, request.deviceId, otpCode = factory.Email.LastBody() });
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
    }

    [Fact]
    public async Task Email_login_challenge_allows_five_attempts_then_locks_and_rejects_expiry()
    {
        using var factory = new AccountApiFactory();
        factory.VerifySeedUser();
        using var client = factory.CreateClient();
        async Task<HttpResponseMessage> Login(string device, string? code = null) =>
            await client.PostAsJsonAsync("/api/auth/login", new
            { email = factory.User.Email, password = "Initial-Password-123!", deviceId = device, otpCode = code });
        using var challenge = await Login("new");
        Assert.Equal(HttpStatusCode.Unauthorized, challenge.StatusCode);
        var otp = factory.Email.LastBody();
        var wrongCode = otp == "000000" ? "000001" : "000000";
        for (var attempt = 0; attempt < 5; attempt++)
        {
            using var wrong = await Login("new", wrongCode);
            Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);
        }
        using var locked = await Login("new", otp);
        Assert.Equal(HttpStatusCode.Unauthorized, locked.StatusCode);
        using var second = await Login("new");
        Assert.Equal(HttpStatusCode.Unauthorized, second.StatusCode);
        var secondOtp = factory.Email.LastBody();
        Assert.Equal(2, factory.Email.Count);
        factory.ExpireAccountTokens();
        using var expired = await Login("new", secondOtp);
        Assert.Equal(HttpStatusCode.Unauthorized, expired.StatusCode);
    }

    [Fact]
    public async Task Email_login_challenge_is_consumed_once_under_concurrent_verification()
    {
        using var factory = new AccountApiFactory();
        factory.VerifySeedUser();
        using var firstClient = factory.CreateClient();
        using var secondClient = factory.CreateClient();
        var request = new
        {
            email = factory.User.Email,
            password = "Initial-Password-123!",
            deviceId = "concurrent-device"
        };
        using var challenge = await firstClient.PostAsJsonAsync("/api/auth/login", request);
        Assert.Equal(HttpStatusCode.Unauthorized, challenge.StatusCode);
        var otp = factory.Email.LastBody();

        var attempts = await Task.WhenAll(
            firstClient.PostAsJsonAsync("/api/auth/login", new
            { request.email, request.password, request.deviceId, otpCode = otp }),
            secondClient.PostAsJsonAsync("/api/auth/login", new
            { request.email, request.password, request.deviceId, otpCode = otp }));
        try
        {
            Assert.Single(attempts, response => response.StatusCode == HttpStatusCode.OK);
            Assert.Single(attempts, response => response.StatusCode == HttpStatusCode.Unauthorized);
        }
        finally
        {
            foreach (var response in attempts) response.Dispose();
        }
    }

    [Fact]
    public async Task Email_login_delivery_failure_invalidates_the_challenge_and_issues_no_session()
    {
        using var factory = new AccountApiFactory();
        factory.VerifySeedUser();
        factory.Email.NextFailure = new EmailDeliveryException("SMTP_TIMEOUT", true);
        using var client = factory.CreateClient();
        using var response = await client.PostAsJsonAsync("/api/auth/login", new
        { email = factory.User.Email, password = "Initial-Password-123!", deviceId = "delivery-failure" });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal(0, factory.Email.Count);
        using var scope = factory.Services.CreateScope();
        var token = await scope.ServiceProvider.GetRequiredService<ReqvioraDbContext>()
            .AccountActionTokens.AsNoTracking().SingleAsync(x => x.Purpose == AccountActionPurpose.SuspiciousLogin);
        Assert.NotNull(token.ConsumedAt);
        Assert.Empty(await scope.ServiceProvider.GetRequiredService<ReqvioraDbContext>()
            .RefreshTokens.Where(x => x.UserId == factory.User.Id && x.Id != factory.RefreshToken.Id).ToListAsync());
    }

    [Fact]
    public async Task Browser_session_keeps_refresh_token_http_only_and_requires_csrf_for_rotation_and_logout()
    {
        using var factory = new AccountApiFactory();
        factory.VerifySeedUser();
        using var client = factory.CreateClient();
        var credentials = new
        {
            email = factory.User.Email,
            password = "Initial-Password-123!",
            deviceId = "browser-session"
        };
        using var challenge = await client.PostAsJsonAsync("/api/auth/browser/login", credentials);
        Assert.Equal(HttpStatusCode.Unauthorized, challenge.StatusCode);
        Assert.False(challenge.Headers.Contains("Set-Cookie"));
        using var challengeBody = JsonDocument.Parse(await challenge.Content.ReadAsStringAsync());
        Assert.Equal("second_factor_required", challengeBody.RootElement.GetProperty("code").GetString());
        using var login = await client.PostAsJsonAsync("/api/auth/browser/login", new
        { credentials.email, credentials.password, credentials.deviceId, otpCode = factory.Email.LastBody() });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var loginJson = await login.Content.ReadAsStringAsync();
        Assert.DoesNotContain("refreshToken", loginJson, StringComparison.OrdinalIgnoreCase);
        var cookies = login.Headers.GetValues("Set-Cookie").ToArray();
        var refresh = Assert.Single(cookies, value => value.StartsWith("__Host-reqviora.refresh=", StringComparison.Ordinal));
        var csrf = Assert.Single(cookies, value => value.StartsWith("__Host-reqviora.csrf=", StringComparison.Ordinal));
        Assert.Contains("httponly", refresh, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("secure", refresh, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=lax", refresh, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("httponly", csrf, StringComparison.OrdinalIgnoreCase);
        var refreshPair = refresh.Split(';', 2)[0];
        var csrfPair = csrf.Split(';', 2)[0];
        var csrfValue = csrfPair.Split('=', 2)[1];
        using var loginBody = JsonDocument.Parse(loginJson);
        Assert.Equal(csrfValue, loginBody.RootElement.GetProperty("csrfToken").GetString());

        using var anonymous = factory.CreateClient();
        using var noCookies = await anonymous.GetAsync("/api/auth/browser/csrf");
        Assert.Equal(HttpStatusCode.Unauthorized, noCookies.StatusCode);
        using var restoreRequest = new HttpRequestMessage(HttpMethod.Get, "/api/auth/browser/csrf");
        restoreRequest.Headers.Add("Origin", "https://app.example.test");
        restoreRequest.Headers.Add("Cookie", refreshPair + "; " + csrfPair);
        using var restored = await client.SendAsync(restoreRequest);
        Assert.Equal(HttpStatusCode.OK, restored.StatusCode);
        Assert.Equal("https://app.example.test",
            Assert.Single(restored.Headers.GetValues("Access-Control-Allow-Origin")));
        Assert.True(restored.Headers.CacheControl?.NoStore);
        using var restoredBody = JsonDocument.Parse(await restored.Content.ReadAsStringAsync());
        Assert.Equal(csrfValue, restoredBody.RootElement.GetProperty("csrfToken").GetString());

        using var missingCsrf = new HttpRequestMessage(HttpMethod.Post, "/api/auth/browser/refresh");
        missingCsrf.Headers.Add("Cookie", refreshPair + "; " + csrfPair);
        using var denied = await client.SendAsync(missingCsrf);
        Assert.Equal(HttpStatusCode.Unauthorized, denied.StatusCode);

        using var refreshRequest = new HttpRequestMessage(HttpMethod.Post, "/api/auth/browser/refresh");
        refreshRequest.Headers.Add("Cookie", refreshPair + "; " + csrfPair);
        refreshRequest.Headers.Add("X-CSRF-Token", csrfValue);
        using var refreshed = await client.SendAsync(refreshRequest);
        Assert.Equal(HttpStatusCode.OK, refreshed.StatusCode);
        Assert.DoesNotContain("refreshToken", await refreshed.Content.ReadAsStringAsync(),
            StringComparison.OrdinalIgnoreCase);
        var rotated = refreshed.Headers.GetValues("Set-Cookie").ToArray();
        var rotatedRefresh = Assert.Single(rotated,
            value => value.StartsWith("__Host-reqviora.refresh=", StringComparison.Ordinal)).Split(';', 2)[0];
        var rotatedCsrf = Assert.Single(rotated,
            value => value.StartsWith("__Host-reqviora.csrf=", StringComparison.Ordinal)).Split(';', 2)[0];
        var rotatedCsrfValue = rotatedCsrf.Split('=', 2)[1];
        Assert.NotEqual(csrfValue, rotatedCsrfValue);

        using var logoutRequest = new HttpRequestMessage(HttpMethod.Post, "/api/auth/browser/logout");
        logoutRequest.Headers.Add("Cookie", rotatedRefresh + "; " + rotatedCsrf);
        logoutRequest.Headers.Add("X-CSRF-Token", rotatedCsrfValue);
        using var logout = await client.SendAsync(logoutRequest);
        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
    }

    [Fact]
    public async Task Admin_ai_capabilities_distinguish_configuration_from_live_design_support()
    {
        using var factory = new AccountApiFactory(admin: true);
        factory.EnableSeedMfa();
        using var client = factory.AuthenticatedClient();
        using var response = await client.GetAsync("/api/admin/ai-jobs/capabilities");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var completion = document.RootElement.GetProperty("completion");
        Assert.Equal("openai_compatible", completion.GetProperty("provider").GetString());
        Assert.Equal("disabled", completion.GetProperty("status").GetString());
        var design = document.RootElement.GetProperty("screenDesign");
        Assert.Equal("stitch", design.GetProperty("provider").GetString());
        Assert.Equal("unavailable", design.GetProperty("status").GetString());
        Assert.Empty(design.GetProperty("supportedOperations").EnumerateArray());
    }

    [Fact]
    public async Task OpenApi_publishes_browser_response_and_csrf_header_without_bearer_requirement()
    {
        using var factory = new AccountApiFactory();
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/swagger/v1/swagger.json");
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var paths = document.RootElement.GetProperty("paths");
        var login = paths.GetProperty("/api/auth/browser/login").GetProperty("post");
        Assert.Empty(Assert.Single(login.GetProperty("security").EnumerateArray()).EnumerateObject());
        Assert.True(login.GetProperty("responses").TryGetProperty("401", out _));
        var refresh = paths.GetProperty("/api/auth/browser/refresh").GetProperty("post");
        var header = Assert.Single(refresh.GetProperty("parameters").EnumerateArray());
        Assert.Equal("X-CSRF-Token", header.GetProperty("name").GetString());
        Assert.True(header.GetProperty("required").GetBoolean());
        Assert.True(refresh.GetProperty("responses").TryGetProperty("409", out _));
        var schema = document.RootElement.GetProperty("components").GetProperty("schemas")
            .GetProperty("BrowserAuthResponseDto").GetProperty("properties");
        Assert.Equal(new[] { "accessToken", "accessTokenExpiresAt", "csrfToken", "displayName",
                "email", "tokenType", "userId" },
            schema.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal).ToArray());
    }

    [Fact]
    public async Task Credentialed_cors_allows_only_the_configured_browser_origin()
    {
        using var factory = new AccountApiFactory();
        using var client = factory.CreateClient();
        async Task<HttpResponseMessage> Preflight(string origin)
        {
            using var request = new HttpRequestMessage(HttpMethod.Options, "/api/auth/browser/refresh");
            request.Headers.Add("Origin", origin);
            request.Headers.Add("Access-Control-Request-Method", "POST");
            return await client.SendAsync(request);
        }

        using var allowed = await Preflight("https://app.example.test");
        Assert.Equal("https://app.example.test",
            Assert.Single(allowed.Headers.GetValues("Access-Control-Allow-Origin")));
        Assert.Equal("true", Assert.Single(allowed.Headers.GetValues("Access-Control-Allow-Credentials")));
        using var denied = await Preflight("https://evil.example.test");
        Assert.False(denied.Headers.Contains("Access-Control-Allow-Origin"));
        Assert.False(denied.Headers.Contains("Access-Control-Allow-Credentials"));
    }

    [Theory]
    [InlineData("refresh", HttpStatusCode.Unauthorized)]
    [InlineData("logout", HttpStatusCode.NoContent)]
    public async Task Stale_browser_credential_revokes_only_its_session_chain(string operation, HttpStatusCode status)
    {
        using var factory = new AccountApiFactory();
        factory.VerifySeedUser();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            HandleCookies = false,
            BaseAddress = new Uri("https://localhost")
        });
        using var scope = factory.Services.CreateScope();
        var tokens = scope.ServiceProvider.GetRequiredService<ITokenService>();
        var db = scope.ServiceProvider.GetRequiredService<ReqvioraDbContext>();
        var original = tokens.CreateRefreshToken();
        var independent = factory.AddSession(factory.User);
        db.RefreshTokens.Add(new RefreshToken { UserId = factory.User.Id,
            TokenHash = original.TokenHash, ExpiresAt = original.ExpiresAt });
        await db.SaveChangesAsync();
        var csrf = new string('a', 64);
        using var rotated = await Send("refresh", original.Token, csrf);
        Assert.Equal(HttpStatusCode.OK, rotated.StatusCode);
        var cookies = rotated.Headers.GetValues("Set-Cookie").ToArray();
        var replacement = Value(cookies, "__Host-reqviora.refresh");
        var replacementCsrf = Value(cookies, "__Host-reqviora.csrf");

        using var stale = await Send(operation, original.Token, csrf);
        Assert.Equal(status, stale.StatusCode);
        using var denied = await Send("refresh", replacement, replacementCsrf);
        Assert.Equal(HttpStatusCode.Unauthorized, denied.StatusCode);
        using var payload = JsonDocument.Parse(await rotated.Content.ReadAsStringAsync());
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer", payload.RootElement.GetProperty("accessToken").GetString());
        using var revokedAccess = await client.GetAsync("/api/users/me");
        Assert.Equal(HttpStatusCode.Unauthorized, revokedAccess.StatusCode);

        using var independentClient = factory.AuthenticatedSessionClient(factory.User, independent.Id);
        using var activeAccess = await independentClient.GetAsync("/api/users/me");
        Assert.Equal(HttpStatusCode.OK, activeAccess.StatusCode);

        async Task<HttpResponseMessage> Send(string route, string refresh, string proof)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/browser/" + route);
            request.Headers.Add("Cookie", $"__Host-reqviora.refresh={refresh}; __Host-reqviora.csrf={proof}");
            request.Headers.Add("X-CSRF-Token", proof);
            return await client.SendAsync(request);
        }

        static string Value(string[] cookies, string name) =>
            Assert.Single(cookies, cookie => cookie.StartsWith(name + "=", StringComparison.Ordinal))
                .Split(';', 2)[0][(name.Length + 1)..];
    }

    [Fact]
    public async Task Configured_admin_without_mfa_cannot_login_or_receive_email_otp()
    {
        using var factory = new AccountApiFactory(admin: true);
        factory.VerifySeedUser();
        using var client = factory.CreateClient();
        using var response = await client.PostAsJsonAsync("/api/auth/login", new
        { email = factory.User.Email, password = "Initial-Password-123!", deviceId = "known" });
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal(0, factory.Email.Count);
    }

    [Fact]
    public async Task Admin_bootstrap_credential_expires_and_enrollment_is_single_use()
    {
        using var factory = new AccountApiFactory(admin: true);
        factory.VerifySeedUser();
        using var client = factory.CreateClient();

        using var requested = await client.PostAsJsonAsync("/api/security/admin-mfa/bootstrap/request", new
        { email = factory.User.Email, password = "Initial-Password-123!" });
        Assert.Equal(HttpStatusCode.Accepted, requested.StatusCode);
        var expiredToken = factory.Email.LastToken();
        factory.ExpireAccountTokens();
        using var expired = await client.PostAsJsonAsync(
            "/api/security/admin-mfa/provision", new { token = expiredToken });
        Assert.Equal(HttpStatusCode.BadRequest, expired.StatusCode);

        using var requestedAgain = await client.PostAsJsonAsync("/api/security/admin-mfa/bootstrap/request", new
        { email = factory.User.Email, password = "Initial-Password-123!" });
        Assert.Equal(HttpStatusCode.Accepted, requestedAgain.StatusCode);
        var token = factory.Email.LastToken();
        using var provisioned = await client.PostAsJsonAsync(
            "/api/security/admin-mfa/provision", new { token });
        Assert.True(provisioned.StatusCode == HttpStatusCode.OK, await provisioned.Content.ReadAsStringAsync());
        using var payload = JsonDocument.Parse(await provisioned.Content.ReadAsStringAsync());
        var secret = payload.RootElement.GetProperty("secret").GetString()!;

        using var repeatedProvision = await client.PostAsJsonAsync(
            "/api/security/admin-mfa/provision", new { token });
        Assert.Equal(HttpStatusCode.BadRequest, repeatedProvision.StatusCode);

        using var verified = await client.PostAsJsonAsync(
            "/api/security/admin-mfa/verify", new { token, code = Totp(secret) });
        Assert.Equal(HttpStatusCode.NoContent, verified.StatusCode);
        Assert.True(factory.ReadUser().MfaEnabled);
        using var replay = await client.PostAsJsonAsync(
            "/api/security/admin-mfa/verify", new { token, code = Totp(secret) });
        Assert.Equal(HttpStatusCode.BadRequest, replay.StatusCode);

        using var missingMfa = await client.PostAsJsonAsync("/api/auth/login", new
        { email = factory.User.Email, password = "Initial-Password-123!", deviceId = "admin" });
        Assert.Equal(HttpStatusCode.Unauthorized, missingMfa.StatusCode);
        using var withMfa = await client.PostAsJsonAsync("/api/auth/login", new
        { email = factory.User.Email, password = "Initial-Password-123!", deviceId = "admin", otpCode = Totp(secret) });
        Assert.Equal(HttpStatusCode.OK, withMfa.StatusCode);
    }

    [Fact]
    public async Task Concurrent_admin_provisioning_keeps_only_the_successful_qr_and_verification_consumes_once()
    {
        using var factory = new AccountApiFactory(admin: true);
        factory.VerifySeedUser();
        using var firstClient = factory.CreateClient();
        using var secondClient = factory.CreateClient();
        const string provision = "/api/security/admin-mfa/provision";
        const string verify = "/api/security/admin-mfa/verify";
        using var requested = await firstClient.PostAsJsonAsync("/api/security/admin-mfa/bootstrap/request",
            new { email = factory.User.Email, password = "Initial-Password-123!" });
        Assert.Equal(HttpStatusCode.Accepted, requested.StatusCode);
        var token = factory.Email.LastToken();

        var provisioning = await Task.WhenAll(firstClient.PostAsJsonAsync(provision, new { token }),
            secondClient.PostAsJsonAsync(provision, new { token }));
        using var provisioned = Assert.Single(provisioning, response => response.StatusCode == HttpStatusCode.OK);
        using var rejected = Assert.Single(provisioning, response => response.StatusCode == HttpStatusCode.BadRequest);
        using var payload = JsonDocument.Parse(await provisioned.Content.ReadAsStringAsync());
        var reference = payload.RootElement.GetProperty("setupReference").GetString();
        var uri = new Uri(payload.RootElement.GetProperty("uri").GetString()!);
        Assert.EndsWith($" [{reference}]", Uri.UnescapeDataString(uri.AbsolutePath));
        var code = Totp(payload.RootElement.GetProperty("secret").GetString()!);

        var verification = await Task.WhenAll(firstClient.PostAsJsonAsync(verify, new { token, code }),
            secondClient.PostAsJsonAsync(verify, new { token, code }));
        using var activated = Assert.Single(verification, response => response.StatusCode == HttpStatusCode.NoContent);
        using var replay = Assert.Single(verification, response => response.StatusCode == HttpStatusCode.BadRequest);
        Assert.True(factory.ReadUser().MfaEnabled);
    }

    [Fact]
    public async Task Admin_bootstrap_returns_the_same_accepted_response_after_smtp_rejection_and_retires_the_credential()
    {
        using var factory = new AccountApiFactory(admin: true);
        factory.VerifySeedUser();
        using var client = factory.CreateClient();
        const string route = "/api/security/admin-mfa/bootstrap/request";
        factory.Email.NextFailure = new EmailDeliveryException("SMTP_550", isTransient: false);

        using var failed = await client.PostAsJsonAsync(route,
            new { email = factory.User.Email, password = "Initial-Password-123!" });
        using var unknown = await client.PostAsJsonAsync(route,
            new { email = "unknown@example.test", password = "Initial-Password-123!" });
        Assert.Equal(HttpStatusCode.Accepted, failed.StatusCode);
        Assert.Equal(unknown.StatusCode, failed.StatusCode);
        Assert.Equal(await unknown.Content.ReadAsStringAsync(), await failed.Content.ReadAsStringAsync());
        Assert.Equal(0, factory.Email.Count);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ReqvioraDbContext>();
            var credential = await db.AccountActionTokens.SingleAsync(x => x.Purpose == AccountActionPurpose.AdminMfaEnrollment);
            Assert.NotNull(credential.ConsumedAt);
            Assert.Null(credential.TargetValue);
        }

        using var retry = await client.PostAsJsonAsync(route,
            new { email = factory.User.Email, password = "Initial-Password-123!" });
        Assert.Equal(HttpStatusCode.Accepted, retry.StatusCode);
        Assert.Equal(1, factory.Email.Count);
    }

    [Fact]
    public async Task Admin_enrollment_rejects_unauthorized_accounts_and_supervised_recovery_revokes_sessions()
    {
        using (var nonAdminFactory = new AccountApiFactory())
        {
            nonAdminFactory.VerifySeedUser();
            using var nonAdminClient = nonAdminFactory.CreateClient();
            using var hidden = await nonAdminClient.PostAsJsonAsync("/api/security/admin-mfa/bootstrap/request", new
            { email = nonAdminFactory.User.Email, password = "Initial-Password-123!" });
            Assert.Equal(HttpStatusCode.Accepted, hidden.StatusCode);
            Assert.Equal(0, nonAdminFactory.Email.Count);
            using var invalid = await nonAdminClient.PostAsJsonAsync(
                "/api/security/admin-mfa/provision", new { token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)) });
            Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
            using var authenticated = nonAdminFactory.AuthenticatedClient();
            using var forbiddenRecovery = await authenticated.PostAsJsonAsync(
                "/api/security/admin-mfa/recovery/request", new { adminEmail = nonAdminFactory.User.Email });
            Assert.Equal(HttpStatusCode.Forbidden, forbiddenRecovery.StatusCode);
            Assert.Equal("application/problem+json", forbiddenRecovery.Content.Headers.ContentType?.MediaType);
            Assert.True(forbiddenRecovery.Headers.Contains("X-Correlation-ID"));
        }

        using var factory = new AccountApiFactory(admin: true);
        factory.EnableSeedMfa();
        var targetBeforeRecovery = factory.ReadUser();
        using var targetSession = factory.AuthenticatedClient(targetBeforeRecovery);
        var supervisor = factory.AddSupervisor();
        using var supervisorClient = factory.AuthenticatedClient(supervisor);

        using var requested = await supervisorClient.PostAsJsonAsync(
            "/api/security/admin-mfa/recovery/request", new { adminEmail = factory.User.Email });
        Assert.Equal(HttpStatusCode.Accepted, requested.StatusCode);
        var token = factory.Email.LastToken();
        using var provisioned = await supervisorClient.PostAsJsonAsync(
            "/api/security/admin-mfa/provision", new { token });
        Assert.True(provisioned.StatusCode == HttpStatusCode.OK, await provisioned.Content.ReadAsStringAsync());
        using var payload = JsonDocument.Parse(await provisioned.Content.ReadAsStringAsync());
        var secret = payload.RootElement.GetProperty("secret").GetString()!;

        using var revokedAccess = await targetSession.GetAsync("/api/users/me");
        Assert.Equal(HttpStatusCode.Unauthorized, revokedAccess.StatusCode);
        Assert.NotNull(factory.ReadSecurityState().RefreshToken.RevokedAt);
        Assert.False(factory.ReadUser().MfaEnabled);

        using var verified = await supervisorClient.PostAsJsonAsync(
            "/api/security/admin-mfa/verify", new { token, code = Totp(secret) });
        Assert.Equal(HttpStatusCode.NoContent, verified.StatusCode);
        Assert.True(factory.ReadUser().MfaEnabled);
        using var replay = await supervisorClient.PostAsJsonAsync(
            "/api/security/admin-mfa/verify", new { token, code = Totp(secret) });
        Assert.Equal(HttpStatusCode.BadRequest, replay.StatusCode);
    }

    [Fact]
    public async Task Expired_provisioned_admin_recovery_can_only_be_restarted_by_a_supervisor()
    {
        using var factory = new AccountApiFactory(admin: true);
        factory.EnableSeedMfa();
        using var supervisor = factory.AuthenticatedClient(factory.AddSupervisor());
        using var anonymous = factory.CreateClient();
        const string recovery = "/api/security/admin-mfa/recovery/request";
        const string provision = "/api/security/admin-mfa/provision";
        const string verify = "/api/security/admin-mfa/verify";

        using var request = await supervisor.PostAsJsonAsync(recovery, new { adminEmail = factory.User.Email });
        Assert.Equal(HttpStatusCode.Accepted, request.StatusCode);
        var expiredToken = factory.Email.LastToken();
        using var first = await anonymous.PostAsJsonAsync(provision, new { token = expiredToken });
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        factory.ExpireAccountTokens();

        using var bootstrap = await anonymous.PostAsJsonAsync("/api/security/admin-mfa/bootstrap/request",
            new { email = factory.User.Email, password = "Initial-Password-123!" });
        Assert.Equal(HttpStatusCode.Accepted, bootstrap.StatusCode);
        Assert.Equal(1, factory.Email.Count);
        using var direct = factory.AuthenticatedClient(factory.ReadUser());
        using var genericProvision = await direct.PostAsync("/api/security/mfa/provision", null);
        using var genericVerify = await direct.PostAsJsonAsync("/api/security/mfa/verify", new { code = "123456" });
        Assert.Equal(HttpStatusCode.Forbidden, genericProvision.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, genericVerify.StatusCode);

        using var restart = await supervisor.PostAsJsonAsync(recovery, new { adminEmail = factory.User.Email });
        Assert.Equal(HttpStatusCode.Accepted, restart.StatusCode);
        Assert.Equal(2, factory.Email.Count);
        var token = factory.Email.LastToken();
        using var second = await anonymous.PostAsJsonAsync(provision, new { token });
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        using var payload = JsonDocument.Parse(await second.Content.ReadAsStringAsync());
        var code = Totp(payload.RootElement.GetProperty("secret").GetString()!);
        using var obsolete = await anonymous.PostAsJsonAsync(verify, new { token = expiredToken, code });
        Assert.Equal(HttpStatusCode.BadRequest, obsolete.StatusCode);
        using var activation = await anonymous.PostAsJsonAsync(verify, new { token, code });
        Assert.Equal(HttpStatusCode.NoContent, activation.StatusCode);
        Assert.True(factory.ReadUser().MfaEnabled);
    }

    [Fact]
    public async Task Verification_resend_is_anonymous_and_does_not_reveal_account_existence()
    {
        using var factory = new AccountApiFactory();
        using var client = factory.CreateClient();
        using var unknown = await client.PostAsJsonAsync("/api/account-security/email-verification/resend", new { email = "missing@example.test" });
        using var known = await client.PostAsJsonAsync("/api/account-security/email-verification/resend", new { email = factory.User.Email });
        Assert.Equal(HttpStatusCode.Accepted, unknown.StatusCode);
        Assert.Equal(HttpStatusCode.Accepted, known.StatusCode);
        using var confirmed = await client.PostAsJsonAsync("/api/account-security/email-verification/confirm", new { token = factory.Email.LastToken() });
        Assert.Equal(HttpStatusCode.NoContent, confirmed.StatusCode);
    }

    [Fact]
    public async Task Email_verification_token_is_single_use()
    {
        using var factory = new AccountApiFactory();
        using var client = factory.AuthenticatedClient();

        using var requested = await client.PostAsync("/api/account-security/email-verification/request", null);
        Assert.Equal(HttpStatusCode.Accepted, requested.StatusCode);
        var token = factory.Email.LastToken();

        using var confirmed = await client.PostAsJsonAsync(
            "/api/account-security/email-verification/confirm",
            new { token });
        Assert.True(
            confirmed.StatusCode == HttpStatusCode.NoContent,
            await confirmed.Content.ReadAsStringAsync());

        using var replayed = await client.PostAsJsonAsync(
            "/api/account-security/email-verification/confirm",
            new { token });
        Assert.Equal(HttpStatusCode.BadRequest, replayed.StatusCode);
        Assert.True(factory.ReadUser().EmailVerified);
    }

    [Fact]
    public async Task Password_reset_does_not_enumerate_accounts_and_revokes_sessions()
    {
        using var factory = new AccountApiFactory();
        using var client = factory.CreateClient();

        using var unknown = await client.PostAsJsonAsync(
            "/api/account-security/password/forgot",
            new { email = "missing@example.test" });
        using var known = await client.PostAsJsonAsync(
            "/api/account-security/password/forgot",
            new { email = factory.User.Email });
        Assert.Equal(HttpStatusCode.Accepted, unknown.StatusCode);
        Assert.Equal(HttpStatusCode.Accepted, known.StatusCode);

        var token = factory.Email.LastToken();
        using var reset = await client.PostAsJsonAsync(
            "/api/account-security/password/reset",
            new { token, newPassword = "Updated-Password-123!" });
        Assert.True(
            reset.StatusCode == HttpStatusCode.NoContent,
            await reset.Content.ReadAsStringAsync());

        using var replayed = await client.PostAsJsonAsync(
            "/api/account-security/password/reset",
            new { token, newPassword = "Another-Password-123!" });
        Assert.Equal(HttpStatusCode.BadRequest, replayed.StatusCode);

        var state = factory.ReadSecurityState();
        Assert.Equal(
            PasswordVerificationResult.Success,
            new PasswordHasher<User>().VerifyHashedPassword(state.User, state.User.PasswordHash, "Updated-Password-123!"));
        Assert.NotNull(state.RefreshToken.RevokedAt);
    }

    [Fact]
    public async Task Authenticated_password_change_rehashes_and_revokes_access_and_refresh_sessions()
    {
        using var factory = new AccountApiFactory();
        using var client = factory.AuthenticatedClient();

        using var changed = await client.PostAsJsonAsync(
            "/api/account-security/password/change",
            new { currentPassword = "Initial-Password-123!", newPassword = "Changed-Password-456!" });
        Assert.True(changed.StatusCode == HttpStatusCode.NoContent, await changed.Content.ReadAsStringAsync());

        var state = factory.ReadSecurityState();
        Assert.Equal(
            PasswordVerificationResult.Success,
            new PasswordHasher<User>().VerifyHashedPassword(
                state.User, state.User.PasswordHash, "Changed-Password-456!"));
        Assert.NotNull(state.RefreshToken.RevokedAt);

        using var oldSession = await client.GetAsync("/api/users/me");
        Assert.Equal(HttpStatusCode.Unauthorized, oldSession.StatusCode);
        Assert.Contains(factory.ReadAuditEvents(), audit =>
            audit.Path == "/api/account-security/password/change" &&
            audit.StatusCode == StatusCodes.Status204NoContent &&
            audit.UserId == factory.User.Id);
    }

    [Fact]
    public async Task Password_change_rejects_unauthorized_wrong_current_and_invalid_new_password()
    {
        using var factory = new AccountApiFactory();
        using var anonymous = factory.CreateClient();
        using var unauthorized = await anonymous.PostAsJsonAsync(
            "/api/account-security/password/change",
            new { currentPassword = "Initial-Password-123!", newPassword = "Changed-Password-456!" });
        Assert.Equal(HttpStatusCode.Unauthorized, unauthorized.StatusCode);

        using var client = factory.AuthenticatedClient();
        using var wrongCurrent = await client.PostAsJsonAsync(
            "/api/account-security/password/change",
            new { currentPassword = "Wrong-Password-123!", newPassword = "Changed-Password-456!" });
        Assert.Equal(HttpStatusCode.BadRequest, wrongCurrent.StatusCode);

        using var invalidNew = await client.PostAsJsonAsync(
            "/api/account-security/password/change",
            new { currentPassword = "Initial-Password-123!", newPassword = "short" });
        Assert.Equal(HttpStatusCode.BadRequest, invalidNew.StatusCode);

        var state = factory.ReadSecurityState();
        Assert.Equal(
            PasswordVerificationResult.Success,
            new PasswordHasher<User>().VerifyHashedPassword(
                state.User, state.User.PasswordHash, "Initial-Password-123!"));
        Assert.Null(state.RefreshToken.RevokedAt);
    }

    [Fact]
    public async Task Email_change_confirms_new_address_and_revokes_sessions()
    {
        using var factory = new AccountApiFactory();
        using var client = factory.AuthenticatedClient();

        using var requested = await client.PostAsJsonAsync(
            "/api/account-security/email-change/request",
            new { newEmail = "updated@example.test" });
        Assert.Equal(HttpStatusCode.Accepted, requested.StatusCode);
        var token = factory.Email.LastToken();

        using var confirmed = await client.PostAsJsonAsync(
            "/api/account-security/email-change/confirm",
            new { token });
        Assert.True(
            confirmed.StatusCode == HttpStatusCode.NoContent,
            await confirmed.Content.ReadAsStringAsync());

        var state = factory.ReadSecurityState();
        Assert.Equal("updated@example.test", state.User.Email);
        Assert.Equal("UPDATED@EXAMPLE.TEST", state.User.NormalizedEmail);
        Assert.True(state.User.EmailVerified);
        Assert.NotNull(state.RefreshToken.RevokedAt);
    }

    [Fact]
    public async Task Expired_account_token_is_rejected()
    {
        using var factory = new AccountApiFactory();
        using var client = factory.AuthenticatedClient();
        using var requested = await client.PostAsync("/api/account-security/email-verification/request", null);
        Assert.Equal(HttpStatusCode.Accepted, requested.StatusCode);
        var token = factory.Email.LastToken();
        factory.ExpireAccountTokens();

        using var confirmed = await client.PostAsJsonAsync(
            "/api/account-security/email-verification/confirm",
            new { token });
        Assert.Equal(HttpStatusCode.BadRequest, confirmed.StatusCode);
    }

    [Fact]
    public async Task Authentication_endpoints_are_rate_limited()
    {
        using var factory = new AccountApiFactory();
        using var client = factory.CreateClient();
        HttpResponseMessage? response = null;
        for (var attempt = 0; attempt < 11; attempt++)
        {
            response?.Dispose();
            response = await client.PostAsJsonAsync(
                "/api/account-security/password/forgot",
                new { email = "missing@example.test" });
        }

        using (response)
            Assert.Equal(HttpStatusCode.TooManyRequests, response!.StatusCode);
    }

    [Fact]
    public async Task User_can_revoke_one_owned_session_without_revoking_another()
    {
        using var factory = new AccountApiFactory();
        factory.VerifySeedUser();
        var secondSession = factory.AddSession(factory.User);
        using var first = factory.AuthenticatedSessionClient(factory.User, factory.RefreshToken.Id);
        using var second = factory.AuthenticatedSessionClient(factory.User, secondSession.Id);

        var sessionsText = await first.GetStringAsync("/api/account-security/sessions");
        Assert.Contains(factory.RefreshToken.Id.ToString(), sessionsText, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(secondSession.Id.ToString(), sessionsText, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("tokenHash", sessionsText, StringComparison.OrdinalIgnoreCase);

        using var revoke = await first.DeleteAsync($"/api/account-security/sessions/{secondSession.Id}");
        Assert.Equal(HttpStatusCode.NoContent, revoke.StatusCode);
        using var revoked = await second.GetAsync("/api/users/me");
        Assert.Equal(HttpStatusCode.Unauthorized, revoked.StatusCode);
        using var stillActive = await first.GetAsync("/api/users/me");
        Assert.Equal(HttpStatusCode.OK, stillActive.StatusCode);
    }

    [Fact]
    public async Task Admin_dashboard_users_projects_and_audits_are_role_protected_and_paginated()
    {
        using var adminFactory = new AccountApiFactory(admin: true);
        adminFactory.VerifySeedUser();
        adminFactory.EnableSeedMfa();
        adminFactory.SeedAdminData();
        using var anonymous = adminFactory.CreateClient();
        using var unauthorized = await anonymous.GetAsync("/api/admin/dashboard");
        Assert.Equal(HttpStatusCode.Unauthorized, unauthorized.StatusCode);

        using var nonAdminFactory = new AccountApiFactory();
        nonAdminFactory.VerifySeedUser();
        using var nonAdmin = nonAdminFactory.AuthenticatedClient();
        using var forbidden = await nonAdmin.GetAsync("/api/admin/dashboard");
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);

        using var noMfaFactory = new AccountApiFactory(admin: true);
        noMfaFactory.VerifySeedUser();
        using var noMfaAdmin = noMfaFactory.AuthenticatedClient();
        using var mfaForbidden = await noMfaAdmin.GetAsync("/api/admin/dashboard");
        Assert.Equal(HttpStatusCode.Forbidden, mfaForbidden.StatusCode);

        using var admin = adminFactory.AuthenticatedClient();
        using var dashboard = await admin.GetAsync("/api/admin/dashboard");
        Assert.True(dashboard.StatusCode == HttpStatusCode.OK, await dashboard.Content.ReadAsStringAsync());
        using var users = await admin.GetAsync("/api/admin/users?page=1&pageSize=10&status=enabled");
        Assert.Equal(HttpStatusCode.OK, users.StatusCode);
        Assert.Contains("account@example.test", await users.Content.ReadAsStringAsync());
        using var projects = await admin.GetAsync("/api/admin/projects?page=1&pageSize=10");
        Assert.True(projects.StatusCode == HttpStatusCode.OK, await projects.Content.ReadAsStringAsync());
        var projectDirectory = await projects.Content.ReadAsStringAsync();
        Assert.Contains("Admin project", projectDirectory);
        Assert.DoesNotContain("Visible to administrators", projectDirectory, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("ownerEmail", projectDirectory, StringComparison.OrdinalIgnoreCase);
        using var audits = await admin.GetAsync("/api/admin/audit-events?page=1&pageSize=10");
        Assert.True(audits.StatusCode == HttpStatusCode.OK, await audits.Content.ReadAsStringAsync());
        using var invalidPage = await admin.GetAsync("/api/admin/users?pageSize=101");
        Assert.Equal(HttpStatusCode.BadRequest, invalidPage.StatusCode);
    }

    [Fact]
    public async Task Admin_disable_revokes_sessions_blocks_login_and_prevents_self_disable()
    {
        using var factory = new AccountApiFactory(admin: true);
        factory.VerifySeedUser();
        factory.EnableSeedMfa();
        var target = factory.AddRegularUserWithRefresh();
        using var targetClient = factory.AuthenticatedClient(target.User);
        using var admin = factory.AuthenticatedClient();

        using var disabled = await admin.PutAsJsonAsync($"/api/admin/users/{target.User.Id}/status",
            new { disabled = true, reason = "Security investigation" });

        Assert.Equal(HttpStatusCode.OK, disabled.StatusCode);
        var state = factory.ReadUserAndToken(target.User.Id);
        Assert.True(state.User.IsDisabled);
        Assert.Equal("Security investigation", state.User.DisabledReason);
        Assert.NotNull(state.RefreshToken.RevokedAt);
        using var revokedAccess = await targetClient.GetAsync("/api/users/me");
        Assert.Equal(HttpStatusCode.Unauthorized, revokedAccess.StatusCode);
        using var login = await factory.CreateClient().PostAsJsonAsync("/api/auth/login", new
        {
            email = target.User.Email,
            password = "Regular-Password-123!"
        });
        Assert.Equal(HttpStatusCode.Unauthorized, login.StatusCode);
        using var selfDisable = await admin.PutAsJsonAsync($"/api/admin/users/{factory.User.Id}/status",
            new { disabled = true, reason = "Mistake" });
        Assert.Equal(HttpStatusCode.BadRequest, selfDisable.StatusCode);
    }

    [Fact]
    public async Task Profile_display_name_update_accepts_the_frontend_contract()
    {
        using var factory = new AccountApiFactory();
        factory.VerifySeedUser();
        using var client = factory.AuthenticatedClient();

        using var response = await client.PatchAsJsonAsync("/api/users/me/profile", new
        {
            displayName = "CI Updated Profile"
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var profile = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("CI Updated Profile", profile.RootElement.GetProperty("displayName").GetString());
        Assert.Equal("CI Updated Profile", factory.ReadUser().DisplayName);
    }

    [Fact]
    public async Task Profile_image_lifecycle_is_private_and_preserves_profile_contract()
    {
        using var factory = new AccountApiFactory();
        factory.VerifySeedUser();
        using var client = factory.AuthenticatedClient();
        using var other = factory.AuthenticatedClient(factory.AddRegularUserWithRefresh().User);
        using var anonymous = factory.CreateClient();
        const string route = "/api/users/me/profile-image";
        var png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+aWZkAAAAASUVORK5CYII=");
        MultipartFormDataContent Form(byte[] bytes, string type = "image/png")
        {
            var form = new MultipartFormDataContent();
            var part = new ByteArrayContent(bytes);
            part.Headers.ContentType = new MediaTypeHeaderValue(type);
            form.Add(part, "file", "untrusted.png");
            return form;
        }

        using var anonymousGet = await anonymous.GetAsync(route);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymousGet.StatusCode);
        using var anonymousForm = Form(png);
        using var anonymousPost = await anonymous.PostAsync(route, anonymousForm);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymousPost.StatusCode);
        using var anonymousDelete = await anonymous.DeleteAsync(route);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymousDelete.StatusCode);

        using var badForm = Form(new byte[32]);
        using var bad = await client.PostAsync(route, badForm);
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        using var mismatchForm = Form(png, "image/jpeg");
        using var mismatch = await client.PostAsync(route, mismatchForm);
        Assert.Equal(HttpStatusCode.BadRequest, mismatch.StatusCode);
        using var largeForm = Form(new byte[2 * 1024 * 1024 + 1]);
        using var large = await client.PostAsync(route, largeForm);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, large.StatusCode);
        Assert.Empty(factory.ProfileStorage.Objects);

        using var form = Form(png);
        using var uploaded = await client.PostAsync(route, form);
        Assert.True(uploaded.IsSuccessStatusCode, await uploaded.Content.ReadAsStringAsync());
        var first = factory.ReadUser().ProfileImageStoragePath;
        Assert.NotNull(first);
        using var profile = JsonDocument.Parse(await uploaded.Content.ReadAsStringAsync());
        Assert.Equal(factory.User.Id, profile.RootElement.GetProperty("userId").GetGuid());
        Assert.True(Uri.TryCreate(profile.RootElement.GetProperty("avatarUrl").GetString(), UriKind.Absolute, out _));
        using var image = await client.GetAsync(route);
        Assert.Equal(HttpStatusCode.OK, image.StatusCode);
        Assert.Equal("image/png", image.Content.Headers.ContentType?.MediaType);
        Assert.Equal(png, await image.Content.ReadAsByteArrayAsync());

        using var otherGet = await other.GetAsync(route);
        Assert.Equal(HttpStatusCode.NotFound, otherGet.StatusCode);
        using var otherDelete = await other.DeleteAsync(route);
        Assert.Equal(HttpStatusCode.NoContent, otherDelete.StatusCode);
        Assert.Equal(first, factory.ReadUser().ProfileImageStoragePath);

        using var replacement = Form(png);
        using var replaced = await client.PostAsync(route, replacement);
        Assert.Equal(HttpStatusCode.OK, replaced.StatusCode);
        Assert.NotEqual(first, factory.ReadUser().ProfileImageStoragePath);
        Assert.False(factory.ProfileStorage.Objects.ContainsKey(first!));
        Assert.Single(factory.ProfileStorage.Objects);

        using var deleted = await client.DeleteAsync(route);
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        Assert.Null(factory.ReadUser().ProfileImageStoragePath);
        Assert.Empty(factory.ProfileStorage.Objects);
        using var missing = await client.GetAsync(route);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    [Fact]
    public async Task Database_role_administrator_can_pass_the_same_admin_guard_as_allowlisted_admin()
    {
        using var factory = new AccountApiFactory();
        factory.EnableSeedMfa();
        string key;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ReqvioraDbContext>();
            var role = new Role { Name = "Administrator" };
            db.Roles.Add(role);
            var user = db.Users.Single(candidate => candidate.Id == factory.User.Id);
            user.RoleId = role.Id;
            // Known public test-vector key, confined to this disposable database.
            key = LoginSecurityService.EncodeBase32(System.Text.Encoding.ASCII.GetBytes("12345678901234567890"));
            user.MfaSecretProtected = scope.ServiceProvider.GetRequiredService<IDataProtectionProvider>()
                .CreateProtector("Reqviora.MfaSecret.v1")
                .Protect(Convert.ToBase64String(System.Text.Encoding.ASCII.GetBytes("12345678901234567890")));
            db.SaveChanges();
        }
        using var client = factory.AuthenticatedClient(factory.ReadUser());
        using var response = await client.PostAsJsonAsync("/api/admin/overview", new { code = Totp(key) });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Admin_enrollment_replacement_invalidates_old_QR_and_credential()
    {
        using var factory = new AccountApiFactory(admin: true);
        factory.VerifySeedUser();
        using var client = factory.CreateClient();
        async Task<(string Token, string Secret)> Provision()
        {
            using var requested = await client.PostAsJsonAsync("/api/security/admin-mfa/bootstrap/request", new
            { email = factory.User.Email, password = "Initial-Password-123!" });
            Assert.Equal(HttpStatusCode.Accepted, requested.StatusCode);
            var token = factory.Email.LastToken();
            using var result = await client.PostAsJsonAsync("/api/security/admin-mfa/provision", new { token });
            Assert.Equal(HttpStatusCode.OK, result.StatusCode);
            Assert.Contains("no-store", result.Headers.CacheControl!.ToString());
            using var payload = JsonDocument.Parse(await result.Content.ReadAsStringAsync());
            return (token, payload.RootElement.GetProperty("secret").GetString()!);
        }
        var old = await Provision();
        var current = await Provision();
        using var oldVerification = await client.PostAsJsonAsync("/api/security/admin-mfa/verify",
            new { token = old.Token, code = Totp(old.Secret) });
        Assert.Equal(HttpStatusCode.BadRequest, oldVerification.StatusCode);
        using var oldProvision = await client.PostAsJsonAsync("/api/security/admin-mfa/provision", new { token = old.Token });
        Assert.Equal(HttpStatusCode.BadRequest, oldProvision.StatusCode);
        Assert.False(factory.ReadUser().MfaEnabled);
        using var success = await client.PostAsJsonAsync("/api/security/admin-mfa/verify",
            new { token = current.Token, code = Totp(current.Secret) });
        Assert.Equal(HttpStatusCode.NoContent, success.StatusCode);
        Assert.True(factory.ReadUser().MfaEnabled);
    }

    [Fact]
    public async Task Enrollment_credential_cannot_activate_a_secret_replaced_outside_its_provision()
    {
        using var factory = new AccountApiFactory(admin: true);
        factory.VerifySeedUser();
        using var client = factory.CreateClient();
        using var requested = await client.PostAsJsonAsync("/api/security/admin-mfa/bootstrap/request", new
        { email = factory.User.Email, password = "Initial-Password-123!" });
        var token = factory.Email.LastToken();
        using var provision = await client.PostAsJsonAsync("/api/security/admin-mfa/provision", new { token });
        Assert.Equal(HttpStatusCode.OK, provision.StatusCode);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ReqvioraDbContext>();
            db.Users.Single(candidate => candidate.Id == factory.User.Id).MfaSecretProtected =
                scope.ServiceProvider.GetRequiredService<IDataProtectionProvider>().CreateProtector("Reqviora.MfaSecret.v1")
                    .Protect(Convert.ToBase64String(System.Text.Encoding.ASCII.GetBytes("12345678901234567890")));
            await db.SaveChangesAsync();
        }
        var fixtureKey = LoginSecurityService.EncodeBase32(System.Text.Encoding.ASCII.GetBytes("12345678901234567890"));
        using var response = await client.PostAsJsonAsync("/api/security/admin-mfa/verify",
            new { token, code = Totp(fixtureKey) });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.False(factory.ReadUser().MfaEnabled);
    }

    [Fact]
    public async Task Admin_enrollment_has_shared_five_attempt_budget_and_requires_fresh_credential()
    {
        using var factory = new AccountApiFactory(admin: true);
        factory.VerifySeedUser();
        using var client = factory.CreateClient();
        using var requested = await client.PostAsJsonAsync("/api/security/admin-mfa/bootstrap/request", new
        { email = factory.User.Email, password = "Initial-Password-123!" });
        var token = factory.Email.LastToken();
        using var provision = await client.PostAsJsonAsync("/api/security/admin-mfa/provision", new { token });
        using var payload = JsonDocument.Parse(await provision.Content.ReadAsStringAsync());
        var secret = payload.RootElement.GetProperty("secret").GetString()!;
        var nearby = Enumerable.Range(-3, 7).Select(drift => Totp(secret, drift)).ToHashSet();
        var incorrect = Enumerable.Range(0, 10).Select(value => value.ToString("D6"))
            .First(value => !nearby.Contains(value));
        for (var i = 0; i < 5; i++)
        {
            using var failure = await client.PostAsJsonAsync("/api/security/admin-mfa/verify", new { token, code = incorrect });
            Assert.Equal(HttpStatusCode.BadRequest, failure.StatusCode);
        }
        using var locked = await client.PostAsJsonAsync("/api/security/admin-mfa/verify", new { token, code = Totp(secret) });
        Assert.Equal(HttpStatusCode.BadRequest, locked.StatusCode);
        Assert.False(factory.ReadUser().MfaEnabled);
    }

    private sealed class ProfileTestStorage : IFileStorageService
    {
        public Dictionary<string, byte[]> Objects { get; } = new();
        public async Task<string> SaveAsync(Stream content, string fileName, CancellationToken cancellationToken = default)
        {
            using var buffer = new MemoryStream();
            await content.CopyToAsync(buffer, cancellationToken);
            var key = Guid.NewGuid().ToString("N") + Path.GetExtension(fileName);
            Objects.Add(key, buffer.ToArray());
            return key;
        }
        public Task<Stream> OpenReadAsync(string storagePath, CancellationToken cancellationToken = default) =>
            Task.FromResult<Stream>(new MemoryStream(Objects[storagePath]));
        public Task DeleteAsync(string storagePath, CancellationToken cancellationToken = default)
        {
            Objects.Remove(storagePath);
            return Task.CompletedTask;
        }
        public Task<Uri?> CreateSignedReadUrlAsync(string storagePath, TimeSpan lifetime, CancellationToken cancellationToken = default) =>
            Task.FromResult<Uri?>(null);
    }

    private sealed class AccountApiFactory : WebApplicationFactory<Program>
    {
        // Keep the database alive while giving each HTTP request its own connection.
        private readonly SqliteConnection _connection = new(
            $"Data Source=reqviora-account-{Guid.NewGuid():N};Mode=Memory;Cache=Shared;Pooling=False");
        private readonly bool _admin;
        private readonly bool _failVerificationTokenSave;
        private readonly BillingOptions? _billing;

        public User User { get; } = new()
        {
            Email = "account@example.test",
            NormalizedEmail = "ACCOUNT@EXAMPLE.TEST",
            DisplayName = "Account Test",
            EmailVerified = false
        };

        public CapturingEmailService Email { get; } = new();
        public ProfileTestStorage ProfileStorage { get; } = new();
        public RefreshToken RefreshToken { get; }

        public AccountApiFactory(
            bool admin = false, bool failVerificationTokenSave = false, BillingOptions? billing = null)
        {
            _admin = admin;
            _failVerificationTokenSave = failVerificationTokenSave;
            _billing = billing;
            User.PasswordHash = new PasswordHasher<User>().HashPassword(User, "Initial-Password-123!");
            RefreshToken = new RefreshToken
            {
                UserId = User.Id,
                TokenHash = new string('a', 64),
                ExpiresAt = DateTimeOffset.UtcNow.AddDays(1)
            };

            _connection.Open();
            using var scope = Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ReqvioraDbContext>();
            db.Database.EnsureCreated();
            db.Users.Add(User);
            db.RefreshTokens.Add(RefreshToken);
            db.SaveChanges();
        }

        public HttpClient AuthenticatedClient(User? authenticatedUser = null)
        {
            var client = CreateClient();
            using var scope = Services.CreateScope();
            var tokens = scope.ServiceProvider.GetRequiredService<ITokenService>();
            client.DefaultRequestHeaders.Authorization =
                new AuthenticationHeaderValue("Bearer", tokens.CreateAccessToken(authenticatedUser ?? User).Token);
            return client;
        }

        public HttpClient AuthenticatedSessionClient(User user, Guid sessionId)
        {
            var client = CreateClient();
            using var scope = Services.CreateScope();
            var tokens = scope.ServiceProvider.GetRequiredService<ITokenService>();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
                "Bearer", tokens.CreateAccessToken(user, sessionId).Token);
            return client;
        }

        public RefreshToken AddSession(User user)
        {
            using var scope = Services.CreateScope();
            var token = new RefreshToken
            {
                UserId = user.Id,
                TokenHash = Convert.ToHexString(SHA256.HashData(Guid.NewGuid().ToByteArray())),
                ExpiresAt = DateTimeOffset.UtcNow.AddDays(1)
            };
            var db = scope.ServiceProvider.GetRequiredService<ReqvioraDbContext>();
            db.RefreshTokens.Add(token);
            db.SaveChanges();
            return token;
        }

        public User ReadUser()
        {
            using var scope = Services.CreateScope();
            return scope.ServiceProvider.GetRequiredService<ReqvioraDbContext>().Users.AsNoTracking()
                .Single(user => user.Id == User.Id);
        }

        public (User User, RefreshToken RefreshToken) ReadSecurityState()
        {
            using var scope = Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ReqvioraDbContext>();
            return (db.Users.AsNoTracking().Single(user => user.Id == User.Id),
                db.RefreshTokens.AsNoTracking().Single(token => token.UserId == User.Id));
        }

        public AuditEvent[] ReadAuditEvents()
        {
            using var scope = Services.CreateScope();
            return scope.ServiceProvider.GetRequiredService<ReqvioraDbContext>()
                .AuditEvents.AsNoTracking().ToArray();
        }

        public void VerifySeedUser()
        {
            using var scope = Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ReqvioraDbContext>();
            db.Users.Single(user => user.Id == User.Id).EmailVerified = true;
            db.SaveChanges();
        }

        public void EnableSeedMfa()
        {
            using var scope = Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ReqvioraDbContext>();
            var user = db.Users.Single(candidate => candidate.Id == User.Id);
            user.EmailVerified = true;
            user.MfaEnabled = true;
            user.MfaSecretProtected = scope.ServiceProvider.GetRequiredService<IDataProtectionProvider>()
                .CreateProtector("Reqviora.MfaSecret.v1")
                .Protect(Convert.ToBase64String(RandomNumberGenerator.GetBytes(20)));
            user.RecoveryCodeHashes = "fixture";
            db.SaveChanges();
        }

        public User AddSupervisor()
        {
            using var scope = Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ReqvioraDbContext>();
            var supervisor = new User
            {
                Email = "supervisor@example.test",
                NormalizedEmail = "SUPERVISOR@EXAMPLE.TEST",
                DisplayName = "Supervisor",
                EmailVerified = true,
                MfaEnabled = true
            };
            supervisor.PasswordHash = new PasswordHasher<User>()
                .HashPassword(supervisor, "Supervisor-Password-123!");
            supervisor.MfaSecretProtected = scope.ServiceProvider.GetRequiredService<IDataProtectionProvider>()
                .CreateProtector("Reqviora.MfaSecret.v1")
                .Protect(Convert.ToBase64String(RandomNumberGenerator.GetBytes(20)));
            supervisor.RecoveryCodeHashes = "fixture";
            db.Users.Add(supervisor);
            db.SaveChanges();
            return supervisor;
        }

        public (User User, RefreshToken RefreshToken) AddRegularUserWithRefresh()
        {
            using var scope = Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ReqvioraDbContext>();
            var user = new User
            {
                Email = "regular@example.test",
                NormalizedEmail = "REGULAR@EXAMPLE.TEST",
                DisplayName = "Regular User",
                EmailVerified = true
            };
            user.PasswordHash = new PasswordHasher<User>().HashPassword(user, "Regular-Password-123!");
            var refresh = new RefreshToken
            {
                UserId = user.Id,
                TokenHash = Convert.ToHexString(SHA256.HashData(Guid.NewGuid().ToByteArray())),
                ExpiresAt = DateTimeOffset.UtcNow.AddDays(1)
            };
            db.Users.Add(user);
            db.RefreshTokens.Add(refresh);
            db.SaveChanges();
            return (user, refresh);
        }

        public (User User, RefreshToken RefreshToken) ReadUserAndToken(Guid userId)
        {
            using var scope = Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ReqvioraDbContext>();
            return (db.Users.AsNoTracking().Single(user => user.Id == userId),
                db.RefreshTokens.AsNoTracking().Single(token => token.UserId == userId));
        }

        public void SeedAdminData()
        {
            using var scope = Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ReqvioraDbContext>();
            var workspace = new Workspace { Name = "Admin workspace", OwnerUserId = User.Id };
            db.Workspaces.Add(workspace);
            db.Projects.Add(new Project
            {
                Name = "Admin project",
                Description = "Visible to administrators",
                OwnerId = User.Id,
                WorkspaceId = workspace.Id
            });
            db.AuditEvents.Add(new AuditEvent
            {
                UserId = User.Id,
                Method = "GET",
                Path = "/seed",
                StatusCode = 200,
                IpAddress = "127.0.0.1",
                OccurredAt = DateTimeOffset.UtcNow
            });
            db.SaveChanges();
        }

        public void ExpireAccountTokens()
        {
            using var scope = Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ReqvioraDbContext>();
            foreach (var token in db.AccountActionTokens) token.ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(-1);
            db.SaveChanges();
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseSetting("ConnectionStrings:ReqvioraDatabase", "Host=localhost;Database=unused");
            builder.UseSetting("Jwt:Key", "account-test-signing-key-at-least-32-characters");
            builder.UseSetting("AI:Enabled", "false");
            builder.UseSetting("AI:Provider", "OpenAICompatible");
            builder.UseSetting("AI:GeminiApiKey", string.Empty);
            builder.UseSetting("AI:GeminiModel", string.Empty);
            builder.UseSetting("Stitch:Enabled", "false");
            builder.UseSetting("Stitch:ApiKey", string.Empty);
            builder.UseSetting("AccountLinks:BaseUrl", "https://app.example.test");
            builder.UseSetting("Cors:AllowedOrigins:0", "https://app.example.test");
            if (_admin) builder.UseSetting("Security:AdminEmails:0", User.Email);
            if (_admin) builder.UseSetting("Security:AdminEmails:1", "supervisor@example.test");
            if (_billing is not null)
            {
                builder.UseSetting("Billing:Enabled", "true");
                builder.UseSetting("Billing:PayHere:NotificationsEnabled", "false");
            }
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IHostedService>();
                services.RemoveAll<DbContextOptions<ReqvioraDbContext>>();
                services.RemoveAll<IDbContextOptionsConfiguration<ReqvioraDbContext>>();
                services.RemoveAll<ReqvioraDbContext>();
                services.RemoveAll<IEmailService>();
                services.AddDbContext<ReqvioraDbContext>(options =>
                {
                    options.UseSqlite(_connection.ConnectionString);
                    if (_failVerificationTokenSave) options.AddInterceptors(new VerificationTokenSaveFailure());
                });
                services.AddSingleton<IEmailService>(Email);
                services.RemoveAll<IFileStorageService>();
                services.AddSingleton<IFileStorageService>(ProfileStorage);
                if (_billing is not null)
                    services.AddSingleton(Microsoft.Extensions.Options.Options.Create(_billing));
            });
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing) _connection.Dispose();
        }
    }

    private sealed class VerificationTokenSaveFailure : SaveChangesInterceptor
    {
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (eventData.Context!.ChangeTracker.Entries<AccountActionToken>().Any(entry =>
                entry.State == EntityState.Added && entry.Entity.Purpose == AccountActionPurpose.EmailVerification))
                throw new DbUpdateException("Simulated isolated verification token persistence failure.");
            return base.SavingChangesAsync(eventData, result, cancellationToken);
        }
    }

    private static string Totp(string base32, int drift = 0)
    {
        const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        var buffer = 0;
        var bits = 0;
        var bytes = new List<byte>();
        foreach (var character in base32.TrimEnd('=').ToUpperInvariant())
        {
            var value = alphabet.IndexOf(character);
            if (value < 0) throw new InvalidDataException("Invalid base32 secret.");
            buffer = (buffer << 5) | value;
            bits += 5;
            if (bits < 8) continue;
            bytes.Add((byte)(buffer >> (bits - 8)));
            bits -= 8;
            buffer &= (1 << bits) - 1;
        }

        var counter = DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 30 + drift;
        Span<byte> input = stackalloc byte[8];
        System.Buffers.Binary.BinaryPrimitives.WriteInt64BigEndian(input, counter);
        using var hmac = new HMACSHA1(bytes.ToArray());
        var hash = hmac.ComputeHash(input.ToArray());
        var offset = hash[^1] & 0x0f;
        var binary = ((hash[offset] & 0x7f) << 24) | (hash[offset + 1] << 16) |
            (hash[offset + 2] << 8) | hash[offset + 3];
        return (binary % 1_000_000).ToString("D6", System.Globalization.CultureInfo.InvariantCulture);
    }

    public sealed class CapturingEmailService : IEmailService
    {
        private readonly List<string> _bodies = [];
        public EmailDeliveryException? NextFailure { get; set; }
        public Action? BeforeSend { get; set; }
        public int Count => _bodies.Count;
        public string LastBody() => _bodies[^1];

        public Task SendAsync(
            string to,
            string subject,
            string body,
            CancellationToken cancellationToken = default)
        {
            BeforeSend?.Invoke();
            cancellationToken.ThrowIfCancellationRequested();
            if (NextFailure is { } failure)
            {
                NextFailure = null;
                return Task.FromException(failure);
            }
            _bodies.Add(body);
            return Task.CompletedTask;
        }

        public string LastToken()
        {
            var query = new Uri(_bodies[^1]).Query.TrimStart('?');
            var value = query.Split('=', 2)[1];
            return Uri.UnescapeDataString(value);
        }
    }
}
