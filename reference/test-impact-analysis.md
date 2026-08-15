# Live Test Impact Analysis

`ITestImpactAnalysisService` selects the smallest defensible development test scope from
current source. It is a live analysis and is deliberately separate from cached
`ArchitectureSnapshot` facts.

## Request Contract

`TestImpactQuery` contains:

- `RepositoryRootPath` for resolving repository-relative changed paths;
- one or more `TestWorkspaceInput` values pointing to `.sln`, `.slnx`, or `.csproj`
  workspaces;
- `ChangedCodeInput` values containing actual changed paths, optional one-based inclusive
  `ChangedLineRange` values, and `ChangeBehaviorIntent`;
- explicit traversal, selector, and representative-path budgets.

Use a primary solution when product and tests share one workspace. When test projects are
split, supply every runnable test solution needed for the affected product area. The
engine deduplicates projects reached through more than one supplied workspace.

Do not submit files merely inspected while implementing the change. They are context, not
impact seeds. Omitting ranges means the whole file changed and intentionally produces a
more conservative result.

## Two-Pass Development Workflow

1. Analyze the actual diff with `ChangeBehaviorIntent.Unknown`.
2. Check that every workspace is healthy and discovers source tests.
3. Check that every changed path/range resolves to the intended symbol and change shape.
4. For a behavior-preserving implementation change only, rerun with
   `BehaviorPreservingImplementation`.
5. Run all required selectors and verify non-zero discovery before accepting their test
   results.
6. Keep conditional selectors deferred only while every reported containment precondition
   remains true.

Use `BehaviorChange` when observable behavior intentionally changes and
`ContractOrShapeChange` for public signatures, accessibility, inheritance, serialization,
DI composition, or other externally visible shape changes.

## Response Contract

`TestImpactResponse` reports:

- `IsComplete` and `Confidence`;
- `WorkspaceHealth` with project and source-test counts;
- `ResolvedChanges` with symbol, source, shape, public-API status, and resolution message;
- `RequiredSelections` and `ConditionalSelections` grouped into executable selector
  scopes;
- `ContainmentOpportunities` with direct/indirect counts and promotion triggers;
- `FallbackKind`, `FallbackReason`, and diagnostics.

Interpret selection scopes with the repository's test runner: `FullyQualifiedName` is an
exact method selector; `Class` and `Namespace` are fully-qualified prefixes; `Project`
and `Workspace` mean run the returned path without a method filter; and
`AllSuppliedSuites` means run every workspace path reported by workspace health.

Selector and reason-path budgets are global across required and conditional output. They
compact the response without silently proving omitted tests irrelevant. Conditional tests
are promoted when the shared budget is too small; if no safe compact grouping fits, the
typed `AllSuppliedSuites` scope instructs the caller to run every path in
`WorkspaceHealth`.

## Containment Safety

Large fan-out is only a reason to inspect a possible helper boundary. Consumer tests move
to the conditional set only when the change is body-only, observable behavior is declared
preserved, direct owner tests exist across the supplied workspaces, and the operation graph
has no detected unresolved dispatch hazard.

Promote conditional selections into required proof when any reported trigger occurs,
including:

- the implementation changes again after analysis;
- public contract or type shape changes;
- observable behavior is no longer preserved;
- DI, serialization, reflection, dynamic dispatch, or generated code becomes uncertain;
- a workspace becomes unhealthy or test discovery is zero;
- a required owner test fails.

Static reachability does not replace CI/release gates. It reduces the local development
loop while keeping the reason for every deferred group visible.

The engine models current C# source through Roslyn operations. It deliberately requests
all supplied suites for partially loaded or non-C# workspaces and detected dynamic,
reflection/expression-tree, or function-pointer dispatch. Callers must also promote for
Razor generation, source generators, build logic, configuration, serialization, or other
effects outside this static member graph.

## MCP Surface

The thin MCP driver exposes this application operation as
`code_analytics_impacted_tests_get`. Its request adds `contextOnlyPaths` so agents can
explicitly report helpers inspected during the change without turning them into impact
seeds. The tool response wraps `TestImpactResponse` under `analysis` and returns the
ignored context-only paths separately.
