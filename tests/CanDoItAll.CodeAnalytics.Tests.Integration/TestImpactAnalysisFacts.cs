using CanDoItAll.CodeAnalytics.Abstractions.Queries;
using CanDoItAll.CodeAnalytics.Analysis.TestImpact;
using CanDoItAll.CodeAnalytics.Application.TestImpact;
using CanDoItAll.CodeAnalytics.Domain.TestImpact;
using CanDoItAll.CodeAnalytics.Facts.TestImpact;
using CanDoItAll.CodeAnalytics.Tests.Support;
using CanDoItAll.CodeAnalytics.Workspace.Inventory;
using CanDoItAll.CodeAnalytics.Workspace.Loading;
using CanDoItAll.CodeAnalytics.Workspace.Normalization;

namespace CanDoItAll.CodeAnalytics.Tests.Integration;

public sealed class TestImpactAnalysisFacts {
    [Fact]
    public async Task Live_analysis_unions_tests_from_separate_test_solutions() {
        await TestImpactFixtureHost.EnsurePreparedAsync();
        var service = new TestImpactAnalysisService(
            new MsBuildWorkspaceLoader(
                new AnalysisRequestNormalizer(),
                new ProjectFileInventoryReader()),
            new TestImpactSemanticGraphBuilder(),
            new ChangedCodeResolver(),
            new ReverseImpactGraphBuilder(),
            new ImpactedTestSelector());

        var response = await service.AnalyzeAsync(
            new TestImpactQuery(
                TestImpactFixtureHost.GetFixtureRoot(),
                [
                    new TestWorkspaceInput(TestImpactFixtureHost.GetUnitSolutionPath(), "Unit"),
                    new TestWorkspaceInput(TestImpactFixtureHost.GetIntegrationSolutionPath(), "Integration"),
                ],
                [new ChangedCodeInput(
                    TestImpactFixtureHost.GetProductSourcePath(),
                    [new ChangedLineRange(5, 5)],
                    ChangeBehaviorIntent.Unknown)]));

        Assert.True(response.IsComplete);
        Assert.Equal(2, response.WorkspaceHealth.Count);
        Assert.All(response.WorkspaceHealth, health => Assert.True(health.IsHealthy));
        Assert.Equal([7, 8], response.WorkspaceHealth.Select(health => health.SourceTestCount).Order().ToArray());
        Assert.Equal(2, response.RequiredSelections.Sum(group => group.ImpactedSourceTestCount));
        Assert.Equal(
            2,
            response.RequiredSelections
                .SelectMany(group => group.Selectors)
                .Distinct(StringComparer.Ordinal)
                .Count());
        Assert.Contains(
            response.RequiredSelections.SelectMany(group => group.Selectors),
            selector => selector.Contains("CalculatorUnitTests.Add_returns_sum", StringComparison.Ordinal));
        Assert.Contains(
            response.RequiredSelections.SelectMany(group => group.Selectors),
            selector => selector.Contains("CalculatorIntegrationTests.Add_composes_through_the_public_contract", StringComparison.Ordinal));
        Assert.Equal(TestImpactFallbackKind.None, response.FallbackKind);
    }

