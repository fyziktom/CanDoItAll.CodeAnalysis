using CanDoItAll.CodeAnalytics.Domain.Snapshot;
using CanDoItAll.CodeAnalytics.Tests.Support;
using CanDoItAll.CodeAnalytics.Workspace.Inventory;
using CanDoItAll.CodeAnalytics.Workspace.Loading;
using CanDoItAll.CodeAnalytics.Workspace.Normalization;

namespace CanDoItAll.CodeAnalytics.Tests.Integration;

[Collection(nameof(FixtureSolutionHost))]
public sealed class SolutionInventoryFacts {
    [Fact]
    public async Task Cancelled_workspace_load_propagates_cancellation() {
        var loader = new MsBuildWorkspaceLoader(new AnalysisRequestNormalizer(), new ProjectFileInventoryReader());
        var request = new AnalysisRequest(FixturePaths.GetFixtureSolutionPath(), [], [], true, true, true, true, true);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => loader.LoadAsync(request, new CancellationToken(true)));
    }

    [Fact]
    public async Task SolutionInventory_is_deterministic_and_reports_invalid_paths() {
        await FixtureSolutionHost.EnsurePreparedAsync();
        var loader = new MsBuildWorkspaceLoader(new AnalysisRequestNormalizer(), new ProjectFileInventoryReader());

        using var first = await loader.LoadAsync(new AnalysisRequest(FixturePaths.GetFixtureSolutionPath(), [], [], true, true, true, true, true));
        using var second = await loader.LoadAsync(new AnalysisRequest(FixturePaths.GetFixtureSolutionPath(), [], [], true, true, true, true, true));
        using var invalid = await loader.LoadAsync(new AnalysisRequest("missing.slnx", [], [], true, true, true, true, true));

        Assert.Equal(first.Projects.Select(project => project.Name), second.Projects.Select(project => project.Name));
        Assert.Contains(invalid.Diagnostics, diagnostic => diagnostic.Code == "WS0001");
    }
}
