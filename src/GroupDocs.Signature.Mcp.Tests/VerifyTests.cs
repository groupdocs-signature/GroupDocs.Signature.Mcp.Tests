using System.Text.Json;
using GroupDocs.Signature.Mcp.IntegrationTests.Fixtures;
using Xunit;
using Xunit.Abstractions;

namespace GroupDocs.Signature.Mcp.IntegrationTests;

public class VerifyTests : IClassFixture<McpServerFixture>
{
    private readonly McpServerFixture _fixture;
    private readonly ITestOutputHelper _output;

    public VerifyTests(McpServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    [Fact]
    public async Task Verify_BlankPdf_ReturnsValidityJson()
    {
        var catalog = await ToolCatalog.LoadAsync(_fixture.Client);

        var response = await _fixture.Client.CallToolAsync(
            catalog.Verify.Name,
            new Dictionary<string, object?>
            {
                ["file"] = new Dictionary<string, object?> { ["filePath"] = SampleDocuments.BlankPdf },
            });

        var body = ToolResponse.Text(response);
        _output.WriteLine(body);

        Assert.False(response.IsError ?? false,
            $"Verify reported an error: {body}");

        // Since 26.12.0 verify is built on Search: found / isValid / signatures[] / certificateWarnings[].
        // succeeded and failed are gone. isValid is null, not false, when there is no digital
        // signature - nothing was cryptographically checked (Pitfall #16: raw JSON after the
        // evaluation notice, if any).
        var root = ToolResponse.Json(response);
        Assert.Equal(0, root.GetProperty("found").GetInt32());
        Assert.Equal(JsonValueKind.Null, root.GetProperty("isValid").ValueKind);
        Assert.Equal(JsonValueKind.Array, root.GetProperty("signatures").ValueKind);
        Assert.Equal(0, root.GetProperty("signatures").GetArrayLength());
        Assert.Equal(0, root.GetProperty("certificateWarnings").GetArrayLength());
        Assert.False(root.TryGetProperty("succeeded", out _), "'succeeded' was removed in 26.12.0.");
        Assert.False(root.TryGetProperty("failed", out _), "'failed' was removed in 26.12.0.");
    }

    [Theory]
    [InlineData("text")]
    [InlineData("qrcode")]
    [InlineData("barcode")]
    [InlineData("digital")]
    [InlineData("all")]
    public async Task Verify_TypeParameter_IsAcceptedAndReturnsJson(string type)
    {
        var catalog = await ToolCatalog.LoadAsync(_fixture.Client);

        var response = await _fixture.Client.CallToolAsync(
            catalog.Verify.Name,
            new Dictionary<string, object?>
            {
                ["file"] = new Dictionary<string, object?> { ["filePath"] = SampleDocuments.BlankPdf },
                ["type"] = type,
            });

        var body = ToolResponse.Text(response);
        _output.WriteLine(body);

        Assert.False(response.IsError ?? false,
            $"Verify with type '{type}' reported an error: {body}");

        var root = ToolResponse.Json(response);
        Assert.True(root.TryGetProperty("isValid", out _),
            $"Verify response for type '{type}' should include 'isValid' property.");
        Assert.True(root.TryGetProperty("found", out _),
            $"Verify response for type '{type}' should include 'found' property.");
    }

    [Fact]
    public async Task Verify_UnknownType_ReturnsDescriptiveError()
    {
        var catalog = await ToolCatalog.LoadAsync(_fixture.Client);

        var response = await _fixture.Client.CallToolAsync(
            catalog.Verify.Name,
            new Dictionary<string, object?>
            {
                ["file"] = new Dictionary<string, object?> { ["filePath"] = SampleDocuments.BlankPdf },
                ["type"] = "not-a-real-type",
            });

        var body = ToolResponse.Text(response);
        _output.WriteLine(body);

        // Pitfall #18 — descriptive prefix instead of MCP's opaque wrapper.
        Assert.Contains("Verification failed for", body, StringComparison.Ordinal);
    }
}
