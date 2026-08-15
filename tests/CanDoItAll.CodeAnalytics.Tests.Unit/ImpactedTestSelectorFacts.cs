using CanDoItAll.CodeAnalytics.Analysis.TestImpact;
using CanDoItAll.CodeAnalytics.Domain.TestImpact;

namespace CanDoItAll.CodeAnalytics.Tests.Unit;

public sealed class ImpactedTestSelectorFacts {
    [Fact]
    public void Unknown_high_fan_out_body_change_exposes_containment_without_suppressing_tests() {
        var graph = CreateHighFanOutGraph(ChangeBehaviorIntent.Unknown);
        var selector = new ImpactedTestSelector();

        var decision = selector.Select([graph], 1, 30, 12);

        var opportunity = Assert.Single(decision.ContainmentOpportunities);
        Assert.False(opportunity.Applied);
        Assert.Equal(1, opportunity.DirectTestCount);
        Assert.Equal(8, opportunity.IndirectTestCount);
        Assert.Empty(decision.ConditionalSelections);
        Assert.Equal(9, decision.RequiredSelections.Sum(group => group.ImpactedSourceTestCount));
    }

    [Fact]
    public void Behavior_preserving_high_fan_out_change_keeps_direct_test_required_and_makes_only_indirect_tests_conditional() {
        var graph = CreateHighFanOutGraph(ChangeBehaviorIntent.BehaviorPreservingImplementation);
        var selector = new ImpactedTestSelector();

        var decision = selector.Select([graph], 1, 30, 12);

        Assert.True(Assert.Single(decision.ContainmentOpportunities).Applied);
        Assert.Equal(1, decision.RequiredSelections.Sum(group => group.ImpactedSourceTestCount));
        Assert.Equal(8, decision.ConditionalSelections.Sum(group => group.ImpactedSourceTestCount));
        Assert.Equal(TestImpactConfidence.Medium, decision.Confidence);
    }

    [Fact]
    public void Behavior_preserving_owner_test_contains_indirect_consumers_across_test_workspaces() {
        var graphs = CreateSplitHighFanOutGraphs();
        var selector = new ImpactedTestSelector();

        var decision = selector.Select(graphs, 1, 30, 1);

        Assert.True(Assert.Single(decision.ContainmentOpportunities).Applied);
        Assert.Equal(1, decision.RequiredSelections.Sum(group => group.ImpactedSourceTestCount));
        Assert.Equal(8, decision.ConditionalSelections.Sum(group => group.ImpactedSourceTestCount));
        Assert.Equal(
            1,
            decision.RequiredSelections
                .Concat(decision.ConditionalSelections)
                .Sum(group => group.RepresentativeReasons.Count));
    }

    [Fact]
    public void Shared_selector_budget_never_truncates_conditional_tests() {
        var graphs = CreateSplitHighFanOutGraphs();
        var selector = new ImpactedTestSelector();

        var decision = selector.Select(graphs, 1, 1, 1);

        Assert.False(decision.IsComplete);
        Assert.Equal(TestImpactFallbackKind.AllSuppliedSuites, decision.FallbackKind);
        Assert.Equal(TestSelectionScopeKind.AllSuppliedSuites, Assert.Single(decision.RequiredSelections).ScopeKind);
        Assert.Empty(decision.ConditionalSelections);
        Assert.False(Assert.Single(decision.ContainmentOpportunities).Applied);
        Assert.InRange(decision.RequiredSelections.Sum(group => group.Selectors.Count), 0, 1);
    }

    [Fact]
    public void Unresolved_dispatch_hazard_requires_all_supplied_suites() {
        var graph = CreateHighFanOutGraph(ChangeBehaviorIntent.Unknown) with {
            HasUnresolvedRelationships = true,
        };
        var selector = new ImpactedTestSelector();

        var decision = selector.Select([graph], 1, 30, 12);

        Assert.False(decision.IsComplete);
        Assert.Equal(TestImpactConfidence.Low, decision.Confidence);
        Assert.Equal(TestImpactFallbackKind.AllSuppliedSuites, decision.FallbackKind);
        Assert.Contains(decision.Diagnostics, diagnostic => diagnostic.Code == "TIA3004");
    }

    [Fact]
    public void Public_helper_blocks_containment_even_with_behavior_preserving_intent() {
        var graph = CreateHighFanOutGraph(
            ChangeBehaviorIntent.BehaviorPreservingImplementation,
            isPublicApi: true);
        var selector = new ImpactedTestSelector();

        var decision = selector.Select([graph], 1, 30, 12);

        Assert.False(Assert.Single(decision.ContainmentOpportunities).Applied);
        Assert.Empty(decision.ConditionalSelections);
        Assert.Equal(9, decision.RequiredSelections.Sum(group => group.ImpactedSourceTestCount));
    }

