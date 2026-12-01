using System.Diagnostics;
using GroupDocs.Signature.Mcp.IntegrationTests.Fixtures;
using Xunit;
using Xunit.Abstractions;

namespace GroupDocs.Signature.Mcp.IntegrationTests;

/// Since 26.12.0 the server warns at startup when GROUPDOCS_MCP_OUTPUT_PATH is not inside
/// GROUPDOCS_MCP_STORAGE_PATH: files are written to the output folder but read back only from storage,
/// so such a server writes documents it can never read. Starts its own server process (same channel
/// as McpServerFixture) to see stderr.
public class StartupWarningTests
{
    private readonly ITestOutputHelper _output;

    public StartupWarningTests(ITestOutputHelper output) => _output = output;

    [Fact]
    public async Task OutputPathOutsideStorage_IsReportedOnStderrAtStartup()
    {
        var root = Path.Combine(Path.GetTempPath(), $"gdsign-mcp-warn-{Guid.NewGuid():N}");
        var storage = Path.Combine(root, "storage");
        var outside = Path.Combine(root, "elsewhere");
        Directory.CreateDirectory(storage);
        Directory.CreateDirectory(outside);

        var localDll = Environment.GetEnvironmentVariable(McpServerFixture.LocalServerVariable);
        var start = new ProcessStartInfo
        {
            FileName = CommandResolver.Resolve(string.IsNullOrWhiteSpace(localDll) ? "dnx" : "dotnet"),
            WorkingDirectory = storage,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        if (string.IsNullOrWhiteSpace(localDll))
        {
            start.ArgumentList.Add(PackageVersion.IsLatest ? "GroupDocs.Signature.Mcp" : $"GroupDocs.Signature.Mcp@{PackageVersion.Value}");
            start.ArgumentList.Add("--yes");
        }
        else
        {
            start.ArgumentList.Add(localDll);
        }
        start.Environment["GROUPDOCS_MCP_STORAGE_PATH"] = storage;
        start.Environment["GROUPDOCS_MCP_OUTPUT_PATH"] = outside;
        start.Environment["DOTNET_NOLOGO"] = "true";

        using var process = Process.Start(start)!;
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(3));
            string? warning = null;
            while (!timeout.IsCancellationRequested)
            {
                var line = await process.StandardError.ReadLineAsync(timeout.Token);
                if (line is null) break;
                _output.WriteLine(line);
                if (line.Contains("GROUPDOCS_MCP_OUTPUT_PATH", StringComparison.Ordinal))
                {
                    warning = line;
                    break;
                }
            }

            Assert.NotNull(warning);
            Assert.Contains("not inside", warning, StringComparison.Ordinal);
            Assert.Contains("GROUPDOCS_MCP_STORAGE_PATH", warning, StringComparison.Ordinal);
        }
        finally
        {
            try { process.Kill(entireProcessTree: true); } catch { /* already gone */ }
            try { Directory.Delete(root, recursive: true); } catch { /* handles may linger on Windows */ }
        }
    }
}
