using CanDoItAll.CodeAnalytics.Domain.TestImpact;

namespace CanDoItAll.CodeAnalytics.Facts.TestImpact;

public sealed class ChangedCodeResolver {
    public IReadOnlyList<ResolvedChangedCode> Resolve(
        TestImpactSemanticGraph graph,
        IReadOnlyList<TestImpactChangeSeed> changes) {
        List<ResolvedChangedCode> resolved = [];

        foreach (var change in changes) {
            var sourcePath = Path.GetFullPath(change.SourcePath);
            var declarations = graph.Declarations
                .Where(declaration => string.Equals(
                    Path.GetFullPath(declaration.SourcePath),
                    sourcePath,
                    StringComparison.OrdinalIgnoreCase))
                .ToArray();

            if (change.LineRanges.Count == 0) {
                resolved.Add(CreateUnresolved(
                    graph,
                    change,
                    "Exact changed line ranges were not supplied; whole-document impact requires a suite fallback."));
                continue;
            }

            if (declarations.Length == 0) {
                resolved.Add(CreateUnresolved(
                    graph,
                    change,
                    "The changed source file is not part of this workspace or contains no resolvable member declaration."));
                continue;
            }

            var matchedRanges = new Dictionary<string, List<ChangedLineSpan>>(StringComparer.Ordinal);
            foreach (var range in change.LineRanges) {
                var matches = declarations
                    .Where(declaration => Intersects(range, declaration.StartLine, declaration.EndLine))
                    .OrderBy(declaration => declaration.EndLine - declaration.StartLine)
                    .ThenBy(declaration => declaration.StartLine)
                    .ToArray();
                if (matches.Length == 0) {
                    resolved.Add(CreateUnresolved(
                        graph,
                        change with { LineRanges = [range] },
                        $"Changed lines {range.StartLine}-{range.EndLine} do not intersect a resolvable member body or contract."));
                    continue;
                }

                foreach (var declaration in matches) {
                    if (!matchedRanges.TryGetValue(declaration.SymbolKey, out var ranges)) {
                        ranges = [];
                        matchedRanges.Add(declaration.SymbolKey, ranges);
                    }
                    ranges.Add(range);
                }
            }

            foreach (var pair in matchedRanges) {
                var declaration = declarations.Single(candidate => string.Equals(
                    candidate.SymbolKey,
                    pair.Key,
                    StringComparison.Ordinal));
                var lineRanges = pair.Value
                    .Distinct()
                    .OrderBy(range => range.StartLine)
                    .ThenBy(range => range.EndLine)
                    .ToArray();
                var bodyOnly = lineRanges.All(range => declaration.BodyLineRanges.Any(body => Contains(body, range)));
                var shape = bodyOnly && change.BehaviorIntent != ChangeBehaviorIntent.ContractOrShapeChange
                    ? TestImpactChangeShape.BodyOnly
                    : TestImpactChangeShape.ContractOrShape;

                resolved.Add(new ResolvedChangedCode(
                    change.ChangeIndex,
                    graph.WorkspacePath,
                    sourcePath,
                    lineRanges,
                    declaration.SymbolKey,
                    declaration.SymbolDisplayName,
                    declaration.ProjectName,
                    declaration.ProjectPath,
                    shape,
                    declaration.IsPublicApi,
                    change.BehaviorIntent,
                    shape == TestImpactChangeShape.BodyOnly
                        ? "Changed lines are structurally confined to an executable member body."
                        : "Changed lines overlap a member contract or a non-body declaration region."));
            }
        }

        return resolved
            .DistinctBy(change => (
                change.ChangeIndex,
                change.WorkspacePath,
                change.SymbolKey,
                string.Join(';', change.LineRanges.Select(range => $"{range.StartLine}-{range.EndLine}"))))
            .OrderBy(change => change.ChangeIndex)
            .ThenBy(change => change.SymbolDisplayName, StringComparer.Ordinal)
            .ToArray();
    }

    private static ResolvedChangedCode CreateUnresolved(
        TestImpactSemanticGraph graph,
        TestImpactChangeSeed change,
        string message) {
        return new ResolvedChangedCode(
            change.ChangeIndex,
            graph.WorkspacePath,
            Path.GetFullPath(change.SourcePath),
            change.LineRanges,
            null,
            null,
            null,
            null,
            TestImpactChangeShape.Unresolved,
            false,
            change.BehaviorIntent,
            message);
    }

    private static bool Intersects(ChangedLineSpan range, int startLine, int endLine) {
        return range.StartLine <= endLine && range.EndLine >= startLine;
    }

    private static bool Contains(ChangedLineSpan body, ChangedLineSpan range) {
        return range.StartLine >= body.StartLine && range.EndLine <= body.EndLine;
    }
}
