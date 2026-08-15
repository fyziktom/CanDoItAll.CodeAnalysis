using CanDoItAll.CodeAnalytics.Domain.TestImpact;

namespace CanDoItAll.CodeAnalytics.Analysis.TestImpact;

internal static class TestSelectionGrouper {
    public static bool TryBuild(
        IReadOnlyList<TestMethodFact> selectedTests,
        IReadOnlyList<TestImpactCandidate> candidates,
        IReadOnlyList<TestMethodFact> allTests,
        int maxSelectors,
        int maxReasonPaths,
        out TestSelectionPlan plan) {
        if (selectedTests.Count == 0) {
            plan = TestSelectionPlan.Empty;
            return true;
        }
        if (maxSelectors < 1) {
            plan = TestSelectionPlan.Empty;
            return false;
        }

        if (selectedTests.Count <= maxSelectors) {
            var groups = selectedTests
                .GroupBy(TestProjectKey)
                .Select(group => CreateGroup(
                    group.Key,
                    TestSelectionScopeKind.FullyQualifiedName,
                    group.Select(test => test.FullyQualifiedName).Order(StringComparer.Ordinal).ToArray(),
                    group.ToArray(),
                    group.ToArray(),
                    candidates,
                    maxReasonPaths))
                .ToArray();
            plan = new TestSelectionPlan(groups, selectedTests.Count);
            return true;
        }

        var classGroups = selectedTests
            .GroupBy(test => (Project: TestProjectKey(test), Selector: TestClassSelector(test)))
            .ToArray();
        if (classGroups.Length <= maxSelectors) {
            var groups = classGroups
                .Select(group => {
                    var selected = group.ToArray();
                    var selectedBySelector = allTests
                        .Where(test => TestProjectKey(test) == group.Key.Project
                            && string.Equals(TestClassSelector(test), group.Key.Selector, StringComparison.Ordinal))
                        .ToArray();
                    return CreateGroup(
                        group.Key.Project,
                        TestSelectionScopeKind.Class,
                        [group.Key.Selector],
                        selected,
                        selectedBySelector,
                        candidates,
                        maxReasonPaths);
                })
                .ToArray();
            plan = new TestSelectionPlan(groups, groups.Length);
            return true;
        }

        var namespaceGroups = selectedTests
            .GroupBy(test => (Project: TestProjectKey(test), test.NamespaceName))
            .ToArray();
        if (namespaceGroups.Length <= maxSelectors
            && namespaceGroups.All(group => !string.IsNullOrWhiteSpace(group.Key.NamespaceName))) {
            var groups = namespaceGroups
                .Select(group => {
                    var selected = group.ToArray();
                    var selectedBySelector = allTests
                        .Where(test => TestProjectKey(test) == group.Key.Project
                            && string.Equals(test.NamespaceName, group.Key.NamespaceName, StringComparison.Ordinal))
                        .ToArray();
                    return CreateGroup(
                        group.Key.Project,
                        TestSelectionScopeKind.Namespace,
                        [group.Key.NamespaceName],
                        selected,
                        selectedBySelector,
                        candidates,
                        maxReasonPaths);
                })
                .ToArray();
            plan = new TestSelectionPlan(groups, groups.Length);
            return true;
        }

        var projectGroups = selectedTests.GroupBy(TestProjectKey).ToArray();
        if (projectGroups.Length <= maxSelectors) {
            var groups = projectGroups
                .Select(group => {
                    var selected = group.ToArray();
                    var selectedBySelector = allTests
                        .Where(test => TestProjectKey(test) == group.Key)
                        .ToArray();
                    return CreateGroup(
                        group.Key,
                        TestSelectionScopeKind.Project,
                        [group.Key.ProjectPath],
                        selected,
                        selectedBySelector,
                        candidates,
                        maxReasonPaths);
                })
                .ToArray();
            plan = new TestSelectionPlan(groups, groups.Length);
            return true;
        }

        var workspaceGroups = selectedTests.GroupBy(TestWorkspaceKey).ToArray();
        if (workspaceGroups.Length <= maxSelectors) {
            var groups = workspaceGroups
                .Select(group => {
                    var selected = group.ToArray();
                    var selectedBySelector = allTests
                        .Where(test => TestWorkspaceKey(test) == group.Key)
                        .ToArray();
                    var identity = new TestProjectIdentity(
                        group.Key.SuiteName,
                        group.Key.WorkspacePath,
                        "All test projects",
                        group.Key.WorkspacePath);
                    return CreateGroup(
                        identity,
                        TestSelectionScopeKind.Workspace,
                        [group.Key.WorkspacePath],
                        selected,
                        selectedBySelector,
                        candidates,
                        maxReasonPaths);
                })
                .ToArray();
            plan = new TestSelectionPlan(groups, groups.Length);
            return true;
        }

        plan = TestSelectionPlan.Empty;
        return false;
    }

