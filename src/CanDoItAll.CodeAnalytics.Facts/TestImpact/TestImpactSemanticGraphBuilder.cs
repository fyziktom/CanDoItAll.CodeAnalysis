using CanDoItAll.CodeAnalytics.Domain.TestImpact;
using CanDoItAll.CodeAnalytics.Workspace.Loading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using static CanDoItAll.CodeAnalytics.Facts.TestImpact.TestImpactSymbolUtilities;

namespace CanDoItAll.CodeAnalytics.Facts.TestImpact;

public sealed class TestImpactSemanticGraphBuilder {
    public async Task<TestImpactSemanticGraph> BuildAsync(
        WorkspaceLoadResult workspace,
        string suiteName,
        CancellationToken cancellationToken = default) {
        var declarations = new Dictionary<string, TestImpactDeclarationFact>(StringComparer.Ordinal);
        var tests = new Dictionary<string, TestMethodFact>(StringComparer.OrdinalIgnoreCase);
        var edges = new Dictionary<(string From, string To, TestImpactRelationshipKind Kind), TestImpactEdge>();
        var sourceSymbols = new Dictionary<string, ISymbol>(StringComparer.Ordinal);
        var sourceTypes = new Dictionary<string, INamedTypeSymbol>(StringComparer.Ordinal);
        var initializerSymbols = new Dictionary<string, ISymbol>(StringComparer.Ordinal);
        var diagnostics = workspace.Diagnostics
            .Select(diagnostic => new TestImpactDiagnostic(diagnostic.Code, diagnostic.Message))
            .ToList();
        var hasWorkspaceLoadFailure = workspace.Diagnostics.Any(diagnostic => string.Equals(
            diagnostic.Code,
            "WS0002",
            StringComparison.Ordinal));
        var hasUnsupportedLanguage = workspace.RoslynSolution?.Projects.Any(project => !string.Equals(
            project.Language,
            LanguageNames.CSharp,
            StringComparison.Ordinal)) == true;
        var isHealthy = !workspace.HasBlockingErrors
            && !hasWorkspaceLoadFailure
            && !hasUnsupportedLanguage;
        var hasUnresolvedRelationships = false;

        if (hasWorkspaceLoadFailure) {
            diagnostics.Add(new TestImpactDiagnostic(
                "TIA1004",
                "MSBuild reported a partial workspace-load failure. Test impact cannot claim complete suite coverage."));
        }
        if (hasUnsupportedLanguage) {
            diagnostics.Add(new TestImpactDiagnostic(
                "TIA1005",
                "The supplied workspace contains non-C# projects. This analyzer cannot claim complete test coverage for them."));
        }

        foreach (var projectContext in workspace.ProjectContexts
                     .OrderBy(context => context.Project.FilePath, StringComparer.OrdinalIgnoreCase)) {
            cancellationToken.ThrowIfCancellationRequested();
            var compilation = await projectContext.Project.GetCompilationAsync(cancellationToken);
            if (compilation is null) {
                diagnostics.Add(new TestImpactDiagnostic(
                    "TIA1001",
                    $"Compilation was unavailable for project '{projectContext.Project.Name}'."));
                isHealthy = false;
                continue;
            }

            var compilationErrors = compilation.GetDiagnostics(cancellationToken)
                .Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)
                .Take(5)
                .ToArray();
            if (compilationErrors.Length > 0) {
                isHealthy = false;
                diagnostics.AddRange(compilationErrors.Select(diagnostic => new TestImpactDiagnostic(
                    "TIA1002",
                    $"{projectContext.Project.Name}: {diagnostic.GetMessage()}")));
            }

            foreach (var document in projectContext.Project.Documents
                         .Where(document => document.SupportsSyntaxTree && !string.IsNullOrWhiteSpace(document.FilePath))
                         .OrderBy(document => document.FilePath, StringComparer.OrdinalIgnoreCase)) {
                cancellationToken.ThrowIfCancellationRequested();
                var root = await document.GetSyntaxRootAsync(cancellationToken);
                if (root is null) {
                    continue;
                }

                var semanticModel = compilation.GetSemanticModel(root.SyntaxTree);
                foreach (var declaration in root.DescendantNodes().OfType<MemberDeclarationSyntax>()) {
                    if (semanticModel.GetDeclaredSymbol(declaration) is INamedTypeSymbol namedType
                        && TryGetSymbolKey(namedType, out var typeKey)) {
                        sourceTypes.TryAdd(typeKey, namedType);
                    }

                    var declaredSymbols = GetDeclaredMemberSymbols(declaration, semanticModel).ToArray();
                    if (declaredSymbols.Length == 0) {
                        continue;
                    }

                    var operationCollection = TestImpactOperationCollector.Collect(declaration, semanticModel);
                    if (operationCollection.Hazards.Count > 0) {
                        hasUnresolvedRelationships = true;
                        var location = declaration.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
                        diagnostics.AddRange(operationCollection.Hazards.Select(hazard => new TestImpactDiagnostic(
                            "TIA1006",
                            $"{document.FilePath}:{location}: {hazard}")));
                    }

                    foreach (var sourceSymbol in declaredSymbols) {
                        if (!TryGetSymbolKey(sourceSymbol, out var sourceKey)) {
                            continue;
                        }

                        var sourceDisplayName = GetDisplayName(sourceSymbol);
                        var sourcePath = Path.GetFullPath(document.FilePath!);
                        var projectPath = Path.GetFullPath(projectContext.Project.FilePath!);
                        declarations.TryAdd(
                            sourceKey,
                            CreateDeclarationFact(
                                sourceKey,
                                sourceDisplayName,
                                projectContext.Project.Name,
                                projectPath,
                                sourcePath,
                                declaration,
                                sourceSymbol));
                        sourceSymbols.TryAdd(sourceKey, sourceSymbol);
                        if (operationCollection.IsInitializer) {
                            initializerSymbols.TryAdd(sourceKey, sourceSymbol);
                        }

                        if (sourceSymbol is IMethodSymbol method && IsTestMethod(method)) {
                            var fullyQualifiedName = $"{method.ContainingType.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat)}.{method.Name}";
                            var testKey = $"{projectPath}|{fullyQualifiedName}";
                            var line = declaration.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
                            tests.TryAdd(
                                testKey,
                                new TestMethodFact(
                                    testKey,
                                    sourceKey,
                                    suiteName,
                                    workspace.Request.SolutionPath,
                                    projectContext.Project.Name,
                                    projectPath,
                                    method.ContainingNamespace.IsGlobalNamespace
                                        ? string.Empty
                                        : method.ContainingNamespace.ToDisplayString(),
                                    method.ContainingType.Name,
                                    fullyQualifiedName,
                                    sourcePath,
                                    line));
                        }

                        foreach (var target in operationCollection.Targets) {
                            if (!TryGetSymbolKey(target.Symbol, out var targetKey)
                                || string.Equals(sourceKey, targetKey, StringComparison.Ordinal)) {
                                continue;
                            }

                            AddEdge(
                                edges,
                                new TestImpactEdge(
                                    sourceKey,
                                    targetKey,
                                    target.Kind,
                                    sourceDisplayName,
                                    GetDisplayName(target.Symbol)));
                        }
                    }
                }
            }
        }

