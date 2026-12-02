# CodeAnalytics MCP integration

The [MCP repository](https://github.com/fyziktom/CanDoItAll.Mcp) owns the stdio host
and its tool contracts. The [build and installation guide](https://github.com/fyziktom/CanDoItAll.Mcp/blob/development/docs/build-test-and-resetup.md)
describes the sibling checkout layout and the staged installer in the main CanDoItAll workspace.

Clients register `candoitall_codeanalytics` with the installed executable and an explicit
`--settings` path. The [settings example](CanDoItAll.Mcp.CodeAnalytics.settings.example.json)
assumes the server starts in this engine checkout and analyzes its solution. The server
also accepts overrides with the `CanDoItAllMcp_` prefix.

Use `code_analytics_snapshot_prepare` to obtain a snapshot ID and workspace diagnostics,
then query the relevant symbols or facts. Live test-impact analysis takes changed files
and test workspaces independently. Use the running server's `tools/list` for the complete
tool inventory. The tool-surface proposal in this folder records the original design.
