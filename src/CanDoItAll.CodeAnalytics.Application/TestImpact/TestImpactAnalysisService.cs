using CanDoItAll.CodeAnalytics.Abstractions;
using CanDoItAll.CodeAnalytics.Abstractions.Queries;
using CanDoItAll.CodeAnalytics.Abstractions.Responses;
using CanDoItAll.CodeAnalytics.Analysis.TestImpact;
using CanDoItAll.CodeAnalytics.Domain.Snapshot;
using CanDoItAll.CodeAnalytics.Domain.TestImpact;
using CanDoItAll.CodeAnalytics.Facts.TestImpact;
using CanDoItAll.CodeAnalytics.Workspace.Loading;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace CanDoItAll.CodeAnalytics.Application.TestImpact;

public sealed class TestImpactAnalysisService : ITestImpactAnalysisService {
    private readonly MsBuildWorkspaceLoader _workspaceLoader;
    private readonly TestImpactSemanticGraphBuilder _semanticGraphBuilder;
    private readonly ChangedCodeResolver _changedCodeResolver;
    private readonly ReverseImpactGraphBuilder _reverseImpactGraphBuilder;
    private readonly ImpactedTestSelector _selector;
    private readonly ILogger<TestImpactAnalysisService> _logger;

    public TestImpactAnalysisService(
        MsBuildWorkspaceLoader workspaceLoader,
        TestImpactSemanticGraphBuilder semanticGraphBuilder,
        ChangedCodeResolver changedCodeResolver,
        ReverseImpactGraphBuilder reverseImpactGraphBuilder,
        ImpactedTestSelector selector,
        ILogger<TestImpactAnalysisService>? logger = null) {
        _workspaceLoader = workspaceLoader;
        _semanticGraphBuilder = semanticGraphBuilder;
        _changedCodeResolver = changedCodeResolver;
        _reverseImpactGraphBuilder = reverseImpactGraphBuilder;
        _selector = selector;
        _logger = logger ?? NullLogger<TestImpactAnalysisService>.Instance;
    }

    public async Task<TestImpactResponse> AnalyzeAsync(
        TestImpactQuery query,
        CancellationToken cancellationToken = default) {
        ArgumentNullException.ThrowIfNull(query);
        var repositoryRootPath = NormalizeRepositoryRoot(query.RepositoryRootPath);
        var workspaces = NormalizeWorkspaces(query.TestWorkspaces, repositoryRootPath);
        var changes = NormalizeChanges(query.Changes, repositoryRootPath);
        ValidateLimits(query);

        List<TestImpactGraphResult> graphResults = [];
        foreach (var workspaceInput in workspaces) {
            cancellationToken.ThrowIfCancellationRequested();
            var suiteName = string.IsNullOrWhiteSpace(workspaceInput.Name)
                ? Path.GetFileNameWithoutExtension(workspaceInput.Path)
                : workspaceInput.Name.Trim();
            var request = new AnalysisRequest(
                workspaceInput.Path,
                [],
                [],
                false,
                false,
                false,
                false,
                false);

            _logger.LogInformation(
                "Analyzing live test impact for suite {SuiteName} at {WorkspacePath}.",
                suiteName,
                workspaceInput.Path);
            using var workspace = await _workspaceLoader.LoadAsync(request, cancellationToken);
            var graph = await _semanticGraphBuilder.BuildAsync(workspace, suiteName, cancellationToken);
            var resolved = _changedCodeResolver.Resolve(graph, changes);
            graphResults.Add(_reverseImpactGraphBuilder.Build(graph, resolved, query.MaxVisitedMembers));
        }

        var decision = _selector.Select(
            graphResults,
            changes.Count,
            query.MaxSelectors,
            query.MaxReasonPaths);
        var allResolvedChanges = graphResults
            .SelectMany(result => result.ResolvedChanges)
            .ToArray();
        var resolvedChangeIndexes = allResolvedChanges
            .Where(change => change.IsResolved)
            .Select(change => change.ChangeIndex)
            .ToHashSet();
        var compactChanges = allResolvedChanges
            .Where(change => change.IsResolved || !resolvedChangeIndexes.Contains(change.ChangeIndex))
            .DistinctBy(change => (
                change.ChangeIndex,
                change.SymbolKey,
                change.ChangeShape,
                change.ProjectPath,
                string.Join(';', change.LineRanges.Select(range => $"{range.StartLine}-{range.EndLine}"))))
            .OrderBy(change => change.ChangeIndex)
            .ThenBy(change => change.SymbolDisplayName, StringComparer.Ordinal)
            .ToArray();
        var health = graphResults
            .Select(result => result.WorkspaceHealth)
            .ToArray();

        return new TestImpactResponse(
            decision.IsComplete,
            decision.Confidence,
            compactChanges,
            decision.RequiredSelections,
            decision.ConditionalSelections,
            decision.ContainmentOpportunities,
            health,
            decision.FallbackKind,
            decision.FallbackReason,
            decision.Diagnostics);
    }