    [Fact]
    public async Task Live_analysis_resolves_initializers_activation_constructor_initializer_and_indexer_operations() {
        await TestImpactFixtureHost.EnsurePreparedAsync();
        var sourcePath = TestImpactFixtureHost.GetSemanticRelationshipsSourcePath();
        var lines = File.ReadAllLines(sourcePath);
        var service = new TestImpactAnalysisService(
            new MsBuildWorkspaceLoader(
                new AnalysisRequestNormalizer(),
                new ProjectFileInventoryReader()),
            new TestImpactSemanticGraphBuilder(),
            new ChangedCodeResolver(),
            new ReverseImpactGraphBuilder(),
            new ImpactedTestSelector());

        var response = await service.AnalyzeAsync(
            new TestImpactQuery(
                TestImpactFixtureHost.GetFixtureRoot(),
                [new TestWorkspaceInput(TestImpactFixtureHost.GetUnitSolutionPath(), "Unit")],
                [
                    ChangeAt("Seed = seed;"),
                    ChangeAt("_created = true;"),
                    ChangeAt("_created ? index + 1 : 0"),
                    ChangeAt("return 7;"),
                    ChangeAt("return Transform(value);"),
                    ChangeAt("return base.Transform(value);"),
                ]));

        Assert.True(response.IsComplete);
        Assert.Equal(6, response.ResolvedChanges.Count);
        Assert.All(response.ResolvedChanges, change => Assert.Equal(TestImpactChangeShape.BodyOnly, change.ChangeShape));
        Assert.Contains(
            response.RequiredSelections.SelectMany(group => group.Selectors),
            selector => selector.Contains("Target_typed_initializer_runs_on_construction", StringComparison.Ordinal));
        Assert.Contains(
            response.RequiredSelections.SelectMany(group => group.Selectors),
            selector => selector.Contains("Inherited_initializer_runs_on_implicit_derived_construction", StringComparison.Ordinal));
        Assert.Contains(
            response.RequiredSelections.SelectMany(group => group.Selectors),
            selector => selector.Contains("Indexer_access_is_bound", StringComparison.Ordinal));
        Assert.Contains(
            response.RequiredSelections.SelectMany(group => group.Selectors),
            selector => selector.Contains("Static_initializer_runs_before_static_member", StringComparison.Ordinal));
        Assert.Contains(
            response.RequiredSelections.SelectMany(group => group.Selectors),
            selector => selector.Contains("Interface_dispatch_is_bound", StringComparison.Ordinal));
        Assert.Contains(
            response.RequiredSelections.SelectMany(group => group.Selectors),
            selector => selector.Contains("Override_dispatch_is_bound", StringComparison.Ordinal));
        var reasons = response.RequiredSelections.SelectMany(group => group.RepresentativeReasons).ToArray();
        Assert.Contains(reasons, reason => reason.ChangedSymbol.Contains("Dependency.Dependency", StringComparison.Ordinal)
            && reason.TestFullyQualifiedName.Contains("Target_typed_initializer_runs_on_construction", StringComparison.Ordinal));
        Assert.Contains(reasons, reason => reason.ChangedSymbol.Contains("Dependency.Dependency", StringComparison.Ordinal)
            && reason.TestFullyQualifiedName.Contains("Inherited_initializer_runs_on_implicit_derived_construction", StringComparison.Ordinal)
            && reason.Steps.Any(step => step.Kind == TestImpactRelationshipKind.InitializerActivation));
        Assert.Contains(reasons, reason => reason.ChangedSymbol.Contains("BaseConsumer.BaseConsumer", StringComparison.Ordinal)
            && reason.TestFullyQualifiedName.Contains("Target_typed_initializer_runs_on_construction", StringComparison.Ordinal));
        Assert.Contains(reasons, reason => reason.ChangedSymbol.Contains("this[int]", StringComparison.Ordinal)
            && reason.TestFullyQualifiedName.Contains("Indexer_access_is_bound", StringComparison.Ordinal));
        Assert.Contains(reasons, reason => reason.ChangedSymbol.Contains("StaticInitializerHelper.Create", StringComparison.Ordinal)
            && reason.TestFullyQualifiedName.Contains("Static_initializer_runs_before_static_member", StringComparison.Ordinal));
        Assert.Contains(
            reasons.SelectMany(reason => reason.Steps),
            step => step.Kind == TestImpactRelationshipKind.InterfaceDispatch);
        Assert.Contains(
            reasons.SelectMany(reason => reason.Steps),
            step => step.Kind == TestImpactRelationshipKind.OverrideDispatch);
        Assert.Equal(TestImpactFallbackKind.None, response.FallbackKind);

        ChangedCodeInput ChangeAt(string marker) {
            var index = Array.FindIndex(lines, line => line.Contains(marker, StringComparison.Ordinal));
            Assert.True(index >= 0, $"Fixture marker '{marker}' was not found.");
            return new ChangedCodeInput(
                sourcePath,
                [new ChangedLineRange(index + 1, index + 1)],
                ChangeBehaviorIntent.Unknown);
        }
    }

    [Fact]
    public async Task Live_analysis_promotes_detected_dynamic_dispatch_to_explicit_suite_fallback() {
        await TestImpactFixtureHost.EnsurePreparedAsync();
        var service = new TestImpactAnalysisService(
            new MsBuildWorkspaceLoader(
                new AnalysisRequestNormalizer(),
                new ProjectFileInventoryReader()),
            new TestImpactSemanticGraphBuilder(),
            new ChangedCodeResolver(),
            new ReverseImpactGraphBuilder(),
            new ImpactedTestSelector());

        var response = await service.AnalyzeAsync(
            new TestImpactQuery(
                TestImpactFixtureHost.GetFixtureRoot(),
                [new TestWorkspaceInput(TestImpactFixtureHost.GetHazardSolutionPath(), "Hazard")],
                [new ChangedCodeInput(
                    TestImpactFixtureHost.GetProductSourcePath(),
                    [new ChangedLineRange(5, 5)],
                    ChangeBehaviorIntent.Unknown)]));

        Assert.False(response.IsComplete);
        Assert.Equal(TestImpactFallbackKind.AllSuppliedSuites, response.FallbackKind);
        Assert.Equal(TestSelectionScopeKind.AllSuppliedSuites, Assert.Single(response.RequiredSelections).ScopeKind);
        Assert.Contains(response.Diagnostics, diagnostic => diagnostic.Code == "TIA1006");
        Assert.Contains(response.Diagnostics, diagnostic => diagnostic.Code == "TIA3004");
    }
}