        AddInitializerActivationEdges(sourceSymbols, sourceTypes.Values.ToArray(), initializerSymbols, edges);
        AddDispatchEdges(sourceSymbols, edges);

        if (tests.Count == 0) {
            isHealthy = false;
            diagnostics.Add(new TestImpactDiagnostic(
                "TIA1003",
                $"No supported source test methods were discovered in '{workspace.Request.SolutionPath}'."));
        }

        var healthDiagnostics = diagnostics
            .Select(diagnostic => $"{diagnostic.Code}: {diagnostic.Message}")
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        var health = new TestImpactWorkspaceHealth(
            suiteName,
            workspace.Request.SolutionPath,
            workspace.ProjectContexts.Count,
            tests.Count,
            isHealthy,
            healthDiagnostics);

        return new TestImpactSemanticGraph(
            suiteName,
            workspace.Request.SolutionPath,
            declarations.Values
                .OrderBy(declaration => declaration.SourcePath, StringComparer.OrdinalIgnoreCase)
                .ThenBy(declaration => declaration.StartLine)
                .ToArray(),
            tests.Values
                .OrderBy(test => test.ProjectPath, StringComparer.OrdinalIgnoreCase)
                .ThenBy(test => test.FullyQualifiedName, StringComparer.Ordinal)
                .ToArray(),
            edges.Values
                .OrderBy(edge => edge.FromSymbolKey, StringComparer.Ordinal)
                .ThenBy(edge => edge.ToSymbolKey, StringComparer.Ordinal)
                .ThenBy(edge => edge.Kind)
                .ToArray(),
            health,
            diagnostics
                .DistinctBy(diagnostic => (diagnostic.Code, diagnostic.Message))
                .ToArray(),
            hasUnresolvedRelationships);
    }

    private static IEnumerable<ISymbol> GetDeclaredMemberSymbols(
        MemberDeclarationSyntax declaration,
        SemanticModel semanticModel) {
        switch (declaration) {
            case FieldDeclarationSyntax field:
                foreach (var variable in field.Declaration.Variables) {
                    if (semanticModel.GetDeclaredSymbol(variable) is IFieldSymbol fieldSymbol) {
                        yield return fieldSymbol;
                    }
                }
                yield break;
            case EventFieldDeclarationSyntax eventField:
                foreach (var variable in eventField.Declaration.Variables) {
                    if (semanticModel.GetDeclaredSymbol(variable) is IEventSymbol eventSymbol) {
                        yield return eventSymbol;
                    }
                }
                yield break;
        }

        var symbol = semanticModel.GetDeclaredSymbol(declaration);
        if (symbol is IMethodSymbol or IPropertySymbol or IEventSymbol) {
            yield return symbol;
        }
    }

    private static TestImpactDeclarationFact CreateDeclarationFact(
        string symbolKey,
        string displayName,
        string projectName,
        string projectPath,
        string sourcePath,
        MemberDeclarationSyntax declaration,
        ISymbol symbol) {
        var declarationLines = GetLineSpan(declaration.Span, declaration.SyntaxTree);
        var bodyLines = GetBodySpans(declaration)
            .Select(span => GetLineSpan(span, declaration.SyntaxTree))
            .ToArray();

        return new TestImpactDeclarationFact(
            symbolKey,
            displayName,
            projectName,
            projectPath,
            sourcePath,
            declarationLines.StartLine,
            declarationLines.EndLine,
            bodyLines,
            IsPublicApi(symbol));
    }

    private static IEnumerable<Microsoft.CodeAnalysis.Text.TextSpan> GetBodySpans(MemberDeclarationSyntax declaration) {
        switch (declaration) {
            case BaseMethodDeclarationSyntax method:
                if (method.Body is not null) {
                    yield return method.Body.Span;
                }
                if (method.ExpressionBody is not null) {
                    yield return method.ExpressionBody.Expression.Span;
                }
                break;
            case PropertyDeclarationSyntax property:
                if (property.ExpressionBody is not null) {
                    yield return property.ExpressionBody.Expression.Span;
                }
                if (property.AccessorList is not null) {
                    foreach (var accessor in property.AccessorList.Accessors) {
                        if (accessor.Body is not null) {
                            yield return accessor.Body.Span;
                        }
                        if (accessor.ExpressionBody is not null) {
                            yield return accessor.ExpressionBody.Expression.Span;
                        }
                    }
                }
                break;
            case IndexerDeclarationSyntax indexer:
                if (indexer.ExpressionBody is not null) {
                    yield return indexer.ExpressionBody.Expression.Span;
                }
                if (indexer.AccessorList is not null) {
                    foreach (var accessor in indexer.AccessorList.Accessors) {
                        if (accessor.Body is not null) {
                            yield return accessor.Body.Span;
                        }
                        if (accessor.ExpressionBody is not null) {
                            yield return accessor.ExpressionBody.Expression.Span;
                        }
                    }
                }
                break;
            case EventDeclarationSyntax eventDeclaration when eventDeclaration.AccessorList is not null:
                foreach (var accessor in eventDeclaration.AccessorList.Accessors) {
                    if (accessor.Body is not null) {
                        yield return accessor.Body.Span;
                    }
                    if (accessor.ExpressionBody is not null) {
                        yield return accessor.ExpressionBody.Expression.Span;
                    }
                }
                break;
        }
    }

    private static ChangedLineSpan GetLineSpan(
        Microsoft.CodeAnalysis.Text.TextSpan span,
        SyntaxTree syntaxTree) {
        var lineSpan = syntaxTree.GetLineSpan(span);
        return new ChangedLineSpan(
            lineSpan.StartLinePosition.Line + 1,
            lineSpan.EndLinePosition.Line + 1);
    }

}
