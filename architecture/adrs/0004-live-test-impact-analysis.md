# ADR 0004: Live Test Impact Analysis

## Status

Accepted

## Context

Large repositories can take an hour to execute every test suite. Agents need a compact, explainable way to select the tests justified by an actual code change without reading every test file. Existing architecture snapshots and focused-context queries are not suitable for this job: they are cached, bounded for context discovery, scoped to one workspace, and may sample or omit relationships. Test-impact analysis must instead inspect the current working tree, support test projects held in separate `.slnx` files, and fail conservatively when static evidence is incomplete.

Popular helpers create a second problem. A reverse call graph can legitimately reach a large percentage of the suite even when a change is confined to a private helper body. The system may identify a containment opportunity, but static analysis cannot prove behavior preservation or test coverage. Indirect tests therefore cannot be silently removed.

## Decision

Add a dedicated `ITestImpactAnalysisService` while keeping the existing project boundaries:

```text
Web / MCP
  -> ITestImpactAnalysisService (Abstractions)
  -> TestImpactAnalysisService (Application)
  -> ImpactedTestSelector (Analysis)
  -> changed-code, test-method, and reverse-relationship collectors (Facts)
  -> MsBuildWorkspaceLoader (Workspace)
```

Do not add test impact to the partial `CodeAnalyticsApplicationService` facade and do not persist it in architecture snapshots. Every request analyzes live source.

The request contains only actual changes. A change identifies a source path plus one-based changed line ranges. Files and helpers that an agent merely inspected are not impact seeds. Reverse traversal starts at every member declaration intersecting those ranges. A range crossing member boundaries is classified as a contract/shape change and cannot receive a narrow selection. Traversal never follows an outbound call to an unchanged dependency and then expands through unrelated callers of that dependency.

Each explicitly supplied `.sln`, `.slnx`, or `.csproj` test workspace is loaded independently. The caller supplies the primary workspace when product and tests share one solution, or every relevant test workspace when they are split. Results are unioned by normalized absolute test-project path plus fully qualified test method name. Roslyn identities use assembly and documentation identities rather than snapshot project IDs or solution-relative paths.

Test methods are discovered by semantic attribute identity, including derived attributes, for xUnit, MSTest, NUnit, and TUnit. An `IOperation` walker builds the transient graph for invocation, explicit and target-typed construction, constructor initializers, instance and static initializer activation, indexers and other property access, fields, events, method references, user-defined operators and conversions, overrides, and interface dispatch. Dynamic, reflection/expression-tree, and function-pointer dispatch are explicit unresolved hazards. Traversal is cycle safe. A traversal budget may stop pathological analysis only if the response is marked incomplete and requires a broader fallback; candidates are never silently truncated.

Default selection is conservative: every statically reachable test is required. Small selections return exact fully qualified names. Large selections collapse deterministically to class, namespace, project, or workspace selectors and report impacted test count, selected source-test count, expected extra tests, and representative shortest reason paths. Selector and reason-path limits are shared across required and conditional output. If a safe selection cannot fit, conditional tests are first promoted and the result then uses an explicit all-supplied-suites scope; it never truncates. The response reports source test methods, not runtime cases; callers still verify discovery with the chosen test runner.

Helper containment is a two-pass policy:

1. `Unknown`, `BehaviorChange`, and `ContractOrShapeChange` intents keep all reachable tests required. A high-fan-out private helper may expose a containment opportunity.
2. `BehaviorPreservingImplementation` may make indirect consumer tests conditional only when changed ranges are structurally body-only, the member is not public or protected API, a test directly exercises that exact member, all supplied compilations are healthy, and the analyzer detected no unresolved dispatch hazard. The caller must still promote tests for serialization, activation, generated-code, configuration, or observable-behavior risk that static member analysis cannot infer.

Direct helper tests remain required. Conditional consumers remain visible in compact groups with the assumption and promotion triggers. A test required through any other changed seed remains required. Signatures, attributes, accessibility, base/interface contracts, serialized shapes, observable behavior, failed direct tests, or incomplete analysis promote conditional tests back to required.

Unresolved or non-C# changes, missing or partially loaded workspaces, compilation failures, deleted symbols without a baseline, detected dynamic/reflection ambiguity, exhausted traversal budgets, and selections that cannot fit the global context budget produce an explicit all-supplied-suites fallback. Zero selected tests is trustworthy only within the supported static C# model when every supplied compilation is healthy, every change resolves, and no unresolved relationship hazard is detected.

Expose the service through one read-only, idempotent CodeAnalytics MCP tool and an independent desktop sandbox page. The MCP description must tell agents to pass actual diff hunks, omit merely inspected helpers, list separate test workspaces, and use behavior-preserving intent only after checking the contract conditions above.

## Consequences

- Agents can spend several cheap static-analysis calls to reduce an expensive test run while retaining an auditable safety decision.
- Separate test `.slnx` files are first-class inputs and overlapping workspaces do not duplicate tests.
- The compact response bounds context without hiding impacted counts or incomplete analysis.
- Containment is an explicit engineering assertion, not a claimed proof of semantic equivalence or test coverage.
- Structural, dynamic, generated, Razor, build, and configuration changes often require a broader gate because Roslyn member relationships alone are insufficient.
- The analysis is intentionally live and can be slower than a cached snapshot, but it avoids stale results after edits.

## Proof

- Focused selector and Roslyn relationship tests cover change seeding, cross-workspace fan-out containment, global budgets, polymorphic dispatch, semantic test discovery, grouping, and conservative fallbacks.
- Integration fixtures keep product, unit, and integration projects in separate solution files, include an overlapping test project, and prove `IOperation` coverage, union, and physical-test deduplication.
- MCP protocol tests prove tool discovery, strict structured content, validation failures, and a real invocation.
- The desktop sandbox renders required, conditional, incomplete, and fallback states.
