using CanDoItAll.CodeAnalytics.Abstractions;
using CanDoItAll.CodeAnalytics.Abstractions.Queries;
using CanDoItAll.CodeAnalytics.Abstractions.Responses;
using CanDoItAll.CodeAnalytics.Domain.TestImpact;
using CanDoItAll.CodeAnalytics.Tests.Support;
using CanDoItAll.CodeAnalytics.Web.Components.Pages;
using CanDoItAll.CodeAnalytics.Web.Components.Shared;
using CanDoItAll.CodeAnalytics.Web.State;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace CanDoItAll.CodeAnalytics.Tests.Web;

public sealed partial class WebUiFacts {
    [Fact]
    public async Task Test_impact_lab_route_renders_explicit_change_and_workspace_inputs() {
        using var output = new TemporaryDirectoryScope();
        using var factory = new CodeAnalyticsWebFactory(output.Path, FixturePaths.GetFixtureSolutionPath());
        using var client = factory.CreateClient();

        var html = await client.GetStringAsync("/test-impact-lab");

        Assert.Contains("Test Impact Lab", html, StringComparison.Ordinal);
        Assert.Contains("Repository root", html, StringComparison.Ordinal);
        Assert.Contains("Primary solution or project", html, StringComparison.Ordinal);
        Assert.Contains("Test solutions or projects", html, StringComparison.Ordinal);
        Assert.Contains("Changed source paths and ranges", html, StringComparison.Ordinal);
        Assert.Contains("Implementation-only; observable behavior preserved", html, StringComparison.Ordinal);
        Assert.Contains("No impact request yet", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Test_impact_lab_prerender_defers_expensive_analysis_until_interactive_render() {
        using var output = new TemporaryDirectoryScope();
        var impactService = new StubTestImpactAnalysisService(CreateTestImpactResponse());
        using var factory = new CodeAnalyticsWebFactory(output.Path, FixturePaths.GetFixtureSolutionPath(), impactService);
        using var client = factory.CreateClient();
        var route = "/test-impact-lab"
            + $"?repositoryRoot={Uri.EscapeDataString("C:\\repo")}"
            + $"&primaryWorkspace={Uri.EscapeDataString("C:\\repo\\Product.slnx")}"
            + $"&testWorkspaces={Uri.EscapeDataString("tests/Solutions/Product.Tests.Unit.slnx")}"
            + $"&changedPaths={Uri.EscapeDataString("src/Orders/OrderCalculator.cs|42-67,91")}"
            + "&intent=BehaviorPreservingImplementation";

        var html = await client.GetStringAsync(route);

        Assert.Contains("Analyzing impacted tests", html, StringComparison.Ordinal);
        Assert.Contains("This request runs once", html, StringComparison.Ordinal);
        Assert.Equal(0, impactService.CallCount);
        Assert.Null(impactService.LastQuery);
    }

    [Fact]
    public async Task Test_impact_lab_interactive_request_runs_once_and_retains_selection_evidence() {
        var response = CreateTestImpactResponse();
        var impactService = new StubTestImpactAnalysisService(response);
        using var component = new TestableTestImpactLab(impactService);
        component.ApplyRequest(
            "C:\\repo",
            "C:\\repo\\Product.slnx",
            "tests/Solutions/Product.Tests.Unit.slnx",
            "src/Orders/OrderCalculator.cs|42-67,91",
            ChangeBehaviorIntent.BehaviorPreservingImplementation);

        component.ApplyParameters();
        var firstRun = await component.RunPendingAnalysisAsync();
        var duplicateRun = await component.RunPendingAnalysisAsync();

        Assert.True(firstRun);
        Assert.False(duplicateRun);
        Assert.False(component.AnalysisIsPending);
        Assert.Same(response, component.Response);
        Assert.Equal(1, impactService.CallCount);
        Assert.NotNull(impactService.LastQuery);
        Assert.Equal(ChangeBehaviorIntent.BehaviorPreservingImplementation, impactService.LastQuery!.Changes[0].BehaviorIntent);
        Assert.Equal([new ChangedLineRange(42, 67), new ChangedLineRange(91, 91)], impactService.LastQuery.Changes[0].LineRanges);
        Assert.Single(impactService.LastQuery.TestWorkspaces);
        Assert.Equal("tests/Solutions/Product.Tests.Unit.slnx", impactService.LastQuery.TestWorkspaces[0].Path);
        Assert.Single(component.Response!.RequiredSelections);
        Assert.Single(component.Response.ConditionalSelections);
        Assert.Single(component.Response.ContainmentOpportunities);
        Assert.Contains("The public contract changes.", component.Response.ContainmentOpportunities[0].PromotionTriggers);
    }

    [Fact]
    public async Task Test_impact_selection_distinguishes_impacted_and_selector_run_counts() {
        using var output = new TemporaryDirectoryScope();
        using var factory = new CodeAnalyticsWebFactory(output.Path, FixturePaths.GetFixtureSolutionPath());
        using var scope = factory.Services.CreateScope();
        await using var renderer = new HtmlRenderer(scope.ServiceProvider, NullLoggerFactory.Instance);
        var selection = CreateTestImpactResponse().RequiredSelections[0] with {
            ImpactedSourceTestCount = 2,
            SelectedSourceTestCount = 7,
            AdditionalSourceTestCount = 5,
        };

        var html = await renderer.Dispatcher.InvokeAsync(async () => {
            var rendered = await renderer.RenderComponentAsync<TestImpactSelectionList>(
                ParameterView.FromDictionary(new Dictionary<string, object?> {
                    [nameof(TestImpactSelectionList.Selections)] = new[] { selection },
                }));
            return rendered.ToHtmlString();
        });

        Assert.Contains("2 impacted source test(s); selector runs 7 source test(s)", html, StringComparison.Ordinal);
        Assert.Contains("5 additional test(s) included by selector scope", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Test_impact_all_suites_scope_points_to_workspace_health_instead_of_an_empty_path() {
        using var output = new TemporaryDirectoryScope();
        using var factory = new CodeAnalyticsWebFactory(output.Path, FixturePaths.GetFixtureSolutionPath());
        using var scope = factory.Services.CreateScope();
        await using var renderer = new HtmlRenderer(scope.ServiceProvider, NullLoggerFactory.Instance);
        var selection = CreateTestImpactResponse().RequiredSelections[0] with {
            SuiteName = "All supplied suites",
            WorkspacePath = string.Empty,
            ProjectName = "All test projects",
            ProjectPath = string.Empty,
            ScopeKind = TestSelectionScopeKind.AllSuppliedSuites,
            Selectors = [],
        };

        var html = await renderer.Dispatcher.InvokeAsync(async () => {
            var rendered = await renderer.RenderComponentAsync<TestImpactSelectionList>(
                ParameterView.FromDictionary(new Dictionary<string, object?> {
                    [nameof(TestImpactSelectionList.Selections)] = new[] { selection },
                }));
            return rendered.ToHtmlString();
        });

        Assert.Contains("Run every supplied workspace listed in workspace health.", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Test_impact_lab_rejects_non_positive_changed_lines_before_analysis() {
        using var output = new TemporaryDirectoryScope();
        var impactService = new StubTestImpactAnalysisService(CreateTestImpactResponse());
        using var factory = new CodeAnalyticsWebFactory(output.Path, FixturePaths.GetFixtureSolutionPath(), impactService);
        using var client = factory.CreateClient();
        var changedPath = Uri.EscapeDataString("src/Orders/OrderCalculator.cs|0");

        var html = await client.GetStringAsync($"/test-impact-lab?changedPaths={changedPath}");

        Assert.Contains("Use one-based ranges", html, StringComparison.Ordinal);
        Assert.Equal(0, impactService.CallCount);
        Assert.Null(impactService.LastQuery);
    }

    private static TestImpactResponse CreateTestImpactResponse() {
        const string unitWorkspace = "tests/Solutions/Product.Tests.Unit.slnx";
        const string integrationWorkspace = "tests/Solutions/Product.Tests.Integration.slnx";
        const string changedSymbol = "Product.Orders.OrderCalculator.Calculate(int)";
        const string sourcePath = "src/Orders/OrderCalculator.cs";
        const string unitTest = "Product.Tests.Unit.OrderCalculatorTests.Calculate_formats_order";
        const string integrationTest = "Product.Tests.Integration.OrderFlowTests.Place_order";
        var resolvedChange = new ResolvedChangedCode(
            0,
            unitWorkspace,
            sourcePath,
            [new ChangedLineSpan(42, 67), new ChangedLineSpan(91, 91)],
            "M:Product.Orders.OrderCalculator.Calculate(System.Int32)",
            "OrderCalculator.Calculate",
            "Product",
            "src/Product/Product.csproj",
            TestImpactChangeShape.BodyOnly,
            false,
            ChangeBehaviorIntent.BehaviorPreservingImplementation);
        var requiredReason = new TestImpactReasonPath(changedSymbol, unitTest, []);
        var conditionalReason = new TestImpactReasonPath(changedSymbol, integrationTest, []);
        var required = new TestSelectionGroup(
            "Product.Tests.Unit",
            unitWorkspace,
            "Product.Tests.Unit",
            "tests/Unit/Product.Tests.Unit.csproj",
            TestSelectionScopeKind.FullyQualifiedName,
            [$"FullyQualifiedName={unitTest}"],
            1,
            1,
            0,
            [requiredReason]);
        var conditional = new TestSelectionGroup(
            "Product.Tests.Integration",
            integrationWorkspace,
            "Product.Tests.Integration",
            "tests/Integration/Product.Tests.Integration.csproj",
            TestSelectionScopeKind.FullyQualifiedName,
            [$"FullyQualifiedName={integrationTest}"],
            1,
            1,
            0,
            [conditionalReason]);
        var opportunity = new TestContainmentOpportunity(
            changedSymbol,
            sourcePath,
            1,
            1,
            true,
            "Direct unit ownership contains behavior-preserving helper fan-out.",
            ["The public contract changes.", "A required owner test fails."]);
        var health = new TestImpactWorkspaceHealth(
            "Product.Tests.Unit",
            unitWorkspace,
            2,
            1,
            true,
            []);

        return new TestImpactResponse(
            true,
            TestImpactConfidence.Medium,
            [resolvedChange],
            [required],
            [conditional],
            [opportunity],
            [health],
            TestImpactFallbackKind.None,
            null,
            []);
    }

    private sealed class TestableTestImpactLab : TestImpactLab {
        public TestableTestImpactLab(ITestImpactAnalysisService testImpactAnalysisService) {
            WebSettings = new CodeAnalyticsWebSettings("C:\\repo\\Product.slnx", "C:\\repo\\output");
            TestImpactAnalysisService = testImpactAnalysisService;
            Logger = NullLogger<TestImpactLab>.Instance;
        }

        public TestImpactResponse? Response => AnalysisResponse;

        public bool AnalysisIsPending => IsAnalyzing;

        public void ApplyRequest(
            string repositoryRoot,
            string primaryWorkspace,
            string testWorkspaces,
            string changedPaths,
            ChangeBehaviorIntent intent) {
            RepositoryRoot = repositoryRoot;
            PrimaryWorkspace = primaryWorkspace;
            TestWorkspaces = testWorkspaces;
            ChangedPaths = changedPaths;
            Intent = intent.ToString();
        }

        public void ApplyParameters() {
            base.OnParametersSet();
        }

        public Task<bool> RunPendingAnalysisAsync() {
            return AnalyzePendingRequestAsync();
        }
    }

    private sealed class StubTestImpactAnalysisService(TestImpactResponse response) : ITestImpactAnalysisService {
        private int _callCount;

        public TestImpactQuery? LastQuery { get; private set; }

        public int CallCount => Volatile.Read(ref _callCount);

        public Task<TestImpactResponse> AnalyzeAsync(
            TestImpactQuery query,
            CancellationToken cancellationToken = default) {
            LastQuery = query;
            Interlocked.Increment(ref _callCount);
            return Task.FromResult(response);
        }
    }
}
