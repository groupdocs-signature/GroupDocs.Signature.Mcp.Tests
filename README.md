# GroupDocs.Signature.Mcp.Tests

Tests for [GroupDocs.Signature MCP Server](https://products.groupdocs.com/signature/mcp/) · [documentation](https://docs.groupdocs.com/signature/mcp/)

Integration tests for the [`GroupDocs.Signature.Mcp`](https://www.nuget.org/packages/GroupDocs.Signature.Mcp)
NuGet package — an MCP server that exposes
[GroupDocs.Signature](https://products.groupdocs.com/signature) as AI-callable tools.

This repository validates the **published** NuGet artifact end-to-end: it
launches the server via `dnx`, connects as an MCP client, and exercises every
advertised tool. It also doubles as a copy-pasteable set of example configs
and user-facing how-to guides for every deployment channel.

## Documentation

- [how-to/](how-to/) — step-by-step guides for every deployment channel
  ([NuGet](how-to/01-install-from-nuget.md),
  [Docker](how-to/02-run-via-docker.md),
  [MCP registry](how-to/03-verify-mcp-registry.md),
  [Claude Desktop](how-to/04-use-with-claude-desktop.md),
  [VS Code / Copilot](how-to/05-use-with-vscode-copilot.md),
  [running the tests](how-to/06-run-integration-tests.md)).
- [examples/](examples/) — ready-to-paste `claude-desktop.json`,
  `vscode-mcp.json`, and `docker-compose.yml`.
- [AGENTS.md](AGENTS.md) — orientation for AI coding agents working in this repo.
- [llms.txt](llms.txt) — machine-readable summary for LLM tooling.
- [changelog/](changelog/) — one entry per change set (see
  [changelog/README.md](changelog/README.md) for format).

## What gets tested

| Area | Covered by |
|---|---|
| Package installs and starts via `dnx` | [McpServerFixture](src/GroupDocs.Signature.Mcp.Tests/Fixtures/McpServerFixture.cs) |
| MCP handshake, server info, 8-tool advertisement | [ToolDiscoveryTests](src/GroupDocs.Signature.Mcp.Tests/ToolDiscoveryTests.cs) |
| `Sign` — text / qrcode / barcode + signed-output presence | [SignTests](src/GroupDocs.Signature.Mcp.Tests/SignTests.cs) |
| `Verify` — `found` / `isValid: null` / `signatures` / `certificateWarnings` + per-type parameter | [VerifyTests](src/GroupDocs.Signature.Mcp.Tests/VerifyTests.cs) |
| Archives — sign lists each document, search and verify report per document | [ArchiveSigningTests](src/GroupDocs.Signature.Mcp.Tests/ArchiveSigningTests.cs) |
| Digital reason / location / contact round trip, certificate validity, text required, CJK `font` hint, `includeDocumentContent` | [SignOptionsTests](src/GroupDocs.Signature.Mcp.Tests/SignOptionsTests.cs) |
| Startup warning when the output folder is outside storage | [StartupWarningTests](src/GroupDocs.Signature.Mcp.Tests/StartupWarningTests.cs) |
| `SearchTextSignatures` + filter | [SearchTextSignaturesTests](src/GroupDocs.Signature.Mcp.Tests/SearchTextSignaturesTests.cs) |
| `SearchBarcodes` + filter | [SearchBarcodesTests](src/GroupDocs.Signature.Mcp.Tests/SearchBarcodesTests.cs) |
| `SearchQrCodes` + filter | [SearchQrCodesTests](src/GroupDocs.Signature.Mcp.Tests/SearchQrCodesTests.cs) |
| `SearchDigitalSignatures` | [SearchDigitalSignaturesTests](src/GroupDocs.Signature.Mcp.Tests/SearchDigitalSignaturesTests.cs) |
| `SearchImageSignatures` | [SearchImageSignaturesTests](src/GroupDocs.Signature.Mcp.Tests/SearchImageSignaturesTests.cs) |
| `GetDocumentInfo` — JSON shape + per-format theory | [GetDocumentInfoTests](src/GroupDocs.Signature.Mcp.Tests/GetDocumentInfoTests.cs) |
| Unknown / corrupted files, password parameter | [ErrorHandlingTests](src/GroupDocs.Signature.Mcp.Tests/ErrorHandlingTests.cs) |

## Running locally

Requires [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

```bash
dotnet test
```

Test a specific published version:

```bash
dotnet test -p:McpPackageVersion=26.7.0
# or
MCP_PACKAGE_VERSION=26.7.0 dotnet test
```

The first run downloads the NuGet package — subsequent runs are cached.

## CI

[.github/workflows/integration.yml](.github/workflows/integration.yml) runs on:

- Every push / PR.
- Nightly cron — catches regressions in nuget.org, the dnx shim, or the .NET runtime.
- `workflow_dispatch` with a `package_version` input — manual smoke of any version.
- `repository_dispatch` (`nuget-published`) — fires from the main repo's publish pipeline
  so every release is smoke-tested against live nuget.org. See
  [Release smoke hook](#release-smoke-hook).

Matrix: `ubuntu-latest`, `windows-latest`, `macos-latest`.

## Release smoke hook

To auto-verify each release, add this step to the main repo's publish workflow
after the `dotnet nuget push` step:

```yaml
- name: Dispatch smoke tests
  env:
    GH_TOKEN: ${{ secrets.GITHUB_TOKEN }}
  run: |
    gh api repos/groupdocs-signature/GroupDocs.Signature.Mcp.Tests/dispatches \
      -f event_type=nuget-published \
      -f 'client_payload[package_version]=${{ steps.version.outputs.version }}'
```

## Evaluation vs licensed mode

In evaluation mode, the `sign` tool adds a diagnostic watermark to signed
pages and prefixes its response with `"[Evaluation mode]"`. All 8 tools
still function — `verify`, `search*`, and `getDocumentInfo` are read-only
and unaffected. Tests pass under both modes; the licensed mode just produces
watermark-free `sign` output.

For CI, store a base64-encoded `.lic` file as repo secret `GROUPDOCS_LICENSE`
— the workflow decodes it into `$RUNNER_TEMP` and exports
`GROUPDOCS_LICENSE_PATH` automatically.

## Fixture documents

Two kinds of fixtures:

- **Synthetic** — a blank PDF and a 1×1 JPEG built from byte-arrays in
  [SampleDocuments.cs](src/GroupDocs.Signature.Mcp.Tests/Fixtures/SampleDocuments.cs)
  at test startup. No binaries committed.
- **Real samples** — minimal PDF / DOCX / XLSX / JPG / PNG copied from the
  upstream GroupDocs.Signature examples repo and committed under
  [Files/](Files/) (see [Files/README.md](Files/README.md) for provenance).
  The csproj copies them to the test output and `McpServerFixture` stages
  them into the per-test storage path. Per-format theories skip themselves
  when a sample is missing.

## Using this repo as a starter

Copy configs from [examples/](examples/):

- [claude-desktop.json](examples/claude-desktop.json) — Claude Desktop MCP server config.
- [vscode-mcp.json](examples/vscode-mcp.json) — VS Code / GitHub Copilot.
- [docker-compose.yml](examples/docker-compose.yml) — containerized deployment.

## License

MIT — see [LICENSE](LICENSE).