    public static IReadOnlyList<TestSelectionGroup> LimitReasonPaths(
        IReadOnlyList<TestSelectionGroup> groups,
        int maxReasonPaths) {
        var remaining = maxReasonPaths;
        return groups
            .Select(group => {
                var reasons = group.RepresentativeReasons.Take(remaining).ToArray();
                remaining -= reasons.Length;
                return group with { RepresentativeReasons = reasons };
            })
            .ToArray();
    }

    public static IReadOnlyList<TestSelectionGroup> BuildAllSuppliedSuitesGroup(
        IReadOnlyList<TestMethodFact> allTests) {
        return [new TestSelectionGroup(
            "All supplied suites",
            string.Empty,
            "All test projects",
            string.Empty,
            TestSelectionScopeKind.AllSuppliedSuites,
            [],
            allTests.Count,
            allTests.Count,
            0,
            [])];
    }

    private static TestSelectionGroup CreateGroup(
        TestProjectIdentity project,
        TestSelectionScopeKind scopeKind,
        IReadOnlyList<string> selectors,
        IReadOnlyList<TestMethodFact> impactedTests,
        IReadOnlyList<TestMethodFact> selectedBySelector,
        IReadOnlyList<TestImpactCandidate> candidates,
        int maxReasonPaths) {
        var impactedKeys = impactedTests
            .Select(test => test.TestKey)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var reasons = candidates
            .Where(candidate => impactedKeys.Contains(candidate.Test.TestKey))
            .OrderBy(candidate => candidate.Path.Count)
            .ThenBy(candidate => candidate.Test.FullyQualifiedName, StringComparer.Ordinal)
            .DistinctBy(candidate => (candidate.Change.SymbolKey, candidate.Test.TestKey))
            .Take(maxReasonPaths)
            .Select(candidate => new TestImpactReasonPath(
                candidate.Change.SymbolDisplayName ?? candidate.Change.SymbolKey ?? candidate.Change.SourcePath,
                candidate.Test.FullyQualifiedName,
                candidate.Path))
            .ToArray();

        return new TestSelectionGroup(
            project.SuiteName,
            project.WorkspacePath,
            project.ProjectName,
            project.ProjectPath,
            scopeKind,
            selectors,
            impactedTests.Count,
            selectedBySelector.Count,
            Math.Max(0, selectedBySelector.Count - impactedTests.Count),
            reasons);
    }

    private static string TestClassSelector(TestMethodFact test) {
        var separator = test.FullyQualifiedName.LastIndexOf('.');
        return separator > 0 ? test.FullyQualifiedName[..separator] : test.ClassName;
    }

    private static TestProjectIdentity TestProjectKey(TestMethodFact test) {
        return new TestProjectIdentity(
            test.SuiteName,
            test.WorkspacePath,
            test.ProjectName,
            test.ProjectPath);
    }

    private static TestWorkspaceIdentity TestWorkspaceKey(TestMethodFact test) {
        return new TestWorkspaceIdentity(test.SuiteName, test.WorkspacePath);
    }

    private sealed record TestProjectIdentity(
        string SuiteName,
        string WorkspacePath,
        string ProjectName,
        string ProjectPath);

    private sealed record TestWorkspaceIdentity(
        string SuiteName,
        string WorkspacePath);
}

internal sealed record TestSelectionPlan(
    IReadOnlyList<TestSelectionGroup> Groups,
    int SelectorCount) {
    public static TestSelectionPlan Empty { get; } = new([], 0);
}
