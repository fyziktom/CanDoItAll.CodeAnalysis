# Desktop Sandbox Reference

`CanDoItAll.CodeAnalytics.Web` is a local inspection app for large desktop screens. It is not a reusable package and is not tuned for small or medium responsive layouts in this publishing wave.

The app consumes `CanDoItAll.Components.BaseLib` from the pinned `vendor/CanDoItAll.Components` submodule. Its interactive
shell uses `ThemeHost`, `Layout`, `SideMenu`, and a scrollable `Body`; routed content uses
BaseLib page, section, navigation, form, metric, and feedback components. App-local CSS
is limited to code-analysis result shapes that BaseLib does not model.

## Run

```powershell
git submodule update --init
dotnet run --project .\src\CanDoItAll.CodeAnalytics.Web\CanDoItAll.CodeAnalytics.Web.csproj --urls http://127.0.0.1:5294
```

Optional environment variables:

- `CODE_ANALYTICS_DEFAULT_SOLUTION_PATH` - initial solution or project path.
- `CODE_ANALYTICS_OUTPUT_ROOT` - snapshot, recent-index, and export output root.

## Main Routes

| Route | Purpose |
| --- | --- |
| `/` | Build a snapshot and list recent snapshots. |
| `/operations/{id}` | Observe snapshot build progress and diagnostics. |
| `/snapshots/{id}` | Dashboard and navigation tabs. |
| `/snapshots/{id}/dependencies` | Project/module/type dependencies. |
| `/snapshots/{id}/services` | Dependency-injection registrations. |
| `/snapshots/{id}/persistence` | Static EF Core persistence facts. |
| `/snapshots/{id}/symbols` | Symbol search, details, members, implementations, and references. |
| `/snapshots/{id}/context` | Focused context for a selected service/type/member. |
| `/context-lab` | Free-form focused-context query lab. |
| `/test-impact-lab` | Live impacted-test selection from changed paths across primary or separate test workspaces. |
| `/snapshots/{id}/exports` | Markdown, Mermaid, and JSON exports. |

## Test Impact Lab

The test-impact lab is independent from snapshot tabs. Enter:

- the repository root;
- a primary solution/project when tests are included there, or one test `.sln`, `.slnx`,
  or `.csproj` per line when suites are separated;
- only actual changed source paths, optionally followed by `|` and one-based inclusive
  ranges such as `src/Orders/OrderCalculator.cs|42-67,91-94`;
- the observable behavior intent.

Run the first analysis with unknown intent. Confirm workspace health and resolved change
shape before rerunning an implementation-only optimization with
`BehaviorPreservingImplementation`. Required selectors are immediate proof. Conditional
selectors remain deferred only until a listed promotion trigger occurs. Every executed
selector still needs non-zero discovery evidence.

The routed page prerenders its form and loading state, then starts the live Roslyn query
once after the interactive server circuit is ready. This avoids loading every workspace
twice during prerender and hydration.

## Publishing Scope

The sandbox is intentionally non-packable. Reusable consumers should use `CanDoItAll.CodeAnalytics.Application` and `ICodeAnalyticsApplicationService` instead of coupling to Web components.

## Browser Proof

Publishing-prep desktop proof used a `1600x1000` viewport and captured home, operation details, dashboard, context lab, focused context, symbols search/detail, exports, and persistence routes. See `codex/bundles/CanDoItAll.CodeAnalsis.PublishPrepBundle/proof/SB06/browser`.
