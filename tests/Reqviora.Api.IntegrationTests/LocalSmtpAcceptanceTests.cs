using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Reqviora.Application.Common.Interfaces;
using Reqviora.Infrastructure.Services;
using Xunit;

namespace Reqviora.Api.IntegrationTests;

public sealed class LocalSmtpAcceptanceFactAttribute : FactAttribute
{
    public LocalSmtpAcceptanceFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("REQVIORA_LOCAL_SMTP_ACCEPTANCE") != "1")
            Skip = "Requires the isolated TLS SMTP fixture.";
    }
}

public sealed partial class AccountSecurityEndpointsTests
{
    [LocalSmtpAcceptanceFact]
    public async Task Real_tls_smtp_delivers_verification_and_single_use_login_otp()
    {
        var port = int.Parse(Environment.GetEnvironmentVariable("REQVIORA_TEST_SMTP_PORT")
            ?? throw new InvalidOperationException("Isolated SMTP port required."));
        var directory = Environment.GetEnvironmentVariable("REQVIORA_TEST_SMTP_DIRECTORY")
            ?? throw new InvalidOperationException("Isolated SMTP directory required.");
        var smtp = Options.Create(new SmtpOptions
        {
            Host = "localhost", Port = port, UseSsl = true,
            FromAddress = "sender@example.test", FromName = "REQVIORA fixture",
            MaxAttempts = 1, TimeoutSeconds = 15
        });
        using var factory = new AccountApiFactory();
        using var derived = factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IEmailService>();
                services.RemoveAll<IEmailTransport>();
                services.RemoveAll<IOptions<SmtpOptions>>();
                services.AddSingleton(smtp);
                services.AddScoped<IEmailTransport, SmtpEmailTransport>();
                services.AddScoped<IEmailService, EmailService>();
            }));
        using var client = derived.CreateClient();
        var credentials = new
        {
            email = "smtp-fixture@example.test",
            password = "Initial-Password-123!",
            deviceId = "local-smtp-acceptance"
        };
        using var register = await client.PostAsJsonAsync("/api/auth/register",
            new { credentials.email, credentials.password, displayName = "SMTP fixture" });
        Assert.Equal(HttpStatusCode.Created, register.StatusCode);
        using var registered = JsonDocument.Parse(await register.Content.ReadAsStringAsync());
        Assert.True(registered.RootElement.GetProperty("verificationEmailSent").GetBoolean());
        Assert.False(registered.RootElement.TryGetProperty("accessToken", out _));

        var link = await File.ReadAllTextAsync(Path.Combine(directory, "message-1.txt"));
        var uri = new Uri(link.Trim());
        Assert.Equal("app.example.test", uri.Host);
        Assert.Equal("/verify-email", uri.AbsolutePath);
        Assert.True(uri.Query.StartsWith("?token=", StringComparison.Ordinal));
        var token = Uri.UnescapeDataString(uri.Query["?token=".Length..]);
        using var confirmation = await client.PostAsJsonAsync(
            "/api/account-security/email-verification/confirm", new { token });
        Assert.Equal(HttpStatusCode.NoContent, confirmation.StatusCode);

        using var start = await client.PostAsJsonAsync("/api/auth/login/challenge", credentials);
        Assert.Equal(HttpStatusCode.Accepted, start.StatusCode);
        using var challenge = JsonDocument.Parse(await start.Content.ReadAsStringAsync());
        Assert.Equal("email_otp_required", challenge.RootElement.GetProperty("code").GetString());
        Assert.False(challenge.RootElement.TryGetProperty("accessToken", out _));
        var challengeId = challenge.RootElement.GetProperty("challengeId").GetGuid();
        var otp = (await File.ReadAllTextAsync(Path.Combine(directory, "message-2.txt"))).Trim();
        Assert.True(otp.Length == 6 && otp.All(char.IsAsciiDigit), "Expected a six-digit delivered OTP.");
        var verification = new
        {
            credentials.email, credentials.password, credentials.deviceId,
            otpCode = otp, challengeId
        };
        using var accepted = await client.PostAsJsonAsync("/api/auth/login/challenge/verify", verification);
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        using var replay = await client.PostAsJsonAsync("/api/auth/login/challenge/verify", verification);
        Assert.Equal(HttpStatusCode.Unauthorized, replay.StatusCode);
        Assert.Equal(2, Directory.GetFiles(directory, "message-*.txt").Length);
    }
}
