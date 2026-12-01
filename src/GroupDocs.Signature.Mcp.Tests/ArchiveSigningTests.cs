using System.IO.Compression;
using System.Text.Json;
using GroupDocs.Signature.Mcp.IntegrationTests.Fixtures;
using Xunit;
using Xunit.Abstractions;

namespace GroupDocs.Signature.Mcp.IntegrationTests;

/// Archives are handled end to end since 26.12.0 (SIG-MCP-12): `sign` lists every document inside the
/// archive, and the `search_*` tools and `verify` look inside it instead of past it. Before, searching a
/// signed ZIP returned nothing at all.
public class ArchiveSigningTests : IClassFixture<McpServerFixture>
{
    private const string Archive = "bundle.zip";
    private const string SignedArchive = "bundle_signed.zip";

    private readonly McpServerFixture _fixture;
    private readonly ITestOutputHelper _output;

    public ArchiveSigningTests(McpServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    /// Two documents in one ZIP: the synthetic blank PDF and, when the real samples are staged, sample.docx.
    private string[] EnsureArchive()
    {
        var members = new[] { SampleDocuments.BlankPdf, SampleDocuments.SampleDocx }
            .Where(n => File.Exists(Path.Combine(_fixture.StoragePath, n)))
            .ToArray();

        var path = Path.Combine(_fixture.StoragePath, Archive);
        if (!File.Exists(path))
        {
            using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
            foreach (var name in members)
                zip.CreateEntryFromFile(Path.Combine(_fixture.StoragePath, name), name);
        }
        return members;
    }

    private async Task<string> SignArchiveAsync(ToolCatalog catalog)
    {
        var response = await _fixture.Client.CallToolAsync(
            catalog.Sign.Name,
            new Dictionary<string, object?>
            {
                ["file"] = new Dictionary<string, object?> { ["filePath"] = Archive },
                ["type"] = "text",
                ["text"] = "APPROVED",
            });

        var body = ToolResponse.Text(response);
        _output.WriteLine(body);
        Assert.False(response.IsError ?? false, $"Signing the archive failed: {body}");
        return body;
    }

    [Fact]
    public async Task Sign_Archive_ListsEveryContainedDocument()
    {
        var members = EnsureArchive();
        var catalog = await ToolCatalog.LoadAsync(_fixture.Client);

        var body = await SignArchiveAsync(catalog);

        Assert.Contains("Archive:", body, StringComparison.Ordinal);
        Assert.Contains($"{members.Length} of {members.Length} documents inside were signed", body, StringComparison.Ordinal);
        foreach (var name in members)
            Assert.Contains($"signed: {name}", body, StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Combine(_fixture.StoragePath, SignedArchive)),
            $"Expected '{SignedArchive}' in storage. Response:\n{body}");
    }

    [Fact]
    public async Task SearchTextSignatures_SignedArchive_ReportsEachDocument()
    {
        var members = EnsureArchive();
        var catalog = await ToolCatalog.LoadAsync(_fixture.Client);
        if (!File.Exists(Path.Combine(_fixture.StoragePath, SignedArchive)))
            await SignArchiveAsync(catalog);

        var response = await _fixture.Client.CallToolAsync(
            catalog.SearchTextSignatures.Name,
            new Dictionary<string, object?>
            {
                ["file"] = new Dictionary<string, object?> { ["filePath"] = SignedArchive },
            });
        _output.WriteLine(ToolResponse.Text(response));

        var root = ToolResponse.Json(response);
        Assert.True(root.GetProperty("archive").GetBoolean(), "A ZIP response must carry archive: true.");
        var documents = root.GetProperty("documents");
        Assert.Equal(members.Length, documents.GetArrayLength());
        foreach (var document in documents.EnumerateArray())
        {
            Assert.Contains(document.GetProperty("fileName").GetString(), members);
            Assert.True(document.GetProperty("found").GetInt32() >= 1,
                $"Each signed document should report at least one text signature: {document}");
        }
    }

    [Fact]
    public async Task Verify_SignedArchive_NamesTheDocumentOfEachSignature()
    {
        var members = EnsureArchive();
        var catalog = await ToolCatalog.LoadAsync(_fixture.Client);
        if (!File.Exists(Path.Combine(_fixture.StoragePath, SignedArchive)))
            await SignArchiveAsync(catalog);

        var response = await _fixture.Client.CallToolAsync(
            catalog.Verify.Name,
            new Dictionary<string, object?>
            {
                ["file"] = new Dictionary<string, object?> { ["filePath"] = SignedArchive },
                ["type"] = "text",
            });
        _output.WriteLine(ToolResponse.Text(response));

        var root = ToolResponse.Json(response);
        Assert.True(root.GetProperty("found").GetInt32() >= members.Length);
        // No digital signature inside: nothing to check cryptographically.
        Assert.Equal(JsonValueKind.Null, root.GetProperty("isValid").ValueKind);
        foreach (var signature in root.GetProperty("signatures").EnumerateArray())
            Assert.Contains(signature.GetProperty("document").GetString(), members);
    }
}
