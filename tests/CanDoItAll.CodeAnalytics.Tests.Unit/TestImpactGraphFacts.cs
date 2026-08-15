using CanDoItAll.CodeAnalytics.Domain.TestImpact;
using CanDoItAll.CodeAnalytics.Facts.TestImpact;

namespace CanDoItAll.CodeAnalytics.Tests.Unit;

public sealed class TestImpactGraphFacts {
    [Fact]
    public void Changed_range_resolves_only_the_smallest_intersecting_member() {
        var sourcePath = Path.GetFullPath("ChangedCalculator.cs");
        var graph = CreateSemanticGraph(
            declarations: [
                Declaration("product|M:Calculator.First", "Calculator.First()", sourcePath, 1, 6, 3, 5),
                Declaration("product|M:Calculator.Second", "Calculator.Second()", sourcePath, 8, 14, 10, 13),
            ]);
        var resolver = new ChangedCodeResolver();

        var resolved = resolver.Resolve(
            graph,
            [new TestImpactChangeSeed(
                0,
                sourcePath,
                [new ChangedLineSpan(11, 11)],
                ChangeBehaviorIntent.Unknown)]);

        var change = Assert.Single(resolved);
        Assert.Equal("product|M:Calculator.Second", change.SymbolKey);
        Assert.Equal(TestImpactChangeShape.BodyOnly, change.ChangeShape);
    }

    [Fact]
    public void Changed_declaration_line_is_classified_as_contract_shape() {
        var sourcePath = Path.GetFullPath("ChangedCalculator.cs");
        var graph = CreateSemanticGraph(
            declarations: [
                Declaration("product|M:Calculator.Calculate", "Calculator.Calculate()", sourcePath, 4, 12, 6, 11),
            ]);
        var resolver = new ChangedCodeResolver();

        var resolved = resolver.Resolve(
            graph,
            [new TestImpactChangeSeed(
                0,
                sourcePath,
                [new ChangedLineSpan(4, 4)],
                ChangeBehaviorIntent.Unknown)]);

        Assert.Equal(TestImpactChangeShape.ContractOrShape, Assert.Single(resolved).ChangeShape);
    }

