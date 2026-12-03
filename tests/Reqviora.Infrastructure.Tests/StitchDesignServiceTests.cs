using System.Text.Json;
using Reqviora.Infrastructure.Services;
using Xunit;

namespace Reqviora.Infrastructure.Tests;

public sealed class StitchCandidateServiceTests
{
    [Fact]
    public void Extracts_screens_regardless_of_design_system_position()
    {
        using var reply = JsonDocument.Parse("""{"outputComponents":[{"designSystem":{}},{"design":{"screens":[{"name":"screens/123"}]}},{"text":"candidate"}]}""");
        Assert.Equal("screens/123", Assert.Single(StitchCandidateService.ExtractScreens(reply.RootElement)).GetProperty("name").GetString());
        using var empty = JsonDocument.Parse("""{"outputComponents":[{"text":"No screen"}]}""");
        Assert.Throws<InvalidDataException>(() => StitchCandidateService.ExtractScreens(empty.RootElement));
    }

}
