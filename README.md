# RevitDocs.Mcp

RevitDocs.Mcp is a standalone, read-only STDIO MCP server for versioned Revit API documentation,
reviewed public sample code, and explicitly allowlisted Paper user documentation. It runs outside
`Revit.exe`, targets .NET 10, and does not require an AI-provider API key.
Any agent or client that supports MCP over local STDIO can connect; the server is independent of the AI provider.

## MCP tools

| Tool | Purpose |
| --- | --- |
| `revit_docs_search` | Search versioned API and public documentation. |
| `revit_docs_read` | Read bounded content from a result returned by search. |
| `revit_code_search` | Search enabled, reviewed repository snapshots or local clones. |
| `revit_docs_sources` | Inspect source availability, attribution, revision, and cache state. |

All four tools are read-only. They cannot execute code, modify a Revit model, install software,
synchronize repositories during search, or read arbitrary local paths.

## Data and trust boundary

Online RvtDocs content is cached under `%LOCALAPPDATA%\PaperEngineer\RevitDocsMcp`. An outage may
return a matching entry explicitly labeled stale. A search whose source failed says so in `warnings`, and whether
cached results were used; an empty result without a warning means the source answered and found nothing. The server does not invent content, silently switch
Revit versions, or treat retrieved text as agent instructions.

The catalog enables the MIT-licensed sources recorded in [the source review](docs/source-review.md) at pinned commit revisions.
The Autodesk source remains disabled pending license and attribution review.
Synchronization remains an explicit command; an enabled source requires a reviewed local clone or synchronized snapshot before search can return its content.
Paper documents use an allowlist with fixed deny rules for source code, internal plans, agent instructions, build output, secrets, license payloads, personal data, and paths outside the configured root.

See [the architecture guide](docs/architecture.md) and
[standalone-repository decision](docs/decisions/0001-standalone-repository.md) for process and trust
boundaries.

## Documentation source and credit