    [Fact]
    public void Changed_range_spanning_unequal_sibling_members_reports_every_touched_member() {
        var sourcePath = Path.GetFullPath("ChangedCalculator.cs");
        var graph = CreateSemanticGraph(
            declarations: [
                Declaration("product|M:Calculator.Short", "Calculator.Short()", sourcePath, 1, 5, 2, 4),
                Declaration("product|M:Calculator.Long", "Calculator.Long()", sourcePath, 7, 20, 9, 19),
            ]);
        var resolver = new ChangedCodeResolver();

        var resolved = resolver.Resolve(
            graph,
            [new TestImpactChangeSeed(
                0,
                sourcePath,
                [new ChangedLineSpan(4, 10)],
                ChangeBehaviorIntent.Unknown)]);

        Assert.Equal(2, resolved.Count);
        Assert.All(resolved, change => Assert.Equal(TestImpactChangeShape.ContractOrShape, change.ChangeShape));
        Assert.Equal(
            ["product|M:Calculator.Long", "product|M:Calculator.Short"],
            resolved.Select(change => change.SymbolKey).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Reverse_graph_does_not_seed_callers_of_an_unchanged_outbound_helper() {
        var change = Change("product|M:ChangedService.Execute", ChangeBehaviorIntent.Unknown);
        var changedTest = Test("changed-test", "tests|M:ChangedTests.Execute", "ChangedTests.Execute");
        var unrelatedTest = Test("unrelated-test", "tests|M:UnrelatedTests.Execute", "UnrelatedTests.Execute");
        var graph = CreateSemanticGraph(
            tests: [changedTest, unrelatedTest],
            edges: [
                Edge("product|M:ChangedService.Execute", "product|M:PopularHelper.Calculate"),
                Edge("product|M:UnrelatedService.Execute", "product|M:PopularHelper.Calculate"),
                Edge(changedTest.SymbolKey, "product|M:ChangedService.Execute"),
                Edge(unrelatedTest.SymbolKey, "product|M:UnrelatedService.Execute"),
            ]);
        var builder = new ReverseImpactGraphBuilder();

        var result = builder.Build(graph, [change], 100);

        var candidate = Assert.Single(result.Candidates);
        Assert.Equal(changedTest.TestKey, candidate.Test.TestKey);
        Assert.DoesNotContain(result.Candidates, item => item.Test.TestKey == unrelatedTest.TestKey);
    }

    [Fact]
    public void Reverse_graph_marks_direct_and_transitive_tests_without_dropping_evidence() {
        var change = Change("product|M:Helper.Calculate", ChangeBehaviorIntent.Unknown);
        var directTest = Test("direct", "tests|M:HelperTests.Calculate", "HelperTests.Calculate");
        var transitiveTest = Test("transitive", "tests|M:ServiceTests.Execute", "ServiceTests.Execute");
        var graph = CreateSemanticGraph(
            tests: [directTest, transitiveTest],
            edges: [
                Edge(directTest.SymbolKey, change.SymbolKey!),
                Edge("product|M:Service.Execute", change.SymbolKey!),
                Edge(transitiveTest.SymbolKey, "product|M:Service.Execute"),
            ]);
        var builder = new ReverseImpactGraphBuilder();

        var result = builder.Build(graph, [change], 100);

        Assert.Equal(2, result.Candidates.Count);
        Assert.True(result.Candidates.Single(item => item.Test.TestKey == directTest.TestKey).IsDirect);
        Assert.False(result.Candidates.Single(item => item.Test.TestKey == transitiveTest.TestKey).IsDirect);
        Assert.Equal(2, result.Candidates.Single(item => item.Test.TestKey == transitiveTest.TestKey).Path.Count);
    }

    [Fact]
    public void Exhausted_reverse_graph_budget_is_explicitly_incomplete() {
        var change = Change("product|M:Helper.Calculate", ChangeBehaviorIntent.Unknown);
        var graph = CreateSemanticGraph(
            edges: [
                Edge("product|M:Caller.One", change.SymbolKey!),
                Edge("product|M:Caller.Two", "product|M:Caller.One"),
            ]);
        var builder = new ReverseImpactGraphBuilder();

        var result = builder.Build(graph, [change], 1);

        Assert.True(result.TraversalBudgetExceeded);
        Assert.Contains(result.Diagnostics, diagnostic => diagnostic.Code == "TIA2001");
    }

    private static TestImpactSemanticGraph CreateSemanticGraph(
        IReadOnlyList<TestImpactDeclarationFact>? declarations = null,
        IReadOnlyList<TestMethodFact>? tests = null,
        IReadOnlyList<TestImpactEdge>? edges = null) {
        return new TestImpactSemanticGraph(
            "Unit",
            Path.GetFullPath("Unit.slnx"),
            declarations ?? [],
            tests ?? [],
            edges ?? [],
            Health(tests?.Count ?? 0),
            []);
    }

    private static TestImpactDeclarationFact Declaration(
        string symbolKey,
        string displayName,
        string sourcePath,
        int startLine,
        int endLine,
        int bodyStartLine,
        int bodyEndLine) {
        return new TestImpactDeclarationFact(
            symbolKey,
            displayName,
            "Product",
            Path.GetFullPath("Product.csproj"),
            sourcePath,
            startLine,
            endLine,
            [new ChangedLineSpan(bodyStartLine, bodyEndLine)],
            false);
    }

    private static ResolvedChangedCode Change(
        string symbolKey,
        ChangeBehaviorIntent behaviorIntent) {
        return new ResolvedChangedCode(
            0,
            Path.GetFullPath("Unit.slnx"),
            Path.GetFullPath("Helper.cs"),
            [new ChangedLineSpan(10, 10)],
            symbolKey,
            symbolKey,
            "Product",
            Path.GetFullPath("Product.csproj"),
            TestImpactChangeShape.BodyOnly,
            false,
            behaviorIntent);
    }

    private static TestMethodFact Test(
        string testKey,
        string symbolKey,
        string fullyQualifiedName) {
        return new TestMethodFact(
            testKey,
            symbolKey,
            "Unit",
            Path.GetFullPath("Unit.slnx"),
            "Product.Tests",
            Path.GetFullPath("Product.Tests.csproj"),
            "Product.Tests",
            fullyQualifiedName[..fullyQualifiedName.LastIndexOf('.')],
            fullyQualifiedName,
            Path.GetFullPath($"{testKey}.cs"),
            10);
    }

    private static TestImpactEdge Edge(
        string from,
        string to) {
        return new TestImpactEdge(
            from,
            to,
            TestImpactRelationshipKind.Invocation,
            from,
            to);
    }

    private static TestImpactWorkspaceHealth Health(int sourceTestCount) {
        return new TestImpactWorkspaceHealth(
            "Unit",
            Path.GetFullPath("Unit.slnx"),
            2,
            sourceTestCount,
            true,
            []);
    }
}
