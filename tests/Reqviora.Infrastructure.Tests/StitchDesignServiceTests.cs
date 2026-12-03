using System.Text.Json;
using Reqviora.Infrastructure.Services;
using Xunit;

namespace Reqviora.Infrastructure.Tests;

public sealed class StitchCandidateServiceTests
{
    [Fact]
    public void Extracts_screens_regardless_of_design_system_position()
    {
        using var reply = JsonDocument.Parse("""{"structuredContent":{"outputComponents":[{"designSystem":{}},{"design":{"screens":[{"name":"screens/123"}]}},{"text":"candidate"}]}}""");
        var output = StitchCandidateService.Unwrap(reply.RootElement);
        Assert.Equal("screens/123", Assert.Single(StitchCandidateService.ExtractScreens(output)).GetProperty("name").GetString());
        using var failed = JsonDocument.Parse("""{"isError":true,"structuredContent":{}}""");
        Assert.Throws<InvalidDataException>(() => StitchCandidateService.Unwrap(failed.RootElement));
        using var empty = JsonDocument.Parse("""{"outputComponents":[{"text":"No screen"}]}""");
        Assert.Throws<InvalidDataException>(() => StitchCandidateService.ExtractScreens(empty.RootElement));
    }

    [Fact]
    public void Legacy_adapter_preserves_screen_extraction_contract()
    {
        using var reply = JsonDocument.Parse("""{"structuredContent":{"outputComponents":[{"designSystem":{}},{"design":{"screens":[{"name":"screens/123"}]}},{"text":"candidate"}]}}""");
        var output = LegacyStitchDesignService.Unwrap(reply.RootElement);
        Assert.Equal("screens/123", Assert.Single(LegacyStitchDesignService.ExtractScreens(output)).GetProperty("name").GetString());
        using var failed = JsonDocument.Parse("""{"isError":true,"structuredContent":{}}""");
        Assert.Throws<InvalidDataException>(() => LegacyStitchDesignService.Unwrap(failed.RootElement));
        using var empty = JsonDocument.Parse("""{"outputComponents":[{"text":"No screen"}]}""");
        Assert.Throws<InvalidDataException>(() => LegacyStitchDesignService.ExtractScreens(empty.RootElement));    }
}
