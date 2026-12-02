# CanDoItAll CodeAnalytics for .NET 10

Inspect C# solutions and projects with Roslyn and MSBuild. The engine builds architecture
snapshots with project dependencies, service registrations, symbols and EF Core model
facts. A separate live query selects impacted tests from changed source files and ranges.

## Use the engine

In the executable project that opens the workspace, install the application facade.
It brings in the seven engine libraries.

```shell
dotnet add package CanDoItAll.CodeAnalytics.Application
```

Add these references to the same executable project. The direct Roslyn reference
copies its build host next to the executable. MSBuild Locator loads the build assemblies
from the installed SDK, so their NuGet runtime assets must be excluded.

```xml
<ItemGroup>
  <PackageReference Include="Microsoft.CodeAnalysis.Workspaces.MSBuild" Version="5.6.0" />
  <PackageReference Include="Microsoft.Build.Framework" Version="18.8.2" PrivateAssets="all" ExcludeAssets="runtime" />
  <PackageReference Include="Microsoft.NET.StringTools" Version="18.8.2" PrivateAssets="all" ExcludeAssets="runtime" />
</ItemGroup>
```

Projects that only use domain models or render stored snapshots can reference Domain or Rendering directly.

The analyzing process needs a .NET SDK that can build the target workspace. Restore the
target solution first. Register the engine services using the
[composition example](https://github.com/fyziktom/CanDoItAll.CodeAnalysis/blob/main/src/CanDoItAll.CodeAnalytics.Web/Program.cs).
Supply a writable directory for snapshots and exports.

- Use `ICodeAnalyticsApplicationService.BuildSnapshotAsync` to build or reuse a snapshot.
  Pass its ID to query dependencies, symbols, findings, or Markdown and Mermaid exports.
- Use `ITestImpactAnalysisService.AnalyzeAsync` with the changed paths and test workspaces
  to get test selectors, workspace health, and diagnostics.

## Libraries

| Package suffix | Responsibility |
| --- | --- |
| Application | Snapshot orchestration, queries and live test-impact selection |
| Abstractions | Service contracts, requests and results |
| Domain | Snapshot, fact and diagnostic models |
| Workspace | SDK discovery, MSBuild workspace loading and source inventory |
| Facts | Symbol, DI, persistence and test-impact facts |
| Analysis | Findings and architecture insights |
| Rendering | Markdown and Mermaid exports |
| Storage | File-system snapshot and export storage |

[API reference](https://github.com/fyziktom/CanDoItAll.CodeAnalysis/blob/main/reference/public-api.md) ·
[Test-impact guide](https://github.com/fyziktom/CanDoItAll.CodeAnalysis/blob/main/reference/test-impact-analysis.md) ·
[CanDoItAll](https://aicandoitall.com)
