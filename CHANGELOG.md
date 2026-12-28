# Changelog

All notable user-visible changes to this project are documented here. The format follows Keep a
Changelog, and versioned releases follow Semantic Versioning.

## Unreleased

## 1.0.1 - 2026-12-28

### Changed

- Packaging only: adds portable .NET tool NuGet packaging (`Paper.RevitDocs.Mcp`), `.mcp/server.json`
  metadata for the Official MCP Registry, package verification (`scripts/check-tool-package.ps1`),
  and a tag-driven NuGet and MCP Registry publish workflow (`.github/workflows/publish.yml`).
- MCP tool names, search behavior, assembly name, and self-contained `win-x64` publishing are
  unchanged.

## 1.0.0 - 2026-12-27

### Added

- Standalone .NET 8 STDIO MCP server with four bounded read-only documentation tools.
- Versioned RvtDocs search/read with fresh and stale SQLite cache states.
- Reviewed repository-source catalog and allowlisted Paper documentation provider.
- Self-contained Windows publishing and published-process protocol verification.
- Repository-local guidance, skills, and hooks for Codex and Claude Code.
- Prebuilt self-contained Windows x64 package on the GitHub release page, with SHA-256 checksums.
- GitHub Actions CI, Dependabot, a weekly watch for new Revit releases and rvtdocs.com API changes, and
  an `@claude` workflow; see `docs/maintenance.md`.

### Changed

- The project license changes from Apache-2.0 to MIT with maintainer approval; published packages include the project LICENSE and NOTICE.
- The standalone process targets .NET 10; AngleSharp is updated to `1.8.4`, and Microsoft.Extensions.Hosting and Microsoft.Data.Sqlite are updated to `10.0.12`.
- Reviewed MIT-licensed repository sources are enabled at pinned commit revisions; synchronization remains explicit, and the Autodesk source remains disabled pending review.
- The supported Revit years are defined once, in `RevitVersions`; the version-range error message and
  version-less search both follow it.

### Fixed

- `revit_docs_search` returns every overload of a member as its own result. They were merged by name, so only one
  page could be opened. A query with a parameter list ranks that overload first, with or without spaces.
- A search whose source failed now says so in `warnings`, and whether cached results were used, instead of
  returning the same empty answer as a member that does not exist.
- Structured tool results keep every property their output schema requires, writing unknown values as
  `null`; clients that validate structured content (Claude Code 2.1) had refused results with no next cursor or
  revision.

### Security

- Deny-wins Paper document policy, canonical path containment, bounded remote content, and explicit
  source synchronization.