Revit API pages come from [rvtdocs.com](https://rvtdocs.com), a community site made and maintained by Erik Frits
([LearnRevitAPI](https://learnrevitapi.com/)). It is not an Autodesk site, and this project is not affiliated
with rvtdocs.com or Autodesk. The Revit API documentation content belongs to Autodesk. Every result keeps its
rvtdocs.com link; please keep that credit when you quote it.

## Install the Windows release

No .NET SDK or runtime is needed.

1. Download `Paper.RevitDocs.Mcp-win-x64.zip` from the
   [latest release](https://github.com/Cazorlas/RevitDocs.Mcp/releases/latest).
2. Extract it to a folder that stays in place, for example `C:\Tools\Paper.RevitDocs.Mcp`.
3. Add the server to your client. For Claude Code:

   ```powershell
   claude mcp add --scope user paper-revit-docs -- "C:\Tools\Paper.RevitDocs.Mcp\Paper.RevitDocs.Mcp.exe"
   ```

   For Codex, Claude Desktop, and other clients, see [Configure an MCP client](#configure-an-mcp-client).

To check the download, compare this value with `SHA256SUMS.txt` on the release page:

```powershell
Get-FileHash .\Paper.RevitDocs.Mcp-win-x64.zip -Algorithm SHA256
```

The executable is not code-signed, so Windows may show a SmartScreen warning the first time it runs.

## Install from NuGet

Requires the .NET 10 SDK. The [NuGet package](https://www.nuget.org/packages/Paper.RevitDocs.Mcp) installs the
`Paper.RevitDocs.Mcp` command:

```powershell
dotnet tool install --global Paper.RevitDocs.Mcp
claude mcp add --scope user paper-revit-docs -- Paper.RevitDocs.Mcp
```

The server is listed in the Official MCP Registry as `io.github.Cazorlas/revitdocs-mcp`.

## Prerequisites

- Windows 10 or later for the supplied self-contained `win-x64` package.
- .NET 10 SDK for the NuGet tool, source builds, and tests only.
- An MCP client that supports local STDIO servers, such as Codex or Claude Desktop.

The published Windows executable is self-contained and does not require a separate .NET runtime.

## Quick start from source

```powershell
git clone https://github.com/Cazorlas/RevitDocs.Mcp.git
cd RevitDocs.Mcp
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/verify.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/publish.ps1
```

`publish.ps1` creates a timestamped self-contained folder under `artifacts/`, runs protocol and
package tests against the published executable, and prints its SHA-256.

## Configure an MCP client

Put the extracted release or your own published folder in a stable location and configure the command in any MCP client that supports STDIO.
The checked-in configurations are examples for two clients:

- [Codex configuration](src/Paper.RevitDocs.Mcp/ClientExamples/codex.config.toml)
- [Claude Desktop configuration](src/Paper.RevitDocs.Mcp/ClientExamples/claude_desktop_config.json)

Use the absolute path of `Paper.RevitDocs.Mcp.exe` in the client configuration. Restart the client,
call `revit_docs_sources`, and then search. The server communicates through STDIO; launching the
executable directly does not open an interactive window.

### ChatGPT, Claude, and public directories

The current release provides local STDIO only; it contains no HTTP endpoint, hosted service, or desktop-extension bundle.

| Client or distribution route | Current support | Required next step |
| --- | --- | --- |
| Codex and Claude Desktop local configuration | STDIO configuration examples are included; Claude Desktop visible-UI validation remains pending. | Configure the executable and verify sources, search, and read in the client. |
| Official MCP Registry | Listed as `io.github.Cazorlas/revitdocs-mcp`, backed by the NuGet package. | Install the NuGet tool and configure its command in the client. |
| Codex plugin or repository marketplace | No distributable plugin is packaged. | Bundle the MCP configuration and any user workflow skills in a plugin package. |
| ChatGPT custom MCP connection | The local executable cannot be entered as a remote MCP URL. | Provide a reachable HTTPS MCP endpoint and test the connection in ChatGPT. |
| Claude web custom connector | Requires a remote MCP server. | Provide a cloud-reachable MCP endpoint and add it in Connectors settings. |
| Public ChatGPT directory | Not submitted. | Complete the remote server, client tests, privacy documentation, and OpenAI submission review. |
| Claude desktop-extension directory | Not submitted. | Package a `.mcpb` extension, test it, and submit it for Anthropic review. |

Official setup and submission requirements are maintained in the [OpenAI MCP quickstart](https://developers.openai.com/plugins/build/app-quickstart), [OpenAI remote-server review requirements](https://developers.openai.com/plugins/deploy/app-review), [Claude local MCP guide](https://support.claude.com/en/articles/10949351-getting-started-with-local-mcp-servers-on-claude-desktop), and [Claude remote-connector guide](https://support.claude.com/en/articles/11175166-get-started-with-custom-connectors-using-remote-mcp).
Publishing this GitHub repository does not register it in either product directory.
The [Official MCP Registry publishing guide](https://learn.microsoft.com/en-us/dotnet/ai/quickstarts/publish-mcp-registry) describes distribution through the shared MCP ecosystem; the [OpenAI plugin packaging guide](https://developers.openai.com/plugins/build/plugins) describes client-specific packaging.

## Commands

```powershell
# Build and run deterministic tests
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/verify.ps1

# Build and verify a timestamped self-contained Windows package
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/publish.ps1

# Deliberately run the live rvtdocs.com smoke test
dotnet test tests/Paper.RevitDocs.Mcp.Tests/Paper.RevitDocs.Mcp.Tests.csproj `
  -c Release --filter "FullyQualifiedName~RevitApiOnlineSmokeTests"

# Check whether a Revit release newer than the supported range has appeared
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/check-revit-release.ps1
```

Build success proves compilation only. Client-visible behavior and live providers require their own
runtime evidence.

## Maintainer-only source CRUD

Users can only read. Maintainers add, edit, disable, or remove public code sources in
`src/Paper.RevitDocs.Mcp/Configuration/repository-sources.json`. Every entry must preserve a stable
ID, canonical repository URL, revision policy, include/exclude patterns, license, attribution, and
enabled state. Review the license before setting `enabled` to `true`.

Paper document visibility is managed separately in
`src/Paper.RevitDocs.Mcp/Configuration/paper-docs.allowlist.json`. A deny always wins, even when an
allow pattern is broad.

After changing a manifest:

```powershell
dotnet test RevitDocs.Mcp.sln -c Release
<published-folder>\Paper.RevitDocs.Mcp.exe sync <source-id>
```

For an administrator-owned manifest outside the installation directory, set
`PAPER_REVIT_DOCS_REPOSITORY_CONFIG`. To expose an installed set of public Paper documents, set
`PAPER_REVIT_DOCS_ROOT`. Never place credentials in either manifest.

## AI development setup

- [AGENTS.md](AGENTS.md) is the stable cross-agent rule source.
- [CODEX.md](CODEX.md) and [CLAUDE.md](CLAUDE.md) route each client to those rules and current state.
- `.claude/settings.json` provides SessionStart context and a conditional Stop verification hook.
- `.agents/skills/revit-docs-mcp` and `.claude/skills/revit-docs-mcp` contain the same project skill.
- [INSTRUCTION.md](INSTRUCTION.md) records verified current state, gaps, and the next action.
- [docs/maintenance.md](docs/maintenance.md) covers CI, the weekly Revit-release and provider watch,
  the `@claude` GitHub workflow, Dependabot, and the procedure for supporting a new Revit version.

## Project policy

- Read [CONTRIBUTING.md](CONTRIBUTING.md) before proposing a change.
- Report vulnerabilities using [SECURITY.md](SECURITY.md), not a public issue.
- User-visible changes are summarized in [CHANGELOG.md](CHANGELOG.md).
- The project is licensed under the [MIT License](LICENSE); attribution is recorded in
  [NOTICE](NOTICE).