    [Fact]
    public void Contract_change_requires_all_supplied_tests_as_an_explicit_fallback() {
        var graph = CreateHighFanOutGraph(
            ChangeBehaviorIntent.ContractOrShapeChange,
            changeShape: TestImpactChangeShape.ContractOrShape);
        var selector = new ImpactedTestSelector();

        var decision = selector.Select([graph], 1, 30, 12);

        Assert.False(decision.IsComplete);
        Assert.Equal(TestImpactFallbackKind.AllSuppliedSuites, decision.FallbackKind);
        Assert.Equal(graph.Tests.Count, decision.RequiredSelections.Sum(group => group.ImpactedSourceTestCount));
        Assert.Empty(decision.ConditionalSelections);
    }

    [Fact]
    public void Unhealthy_workspace_blocks_containment_and_requires_suite_fallback() {
        var graph = CreateHighFanOutGraph(
            ChangeBehaviorIntent.BehaviorPreservingImplementation,
            healthy: false);
        var selector = new ImpactedTestSelector();

        var decision = selector.Select([graph], 1, 30, 12);

        Assert.False(decision.IsComplete);
        Assert.Equal(TestImpactFallbackKind.AllSuppliedSuites, decision.FallbackKind);
        Assert.False(Assert.Single(decision.ContainmentOpportunities).Applied);
        Assert.Equal(graph.Tests.Count, decision.RequiredSelections.Sum(group => group.ImpactedSourceTestCount));
    }

    [Fact]
    public void Test_required_by_another_change_wins_over_containment() {
        var preservingChange = Change(
            0,
            "product|M:Helper.Calculate",
            ChangeBehaviorIntent.BehaviorPreservingImplementation);
        var ordinaryChange = Change(
            1,
            "product|M:Service.Execute",
            ChangeBehaviorIntent.Unknown);
        var directTest = Test(0, "HelperTests.Direct");
        var sharedTest = Test(1, "ServiceTests.Shared");
        var otherIndirectTests = Enumerable.Range(2, 7)
            .Select(index => Test(index, $"ServiceTests.Indirect{index}"))
            .ToArray();
        var allTests = new[] { directTest, sharedTest }.Concat(otherIndirectTests).ToArray();
        var candidates = new[] {
            Candidate(directTest, preservingChange, true),
            Candidate(sharedTest, preservingChange, false),
            Candidate(sharedTest, ordinaryChange, true),
        }.Concat(otherIndirectTests.Select(test => Candidate(test, preservingChange, false))).ToArray();
        var graph = Graph([preservingChange, ordinaryChange], allTests, candidates);
        var selector = new ImpactedTestSelector();

        var decision = selector.Select([graph], 2, 30, 12);

        var requiredSelectors = decision.RequiredSelections.SelectMany(group => group.Selectors).ToArray();
        var conditionalSelectors = decision.ConditionalSelections.SelectMany(group => group.Selectors).ToArray();
        Assert.Contains(sharedTest.FullyQualifiedName, requiredSelectors);
        Assert.DoesNotContain(sharedTest.FullyQualifiedName, conditionalSelectors);
    }

    [Fact]
    public void Compact_grouping_preserves_impacted_and_selected_counts() {
        var change = Change(0, "product|M:Broad.Execute", ChangeBehaviorIntent.Unknown);
        var impacted = Enumerable.Range(0, 12)
            .Select(index => Test(index, $"Topic{index % 3}.Tests.Case{index}", $"Product.Tests.Topic{index % 3}"))
            .ToArray();
        var unimpacted = Enumerable.Range(12, 5)
            .Select(index => Test(index, $"Other.Tests.Case{index}", "Product.Tests.Other"))
            .ToArray();
        var allTests = impacted.Concat(unimpacted).ToArray();
        var graph = Graph(
            [change],
            allTests,
            impacted.Select(test => Candidate(test, change, false)).ToArray());
        var selector = new ImpactedTestSelector();

        var decision = selector.Select([graph], 1, 2, 2);

        var group = Assert.Single(decision.RequiredSelections);
        Assert.Equal(TestSelectionScopeKind.Project, group.ScopeKind);
        Assert.Equal(impacted.Length, group.ImpactedSourceTestCount);
        Assert.Equal(allTests.Length, group.SelectedSourceTestCount);
        Assert.Equal(unimpacted.Length, group.AdditionalSourceTestCount);
    }