    private static string NormalizeRepositoryRoot(string repositoryRootPath) {
        ArgumentException.ThrowIfNullOrWhiteSpace(repositoryRootPath);
        var fullPath = Path.GetFullPath(repositoryRootPath);
        if (!Directory.Exists(fullPath)) {
            throw new DirectoryNotFoundException($"Repository root '{fullPath}' was not found.");
        }

        return fullPath;
    }

    private static IReadOnlyList<TestWorkspaceInput> NormalizeWorkspaces(
        IReadOnlyList<TestWorkspaceInput> workspaces,
        string repositoryRootPath) {
        ArgumentNullException.ThrowIfNull(workspaces);
        if (workspaces.Count == 0) {
            throw new ArgumentException("At least one test .sln, .slnx, or .csproj workspace is required.", nameof(workspaces));
        }

        return workspaces
            .Select(workspace => {
                ArgumentException.ThrowIfNullOrWhiteSpace(workspace.Path);
                var fullPath = ResolvePath(workspace.Path, repositoryRootPath);
                var extension = Path.GetExtension(fullPath);
                if (!string.Equals(extension, ".sln", StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(extension, ".slnx", StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(extension, ".csproj", StringComparison.OrdinalIgnoreCase)) {
                    throw new ArgumentException($"Test workspace '{fullPath}' must be a .sln, .slnx, or .csproj file.", nameof(workspaces));
                }

                return new TestWorkspaceInput(fullPath, workspace.Name);
            })
            .DistinctBy(workspace => workspace.Path, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    private static IReadOnlyList<TestImpactChangeSeed> NormalizeChanges(
        IReadOnlyList<ChangedCodeInput> changes,
        string repositoryRootPath) {
        ArgumentNullException.ThrowIfNull(changes);
        if (changes.Count == 0) {
            throw new ArgumentException("At least one actual changed source input is required.", nameof(changes));
        }

        return changes
            .Select((change, index) => {
                ArgumentException.ThrowIfNullOrWhiteSpace(change.Path);
                var ranges = change.LineRanges
                    .Select(range => {
                        if (range.StartLine < 1 || range.EndLine < range.StartLine) {
                            throw new ArgumentException(
                                $"Changed lines for '{change.Path}' must be one-based inclusive ranges.",
                                nameof(changes));
                        }

                        return new ChangedLineSpan(range.StartLine, range.EndLine);
                    })
                    .Distinct()
                    .OrderBy(range => range.StartLine)
                    .ThenBy(range => range.EndLine)
                    .ToArray();
                return new TestImpactChangeSeed(
                    index,
                    ResolvePath(change.Path, repositoryRootPath),
                    ranges,
                    change.BehaviorIntent);
            })
            .ToArray();
    }

    private static void ValidateLimits(TestImpactQuery query) {
        ArgumentOutOfRangeException.ThrowIfLessThan(query.MaxVisitedMembers, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(query.MaxSelectors, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(query.MaxReasonPaths, 1);
    }

    private static string ResolvePath(string path, string repositoryRootPath) {
        return Path.GetFullPath(
            Path.IsPathRooted(path)
                ? path
                : Path.Combine(repositoryRootPath, path));
    }
}
