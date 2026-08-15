# Architecture Decision Records

This folder stores architecture decisions for `CanDoItAll.CodeAnalsis`.

During publishing preparation the active bundle lives under `codex/bundles/CanDoItAll.CodeAnalsis.PublishPrepBundle`.

- `0001-publishing-boundaries.md` decides which extraction candidates become projects now, which stay internal, and which remain future-only.
- `0002-static-ef-and-performance-hardening.md` documents static EF analyzer scope and the measured hardening posture.
- `0003-open-source-packaging-and-sandbox-scope.md` records package, license, non-shipping, and desktop sandbox decisions.
- `0004-live-test-impact-analysis.md` defines live multi-workspace impacted-test selection, compact grouping, and conservative helper containment.
