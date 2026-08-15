namespace CanDoItAll.CodeAnalytics.Domain.TestImpact;

public enum ChangeBehaviorIntent {
    Unknown,
    BehaviorChange,
    ContractOrShapeChange,
    BehaviorPreservingImplementation,
}

public enum TestImpactChangeShape {
    BodyOnly,
    ContractOrShape,
    Unresolved,
}

public enum TestImpactRelationshipKind {
    Invocation,
    ObjectCreation,
    PropertyAccess,
    FieldAccess,
    EventAccess,
    MethodReference,
    InterfaceDispatch,
    OverrideDispatch,
    InitializerActivation,
}

public enum TestImpactConfidence {
    High,
    Medium,
    Low,
}

public enum TestSelectionScopeKind {
    FullyQualifiedName,
    Class,
    Namespace,
    Project,
    Workspace,
    AllSuppliedSuites,
}

public enum TestImpactFallbackKind {
    None,
    AllSuppliedSuites,
}

public sealed record ResolvedChangedCode(
    int ChangeIndex,
    string WorkspacePath,
    string SourcePath,
    IReadOnlyList<ChangedLineSpan> LineRanges,
    string? SymbolKey,
    string? SymbolDisplayName,
    string? ProjectName,
    string? ProjectPath,
    TestImpactChangeShape ChangeShape,
    bool IsPublicApi,
    ChangeBehaviorIntent BehaviorIntent,
    string? ResolutionMessage = null) {
    public bool IsResolved => !string.IsNullOrWhiteSpace(SymbolKey);
}

public sealed record ChangedLineSpan(int StartLine, int EndLine);

public sealed record TestImpactChangeSeed(
    int ChangeIndex,
    string SourcePath,
    IReadOnlyList<ChangedLineSpan> LineRanges,
    ChangeBehaviorIntent BehaviorIntent);

public sealed record TestImpactDeclarationFact(
    string SymbolKey,
    string SymbolDisplayName,
    string ProjectName,
    string ProjectPath,
    string SourcePath,
    int StartLine,
    int EndLine,
    IReadOnlyList<ChangedLineSpan> BodyLineRanges,
    bool IsPublicApi);

public sealed record TestMethodFact(
    string TestKey,
    string SymbolKey,
    string SuiteName,
    string WorkspacePath,
    string ProjectName,
    string ProjectPath,
    string NamespaceName,
    string ClassName,
    string FullyQualifiedName,
    string SourcePath,
    int? Line);

public sealed record TestImpactEdge(
    string FromSymbolKey,
    string ToSymbolKey,
    TestImpactRelationshipKind Kind,
    string FromDisplayName,
    string ToDisplayName);

public sealed record TestImpactSemanticGraph(
    string SuiteName,
    string WorkspacePath,
    IReadOnlyList<TestImpactDeclarationFact> Declarations,
    IReadOnlyList<TestMethodFact> Tests,
    IReadOnlyList<TestImpactEdge> Edges,
    TestImpactWorkspaceHealth WorkspaceHealth,
    IReadOnlyList<TestImpactDiagnostic> Diagnostics,
    bool HasUnresolvedRelationships = false);

public sealed record TestImpactCandidate(
    TestMethodFact Test,
    ResolvedChangedCode Change,
    IReadOnlyList<TestImpactEdge> Path,
    bool IsDirect);

public sealed record TestImpactReasonPath(
    string ChangedSymbol,
    string TestFullyQualifiedName,
    IReadOnlyList<TestImpactEdge> Steps);

public sealed record TestSelectionGroup(
    string SuiteName,
    string WorkspacePath,
    string ProjectName,
    string ProjectPath,
    TestSelectionScopeKind ScopeKind,
    IReadOnlyList<string> Selectors,
    int ImpactedSourceTestCount,
    int SelectedSourceTestCount,
    int AdditionalSourceTestCount,
    IReadOnlyList<TestImpactReasonPath> RepresentativeReasons);

public sealed record TestContainmentOpportunity(
    string ChangedSymbol,
    string SourcePath,
    int DirectTestCount,
    int IndirectTestCount,
    bool Applied,
    string Explanation,
    IReadOnlyList<string> PromotionTriggers);

public sealed record TestImpactWorkspaceHealth(
    string SuiteName,
    string WorkspacePath,
    int ProjectCount,
    int SourceTestCount,
    bool IsHealthy,
    IReadOnlyList<string> Diagnostics);

public sealed record TestImpactDiagnostic(
    string Code,
    string Message);

public sealed record TestImpactGraphResult(
    IReadOnlyList<ResolvedChangedCode> ResolvedChanges,
    IReadOnlyList<TestMethodFact> Tests,
    IReadOnlyList<TestImpactCandidate> Candidates,
    TestImpactWorkspaceHealth WorkspaceHealth,
    bool TraversalBudgetExceeded,
    IReadOnlyList<TestImpactDiagnostic> Diagnostics,
    bool HasUnresolvedRelationships = false);

public sealed record TestImpactSelectionDecision(
    bool IsComplete,
    TestImpactConfidence Confidence,
    IReadOnlyList<TestSelectionGroup> RequiredSelections,
    IReadOnlyList<TestSelectionGroup> ConditionalSelections,
    IReadOnlyList<TestContainmentOpportunity> ContainmentOpportunities,
    TestImpactFallbackKind FallbackKind,
    string? FallbackReason,
    IReadOnlyList<TestImpactDiagnostic> Diagnostics);
