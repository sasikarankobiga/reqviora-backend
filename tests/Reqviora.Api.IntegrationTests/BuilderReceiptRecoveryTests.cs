using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Reqviora.Domain.Entities;
using Reqviora.Infrastructure.Persistence;
using Xunit;

namespace Reqviora.Api.IntegrationTests;

public sealed partial class ProjectWorkflowEndpointsTests
{
    [Fact]
    public async Task Builder_receipt_recovers_a_lost_response_without_replaying_submission()
    {
        using var factory = new WorkflowApiFactory(enableAiForTest: true, aiRequestsPerMinute: 1);
        using var owner = CreateClient(factory.Owner, factory);
        using var outsider = CreateClient(factory.OtherUser, factory);
        using var anonymous = factory.CreateClient();
        await DecideExternalAiPolicyAsync(owner, true);

        const string key = "lost-response-fixture";
        using var submission = new HttpRequestMessage(HttpMethod.Post, "/api/ai/jobs/builder-assist")
        {
            Content = JsonContent.Create(new
            {
                projectId = factory.Project.Id, context = "Synthetic private context", consentGranted = true
            })
        };
        submission.Headers.Add("Idempotency-Key", key);
        using var accepted = await owner.SendAsync(submission);
        Assert.Equal(HttpStatusCode.Accepted, accepted.StatusCode);
        var original = (await accepted.Content.ReadFromJsonAsync<AiJobCreatedPayload>())!;

        var url = $"/api/ai/jobs/builder-assist/receipt?projectId={factory.Project.Id}";
        using var recovered = await Lookup(owner, url, key);
        Assert.Equal(HttpStatusCode.OK, recovered.StatusCode);
        Assert.True(recovered.Headers.CacheControl?.NoStore);
        using var payload = JsonDocument.Parse(await recovered.Content.ReadAsStringAsync());
        Assert.Equal(original.Id, payload.RootElement.GetProperty("id").GetGuid());
        Assert.Equal(original.State, payload.RootElement.GetProperty("state").GetString());
        Assert.Equal(3, payload.RootElement.EnumerateObject().Count());

        using var unauthenticated = await Lookup(anonymous, url, key);
        Assert.Equal(HttpStatusCode.Unauthorized, unauthenticated.StatusCode);
        factory.AddAcceptedMember(factory.OtherUser, "Viewer");
        using var otherAccount = await Lookup(outsider, url, key);
        Assert.Equal(HttpStatusCode.NotFound, otherAccount.StatusCode);
        using var wrongProject = await Lookup(owner,
            $"/api/ai/jobs/builder-assist/receipt?projectId={Guid.NewGuid()}", key);
        Assert.Equal(HttpStatusCode.NotFound, wrongProject.StatusCode);
        using var missing = await Lookup(owner, url, "unknown");
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        using var missingKey = await Lookup(owner, url, null);
        Assert.Equal(HttpStatusCode.BadRequest, missingKey.StatusCode);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ReqvioraDbContext>();
        Assert.Equal(1, await db.AiJobs.CountAsync());
    }

    private static async Task<HttpResponseMessage> Lookup(HttpClient client, string url, string? key)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        if (key is not null) request.Headers.Add("Idempotency-Key", key);
        return await client.SendAsync(request);
    }
}