    private static TestImpactGraphResult CreateHighFanOutGraph(
        ChangeBehaviorIntent behaviorIntent,
        bool isPublicApi = false,
        TestImpactChangeShape changeShape = TestImpactChangeShape.BodyOnly,
        bool healthy = true) {
        var change = Change(0, "product|M:Helper.Calculate", behaviorIntent, isPublicApi, changeShape);
        var directTest = Test(0, "HelperTests.Direct");
        var indirectTests = Enumerable.Range(1, 8)
            .Select(index => Test(index, $"ConsumerTests.Indirect{index}"))
            .ToArray();
        var allTests = new[] { directTest }.Concat(indirectTests).ToArray();
        var candidates = new[] { Candidate(directTest, change, true) }
            .Concat(indirectTests.Select(test => Candidate(test, change, false)))
            .ToArray();
        return Graph([change], allTests, candidates, healthy);
    }

    private static IReadOnlyList<TestImpactGraphResult> CreateSplitHighFanOutGraphs() {
        var change = Change(
            0,
            "product|M:Helper.Calculate",
            ChangeBehaviorIntent.BehaviorPreservingImplementation);
        var directTest = Test(0, "HelperTests.Direct", suiteName: "Unit");
        var indirectTests = Enumerable.Range(1, 8)
            .Select(index => Test(index, $"ConsumerTests.Indirect{index}", suiteName: "Integration"))
            .ToArray();

        return [
            Graph([change], [directTest], [Candidate(directTest, change, true)], suiteName: "Unit"),
            Graph(
                [change],
                indirectTests,
                indirectTests.Select(test => Candidate(test, change, false)).ToArray(),
                suiteName: "Integration"),
        ];
    }

    private static TestImpactGraphResult Graph(
        IReadOnlyList<ResolvedChangedCode> changes,
        IReadOnlyList<TestMethodFact> tests,
        IReadOnlyList<TestImpactCandidate> candidates,
        bool healthy = true,
        string suiteName = "Unit") {
        return new TestImpactGraphResult(
            changes,
            tests,
            candidates,
            new TestImpactWorkspaceHealth(
                suiteName,
                Path.GetFullPath($"{suiteName}.slnx"),
                2,
                tests.Count,
                healthy,
                healthy ? [] : ["Compilation failed."]),
            false,
            healthy ? [] : [new TestImpactDiagnostic("TIA1001", "Compilation failed.")]);
    }

    private static ResolvedChangedCode Change(
        int changeIndex,
        string symbolKey,
        ChangeBehaviorIntent behaviorIntent,
        bool isPublicApi = false,
        TestImpactChangeShape changeShape = TestImpactChangeShape.BodyOnly) {
        return new ResolvedChangedCode(
            changeIndex,
            Path.GetFullPath("Unit.slnx"),
            Path.GetFullPath($"Changed{changeIndex}.cs"),
            [new ChangedLineSpan(10, 10)],
            symbolKey,
            symbolKey,
            "Product",
            Path.GetFullPath("Product.csproj"),
            changeShape,
            isPublicApi,
            behaviorIntent);
    }

    private static TestMethodFact Test(
        int index,
        string name,
        string namespaceName = "Product.Tests",
        string suiteName = "Unit") {
        var className = name[..name.LastIndexOf('.')];
        return new TestMethodFact(
            $"test-{index}",
            $"tests|M:{name}",
            suiteName,
            Path.GetFullPath($"{suiteName}.slnx"),
            $"Product.Tests.{suiteName}",
            Path.GetFullPath($"Product.Tests.{suiteName}.csproj"),
            namespaceName,
            className,
            $"{namespaceName}.{name}",
            Path.GetFullPath($"Test{index}.cs"),
            index + 1);
    }

    private static TestImpactCandidate Candidate(
        TestMethodFact test,
        ResolvedChangedCode change,
        bool direct) {
        var directEdge = new TestImpactEdge(
            test.SymbolKey,
            change.SymbolKey!,
            TestImpactRelationshipKind.Invocation,
            test.FullyQualifiedName,
            change.SymbolDisplayName!);
        if (direct) {
            return new TestImpactCandidate(test, change, [directEdge], true);
        }

        var intermediateKey = $"product|M:Consumer.For.{test.TestKey}";
        var callerEdge = new TestImpactEdge(
            test.SymbolKey,
            intermediateKey,
            TestImpactRelationshipKind.Invocation,
            test.FullyQualifiedName,
            intermediateKey);
        var helperEdge = new TestImpactEdge(
            intermediateKey,
            change.SymbolKey!,
            TestImpactRelationshipKind.Invocation,
            intermediateKey,
            change.SymbolDisplayName!);
        return new TestImpactCandidate(test, change, [callerEdge, helperEdge], false);
    }
}
