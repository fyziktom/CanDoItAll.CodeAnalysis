using CanDoItAll.CodeAnalytics.Domain.TestImpact;
using static CanDoItAll.CodeAnalytics.Analysis.TestImpact.TestSelectionGrouper;

namespace CanDoItAll.CodeAnalytics.Analysis.TestImpact;

public sealed class ImpactedTestSelector {
    private const int MinimumHighFanOutIndirectTests = 8;
    private const double MinimumHighFanOutRatio = 0.20;

    private static readonly IReadOnlyList<string> ContainmentPromotionTriggers = [
        "A direct helper test fails or discovers zero runtime tests.",
        "The signature, attributes, accessibility, nullability, defaults, base/interface contract, DI registration, or serialized shape changed.",
        "The optimization may affect observable output, exceptions, ordering, timing, concurrency, allocation-sensitive behavior, or numeric precision.",
        "Reflection, dynamic dispatch, generated code, or an unhealthy workspace makes the static relationship path incomplete.",
    ];

    public TestImpactSelectionDecision Select(
        IReadOnlyList<TestImpactGraphResult> graphResults,
        int changeCount,
        int maxSelectors,
        int maxReasonPaths) {
        ArgumentOutOfRangeException.ThrowIfLessThan(changeCount, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxSelectors, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxReasonPaths, 1);

        var diagnostics = graphResults
            .SelectMany(result => result.Diagnostics)
            .DistinctBy(diagnostic => (diagnostic.Code, diagnostic.Message))
            .ToList();
        var allTests = graphResults
            .SelectMany(result => result.Tests)
            .DistinctBy(test => test.TestKey, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var resolvedChanges = graphResults
            .SelectMany(result => result.ResolvedChanges)
            .ToArray();
        var missingChangeIndexes = Enumerable.Range(0, changeCount)
            .Where(index => !resolvedChanges.Any(change => change.ChangeIndex == index && change.IsResolved))
            .ToArray();
        var unhealthy = graphResults.Any(result => !result.WorkspaceHealth.IsHealthy);
        var budgetExceeded = graphResults.Any(result => result.TraversalBudgetExceeded);
        var hasUnresolvedRelationships = graphResults.Any(result => result.HasUnresolvedRelationships);
        var contractOrShapeChange = resolvedChanges.Any(change => change.IsResolved
            && change.ChangeShape == TestImpactChangeShape.ContractOrShape);
        var requiresBroadFallback = unhealthy
            || budgetExceeded
            || hasUnresolvedRelationships
            || missingChangeIndexes.Length > 0
            || contractOrShapeChange;

        if (missingChangeIndexes.Length > 0) {
            diagnostics.Add(new TestImpactDiagnostic(
                "TIA3001",
                $"Changes {string.Join(", ", missingChangeIndexes.Select(index => index + 1))} did not resolve in any supplied test workspace."));
        }
        if (contractOrShapeChange) {
            diagnostics.Add(new TestImpactDiagnostic(
                "TIA3002",
                "At least one change overlaps a contract or declaration shape. The member graph cannot prove type, binding, serialization, or activation compatibility, so all supplied suites are required."));
        }
        if (hasUnresolvedRelationships) {
            diagnostics.Add(new TestImpactDiagnostic(
                "TIA3004",
                "Dynamic, reflection, expression-tree, or function-pointer dispatch prevents a complete static relationship proof. All supplied suites are required."));
        }

        var containmentStates = BuildContainmentStates(graphResults);
        var opportunities = containmentStates
            .Where(state => state.IsHighFanOut)
            .Select(state => new TestContainmentOpportunity(
                state.Change.SymbolDisplayName ?? state.Change.SymbolKey ?? state.Change.SourcePath,
                state.Change.SourcePath,
                state.DirectTests.Count,
                state.IndirectTests.Count,
                state.Applied && !requiresBroadFallback,
                CreateContainmentExplanation(state, requiresBroadFallback),
                ContainmentPromotionTriggers))
            .OrderBy(opportunity => opportunity.SourcePath, StringComparer.OrdinalIgnoreCase)
            .ThenBy(opportunity => opportunity.ChangedSymbol, StringComparer.Ordinal)
            .ToArray();

        if (requiresBroadFallback) {
            var fallbackGroups = BuildAllSuppliedSuitesGroup(allTests);
            var reason = unhealthy
                ? "At least one supplied test workspace is unhealthy or has no supported source tests."
                : budgetExceeded
                    ? "Static traversal exhausted its explicit member budget."
                    : hasUnresolvedRelationships
                        ? "At least one relationship uses dispatch that cannot be resolved completely by static analysis."
                        : contractOrShapeChange
                            ? "A contract or declaration-shape change requires a broader compatibility gate."
                            : "At least one actual change did not resolve in any supplied workspace.";

            return new TestImpactSelectionDecision(
                false,
                TestImpactConfidence.Low,
                fallbackGroups,
                [],
                opportunities,
                TestImpactFallbackKind.AllSuppliedSuites,
                reason,
                diagnostics);
        }

        var conditionalCandidateKeys = containmentStates
            .Where(state => state.Applied)
            .SelectMany(state => state.IndirectTests.Select(test => (test.TestKey, state.Change.ChangeIndex, state.Change.SymbolKey)))
            .ToHashSet();
        var requiredCandidates = graphResults
            .SelectMany(result => result.Candidates)
            .Where(candidate => !conditionalCandidateKeys.Contains((
                candidate.Test.TestKey,
                candidate.Change.ChangeIndex,
                candidate.Change.SymbolKey)))
            .ToArray();
        var requiredTestKeys = requiredCandidates
            .Select(candidate => candidate.Test.TestKey)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var conditionalCandidates = graphResults
            .SelectMany(result => result.Candidates)
            .Where(candidate => conditionalCandidateKeys.Contains((
                candidate.Test.TestKey,
                candidate.Change.ChangeIndex,
                candidate.Change.SymbolKey)))
            .Where(candidate => !requiredTestKeys.Contains(candidate.Test.TestKey))
            .ToArray();

        var requiredTests = requiredCandidates
            .Select(candidate => candidate.Test)
            .DistinctBy(test => test.TestKey, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var conditionalTests = conditionalCandidates
            .Select(candidate => candidate.Test)
            .DistinctBy(test => test.TestKey, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var conditionalPlan = TestSelectionPlan.Empty;
        var groupedWithinBudget = TryBuild(
                requiredTests,
                requiredCandidates,
                allTests,
                maxSelectors,
                maxReasonPaths,
                out var requiredPlan)
            && TryBuild(
                conditionalTests,
                conditionalCandidates,
                allTests,
                maxSelectors - requiredPlan.SelectorCount,
                maxReasonPaths,
                out conditionalPlan);

        if (!groupedWithinBudget) {
            diagnostics.Add(new TestImpactDiagnostic(
                "TIA3005",
                "The required and conditional selectors did not fit the shared selector budget. Conditional tests were promoted before broader grouping was attempted."));
            var promotedTests = requiredTests
                .Concat(conditionalTests)
                .DistinctBy(test => test.TestKey, StringComparer.OrdinalIgnoreCase)
                .ToArray();
            var promotedCandidates = requiredCandidates
                .Concat(conditionalCandidates)
                .ToArray();
            opportunities = opportunities
                .Select(opportunity => opportunity.Applied
                    ? opportunity with {
                        Applied = false,
                        Explanation = "Containment was not applied because its required and conditional selectors did not fit the shared response budget; all impacted tests were promoted.",
                    }
                    : opportunity)
                .ToArray();

            if (!TryBuild(
                    promotedTests,
                    promotedCandidates,
                    allTests,
                    maxSelectors,
                    maxReasonPaths,
                    out requiredPlan)) {
                return new TestImpactSelectionDecision(
                    false,
                    TestImpactConfidence.Low,
                    BuildAllSuppliedSuitesGroup(allTests),
                    [],
                    opportunities,
                    TestImpactFallbackKind.AllSuppliedSuites,
                    "The safe impacted-test selection could not fit the configured global selector budget.",
                    diagnostics);
            }

            conditionalPlan = TestSelectionPlan.Empty;
        }

        var limitedGroups = LimitReasonPaths(
            requiredPlan.Groups.Concat(conditionalPlan.Groups).ToArray(),
            maxReasonPaths);
        var requiredGroups = limitedGroups.Take(requiredPlan.Groups.Count).ToArray();
        var conditionalGroups = limitedGroups.Skip(requiredPlan.Groups.Count).ToArray();
        var containmentApplied = opportunities.Any(opportunity => opportunity.Applied);

        diagnostics.Add(new TestImpactDiagnostic(
            "TIA3003",
            "The result covers statically discovered source test methods, not runtime theory cases. Verify non-zero discovery with the repository test runner before execution."));

        return new TestImpactSelectionDecision(
            true,
            containmentApplied ? TestImpactConfidence.Medium : TestImpactConfidence.High,
            requiredGroups,
            conditionalGroups,
            opportunities,
            TestImpactFallbackKind.None,
            null,
            diagnostics);
    }

    private static IReadOnlyList<ContainmentState> BuildContainmentStates(
        IReadOnlyList<TestImpactGraphResult> graphResults) {
        List<ContainmentState> states = [];
        var allTestsCount = graphResults
            .SelectMany(result => result.Tests)
            .DistinctBy(test => test.TestKey, StringComparer.OrdinalIgnoreCase)
            .Count();
        var graphIsStructurallyHealthy = graphResults.All(result => result.WorkspaceHealth.IsHealthy
            && !result.TraversalBudgetExceeded
            && !result.HasUnresolvedRelationships);

        foreach (var group in graphResults
                     .SelectMany(result => result.Candidates)
                     .GroupBy(candidate => (candidate.Change.ChangeIndex, candidate.Change.SymbolKey))) {
            var change = group.First().Change;
            var directTests = group
                .Where(candidate => candidate.IsDirect)
                .Select(candidate => candidate.Test)
                .DistinctBy(test => test.TestKey, StringComparer.OrdinalIgnoreCase)
                .ToArray();
            var directTestKeys = directTests
                .Select(test => test.TestKey)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            var indirectTests = group
                .Where(candidate => !candidate.IsDirect)
                .Select(candidate => candidate.Test)
                .Where(test => !directTestKeys.Contains(test.TestKey))
                .DistinctBy(test => test.TestKey, StringComparer.OrdinalIgnoreCase)
                .ToArray();
            var candidateCount = directTests.Length + indirectTests.Length;
            var ratio = allTestsCount == 0
                ? 0
                : (double)candidateCount / allTestsCount;
            var isHighFanOut = indirectTests.Length >= MinimumHighFanOutIndirectTests
                && ratio >= MinimumHighFanOutRatio;
            var isStructurallyEligible = change.ChangeShape == TestImpactChangeShape.BodyOnly
                && !change.IsPublicApi
                && directTests.Length > 0
                && graphIsStructurallyHealthy;
            var applied = isHighFanOut
                && isStructurallyEligible
                && change.BehaviorIntent == ChangeBehaviorIntent.BehaviorPreservingImplementation;

            states.Add(new ContainmentState(
                change,
                directTests,
                indirectTests,
                isHighFanOut,
                isStructurallyEligible,
                applied));
        }

        return states;
    }

    private static string CreateContainmentExplanation(ContainmentState state, bool broadFallback) {
        if (broadFallback) {
            return "Containment is blocked because another change, workspace, or traversal condition requires a broad fallback.";
        }
        if (!state.IsStructurallyEligible) {
            return "High fan-out was detected, but containment requires a healthy workspace, a private body-only change, and at least one direct test of the exact member.";
        }
        if (state.Applied) {
            return "Direct tests remain required. Indirect consumer tests are conditional on the caller's behavior-preserving assertion and must be promoted when any listed trigger applies.";
        }

        return "High fan-out and an owned-test boundary were found. Re-run with BehaviorPreservingImplementation only after verifying observable behavior and contract shape are unchanged.";
    }

    private sealed record ContainmentState(
        ResolvedChangedCode Change,
        IReadOnlyList<TestMethodFact> DirectTests,
        IReadOnlyList<TestMethodFact> IndirectTests,
        bool IsHighFanOut,
        bool IsStructurallyEligible,
        bool Applied);
}
