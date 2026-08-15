using CanDoItAll.CodeAnalytics.Domain.TestImpact;

namespace CanDoItAll.CodeAnalytics.Abstractions.Queries;

public sealed record TestImpactQuery(
    string RepositoryRootPath,
    IReadOnlyList<TestWorkspaceInput> TestWorkspaces,
    IReadOnlyList<ChangedCodeInput> Changes,
    int MaxVisitedMembers = 5000,
    int MaxSelectors = 30,
    int MaxReasonPaths = 12);

public sealed record TestWorkspaceInput(
    string Path,
    string? Name = null);

public sealed record ChangedCodeInput(
    string Path,
    IReadOnlyList<ChangedLineRange> LineRanges,
    ChangeBehaviorIntent BehaviorIntent = ChangeBehaviorIntent.Unknown);

public sealed record ChangedLineRange(
    int StartLine,
    int EndLine);
