using CanDoItAll.CodeAnalytics.Domain.TestImpact;

namespace CanDoItAll.CodeAnalytics.Facts.TestImpact;

public sealed class ReverseImpactGraphBuilder {
    public TestImpactGraphResult Build(
        TestImpactSemanticGraph graph,
        IReadOnlyList<ResolvedChangedCode> resolvedChanges,
        int maxVisitedMembers) {
        ArgumentOutOfRangeException.ThrowIfLessThan(maxVisitedMembers, 1);

        var reverseEdges = graph.Edges
            .GroupBy(edge => edge.ToSymbolKey, StringComparer.Ordinal)
            .ToDictionary(
                group => group.Key,
                group => group
                    .OrderBy(edge => edge.FromSymbolKey, StringComparer.Ordinal)
                    .ThenBy(edge => edge.Kind)
                    .ToArray(),
                StringComparer.Ordinal);
        var testsBySymbol = graph.Tests
            .GroupBy(test => test.SymbolKey, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.ToArray(), StringComparer.Ordinal);
        var candidates = new Dictionary<(string TestKey, int ChangeIndex, string SymbolKey), TestImpactCandidate>();
        var diagnostics = graph.Diagnostics.ToList();
        var visitedMemberCount = 0;
        var traversalBudgetExceeded = false;

        foreach (var change in resolvedChanges.Where(change => change.IsResolved)) {
            if (traversalBudgetExceeded) {
                break;
            }

            var seedKey = change.SymbolKey!;
            if (testsBySymbol.TryGetValue(seedKey, out var changedTests)) {
                foreach (var test in changedTests) {
                    candidates.TryAdd(
                        (test.TestKey, change.ChangeIndex, seedKey),
                        new TestImpactCandidate(test, change, [], true));
                }
            }

            Queue<TraversalNode> pending = [];
            pending.Enqueue(new TraversalNode(seedKey, []));
            HashSet<string> visited = new(StringComparer.Ordinal) { seedKey };

            while (pending.TryDequeue(out var current)) {
                visitedMemberCount++;
                if (visitedMemberCount > maxVisitedMembers) {
                    traversalBudgetExceeded = true;
                    diagnostics.Add(new TestImpactDiagnostic(
                        "TIA2001",
                        $"Reverse impact traversal exceeded the configured {maxVisitedMembers} member budget. The result requires a broader fallback."));
                    break;
                }

                if (!reverseEdges.TryGetValue(current.SymbolKey, out var incoming)) {
                    continue;
                }

                foreach (var edge in incoming) {
                    var nextPath = new[] { edge }.Concat(current.Path).ToArray();
                    if (testsBySymbol.TryGetValue(edge.FromSymbolKey, out var tests)) {
                        var callHopCount = nextPath.Count(pathEdge => pathEdge.Kind is not TestImpactRelationshipKind.InterfaceDispatch
                            and not TestImpactRelationshipKind.OverrideDispatch);
                        foreach (var test in tests) {
                            var key = (test.TestKey, change.ChangeIndex, seedKey);
                            var candidate = new TestImpactCandidate(test, change, nextPath, callHopCount <= 1);
                            if (!candidates.TryGetValue(key, out var existing)
                                || candidate.Path.Count < existing.Path.Count) {
                                candidates[key] = candidate;
                            }
                        }
                        continue;
                    }

                    if (visited.Add(edge.FromSymbolKey)) {
                        pending.Enqueue(new TraversalNode(edge.FromSymbolKey, nextPath));
                    }
                }
            }
        }

        return new TestImpactGraphResult(
            resolvedChanges,
            graph.Tests,
            candidates.Values
                .OrderBy(candidate => candidate.Test.ProjectPath, StringComparer.OrdinalIgnoreCase)
                .ThenBy(candidate => candidate.Test.FullyQualifiedName, StringComparer.Ordinal)
                .ThenBy(candidate => candidate.Change.ChangeIndex)
                .ToArray(),
            graph.WorkspaceHealth,
            traversalBudgetExceeded,
            diagnostics
                .DistinctBy(diagnostic => (diagnostic.Code, diagnostic.Message))
                .ToArray(),
            graph.HasUnresolvedRelationships);
    }

    private sealed record TraversalNode(
        string SymbolKey,
        IReadOnlyList<TestImpactEdge> Path);
}
