# Compatibility matrix

| Surface | CodeAnalysis | MCP and installation |
| --- | --- | --- |
| Build | `CanDoItAll.CodeAnalsis.slnx` uses the SDK pinned by [global.json](../global.json) and targets .NET 10. | The MCP solution checks out the engine revision pinned in its CI workflow. |
| Engine | Eight reusable packages provide architecture snapshots and live test-impact selection. | `CanDoItAll.Mcp.CodeAnalytics` adapts the application services to stdio tools. |
| Contracts | Engine requests, diagnostics and results live in Domain and Abstractions. | MCP envelopes, error mapping and tool schemas belong to the MCP repository. |
| UI | Only the desktop sandbox depends on the pinned Components submodule. | The stdio server uses the engine directly. |
| Configuration | The engine host supplies the workspace root and snapshot storage. | The installed server reads an explicit settings file. Codex and Claude Code can launch the same executable. |

See [MCP integration](current-candoitall-mcp-context.md) for the server, configuration and tool entry points.
