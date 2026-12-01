using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using GroupDocs.Signature.Mcp.IntegrationTests.Fixtures;
using Xunit;
using Xunit.Abstractions;

namespace GroupDocs.Signature.Mcp.IntegrationTests;

/// Behaviour added between 26.9.0 and 26.12.0: reason / location / contact on digital signatures and
/// their read-back (SIG-MCP-11, -13), certificate validity in sign / search / verify (SIG-MCP-2), text
/// validated before signing (SIG-MCP-3), the `font` parameter for CJK text (SIG-MCP-4) and the
/// body-text filter of `search_text_signatures` (`includeDocumentContent`, changelog 010).
public class SignOptionsTests : IClassFixture<McpServerFixture>
{
    private const string Pfx = "test-signer.pfx";
    private const string PfxPassword = "test";

    private readonly McpServerFixture _fixture;
    private readonly ITestOutputHelper _output;

    public SignOptionsTests(McpServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    /// A self-signed certificate valid from yesterday for a year - generated, so no key material is
    /// committed to the repository.
    private void EnsureTestCertificate()
    {
        var path = Path.Combine(_fixture.StoragePath, Pfx);
        if (File.Exists(path)) return;

        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest("CN=MCP Test Signer", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(1));
        File.WriteAllBytes(path, certificate.Export(X509ContentType.Pfx, PfxPassword));
    }

    private string CopyOf(string source, string copyName)
    {
        File.Copy(Path.Combine(_fixture.StoragePath, source), Path.Combine(_fixture.StoragePath, copyName), overwrite: true);
        return copyName;
    }

    [Fact]
    public async Task DigitalSign_ReasonLocationContact_RoundTripThroughSearchAndVerify()
    {
        if (!File.Exists(Path.Combine(_fixture.StoragePath, SampleDocuments.SamplePdf)))
        {
            _output.WriteLine($"Sample '{SampleDocuments.SamplePdf}' not present — skipping.");
            return;
        }
        EnsureTestCertificate();
        var input = CopyOf(SampleDocuments.SamplePdf, "digital.pdf");
        var catalog = await ToolCatalog.LoadAsync(_fixture.Client);

        var signResponse = await _fixture.Client.CallToolAsync(
            catalog.Sign.Name,
            new Dictionary<string, object?>
            {
                ["file"] = new Dictionary<string, object?> { ["filePath"] = input },
                ["type"] = "digital",
                ["certificate"] = new Dictionary<string, object?> { ["filePath"] = Pfx },
                ["certificatePassword"] = PfxPassword,
                ["reason"] = "Approval",
                ["location"] = "Prague, CZ",
                ["contact"] = "signer@example.com",
            });
        var signBody = ToolResponse.Text(signResponse);
        _output.WriteLine(signBody);
        Assert.False(signResponse.IsError ?? false, $"Digital signing failed: {signBody}");
        Assert.Contains("digital signature", signBody, StringComparison.OrdinalIgnoreCase);

        var searchResponse = await _fixture.Client.CallToolAsync(
            catalog.SearchDigitalSignatures.Name,
            new Dictionary<string, object?> { ["file"] = new Dictionary<string, object?> { ["filePath"] = "digital_signed.pdf" } });
        _output.WriteLine(ToolResponse.Text(searchResponse));
        var search = ToolResponse.Json(searchResponse);
        Assert.Equal(1, search.GetProperty("found").GetInt32());
        var found = search.GetProperty("signatures")[0];
        Assert.Equal("Approval", found.GetProperty("reason").GetString());
        Assert.Equal("Prague, CZ", found.GetProperty("location").GetString());
        Assert.Equal("signer@example.com", found.GetProperty("contact").GetString());
        var certificate = found.GetProperty("certificate");
        Assert.False(certificate.GetProperty("isExpired").GetBoolean());
        Assert.True(certificate.GetProperty("validWhenSigned").GetBoolean());

        var verifyResponse = await _fixture.Client.CallToolAsync(
            catalog.Verify.Name,
            new Dictionary<string, object?>
            {
                ["file"] = new Dictionary<string, object?> { ["filePath"] = "digital_signed.pdf" },
                ["type"] = "digital",
            });
        _output.WriteLine(ToolResponse.Text(verifyResponse));
        var verify = ToolResponse.Json(verifyResponse);
        Assert.Equal(1, verify.GetProperty("found").GetInt32());
        Assert.True(verify.GetProperty("isValid").GetBoolean(), "A fresh signature with a valid certificate must verify.");
        Assert.Equal(0, verify.GetProperty("certificateWarnings").GetArrayLength());
        Assert.Equal("digital", verify.GetProperty("signatures")[0].GetProperty("type").GetString());
    }

    [Fact]
    public async Task Sign_TextTypeWithoutText_IsRejectedAndWritesNothing()
    {
        var input = CopyOf(SampleDocuments.BlankPdf, "no-text.pdf");
        var catalog = await ToolCatalog.LoadAsync(_fixture.Client);

        var response = await _fixture.Client.CallToolAsync(
            catalog.Sign.Name,
            new Dictionary<string, object?>
            {
                ["file"] = new Dictionary<string, object?> { ["filePath"] = input },
                ["type"] = "text",
            });
        var body = ToolResponse.Text(response);
        _output.WriteLine(body);

        Assert.Contains("requires text", body, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("'text'", body, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(_fixture.StoragePath, "no-text_signed.pdf")),
            "A rejected call must not write a signed file.");
    }

    [Fact]
    public async Task Sign_CjkText_SignsOrNamesTheFontParameter()
    {
        var input = CopyOf(SampleDocuments.BlankPdf, "cjk.pdf");
        var catalog = await ToolCatalog.LoadAsync(_fixture.Client);

        var response = await _fixture.Client.CallToolAsync(
            catalog.Sign.Name,
            new Dictionary<string, object?>
            {
                ["file"] = new Dictionary<string, object?> { ["filePath"] = input },
                ["type"] = "text",
                ["text"] = "数字签名",
            });
        var body = ToolResponse.Text(response);
        _output.WriteLine(body);

        // Whether the engine's default CJK family exists depends on the host's fonts (it does on
        // Windows, not on a bare Linux runner). Either the text is signed, or the error must tell the
        // caller which parameter fixes it - never a bare "font not found".
        if (body.Contains("Signing failed for", StringComparison.Ordinal))
            Assert.Contains("font", body, StringComparison.Ordinal);
        else
            Assert.Contains("Signed", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SearchTextSignatures_IncludeDocumentContent_IsAcceptedAndNeverFindsLess()
    {
        if (!File.Exists(Path.Combine(_fixture.StoragePath, SampleDocuments.SampleDocx)))
        {
            _output.WriteLine($"Sample '{SampleDocuments.SampleDocx}' not present — skipping.");
            return;
        }
        var input = CopyOf(SampleDocuments.SampleDocx, "content.docx");
        var catalog = await ToolCatalog.LoadAsync(_fixture.Client);

        var sign = await _fixture.Client.CallToolAsync(
            catalog.Sign.Name,
            new Dictionary<string, object?>
            {
                ["file"] = new Dictionary<string, object?> { ["filePath"] = input },
                ["type"] = "text",
                ["text"] = "REVIEWED",
            });
        Assert.False(sign.IsError ?? false, ToolResponse.Text(sign));

        async Task<JsonElement> SearchAsync(bool includeDocumentContent)
        {
            var response = await _fixture.Client.CallToolAsync(
                catalog.SearchTextSignatures.Name,
                new Dictionary<string, object?>
                {
                    ["file"] = new Dictionary<string, object?> { ["filePath"] = "content_signed.docx" },
                    ["includeDocumentContent"] = includeDocumentContent,
                });
            _output.WriteLine(ToolResponse.Text(response));
            return ToolResponse.Json(response);
        }

        var signaturesOnly = await SearchAsync(false);
        var withContent = await SearchAsync(true);

        Assert.Contains(signaturesOnly.GetProperty("signatures").EnumerateArray(),
            s => s.GetProperty("text").GetString() == "REVIEWED");
        Assert.True(withContent.GetProperty("found").GetInt32() >= signaturesOnly.GetProperty("found").GetInt32(),
            "includeDocumentContent adds body text to the result; it must never remove signatures.");
    }
}
