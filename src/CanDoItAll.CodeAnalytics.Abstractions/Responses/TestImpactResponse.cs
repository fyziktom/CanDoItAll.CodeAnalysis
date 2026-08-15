using CanDoItAll.CodeAnalytics.Domain.TestImpact;

namespace CanDoItAll.CodeAnalytics.Abstractions.Responses;

public sealed record TestImpactResponse(
    bool IsComplete,
    TestImpactConfidence Confidence,
    IReadOnlyList<ResolvedChangedCode> ResolvedChanges,
    IReadOnlyList<TestSelectionGroup> RequiredSelections,
    IReadOnlyList<TestSelectionGroup> ConditionalSelections,
    IReadOnlyList<TestContainmentOpportunity> ContainmentOpportunities,
    IReadOnlyList<TestImpactWorkspaceHealth> WorkspaceHealth,
    TestImpactFallbackKind FallbackKind,
    string? FallbackReason,
    IReadOnlyList<TestImpactDiagnostic> Diagnostics);
