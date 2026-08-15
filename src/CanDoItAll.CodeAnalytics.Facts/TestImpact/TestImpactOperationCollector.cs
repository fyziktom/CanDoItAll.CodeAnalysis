using CanDoItAll.CodeAnalytics.Domain.TestImpact;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace CanDoItAll.CodeAnalytics.Facts.TestImpact;

internal static class TestImpactOperationCollector {
    public static TestImpactOperationCollection Collect(
        SyntaxNode declaration,
        SemanticModel semanticModel) {
        var operations = GetOperationRootSyntax(declaration, semanticModel)
            .Select(node => semanticModel.GetOperation(node))
            .Where(operation => operation is not null)
            .Cast<IOperation>()
            .Distinct()
            .ToArray();
        var walker = new RelationshipWalker();

        foreach (var root in operations) {
            walker.Visit(root);
        }

        return new TestImpactOperationCollection(
            walker.Targets
                .DistinctBy(target => (target.Symbol, target.Kind), TargetComparer.Instance)
                .ToArray(),
            walker.Hazards.Order(StringComparer.Ordinal).ToArray(),
            HasInitializer(declaration));
    }

    private static bool HasInitializer(SyntaxNode declaration) {
        return declaration switch {
            FieldDeclarationSyntax field => field.Declaration.Variables.Any(variable => variable.Initializer is not null),
            EventFieldDeclarationSyntax eventField => eventField.Declaration.Variables.Any(variable => variable.Initializer is not null),
            PropertyDeclarationSyntax property => property.Initializer is not null,
            _ => false,
        };
    }

    private static IEnumerable<SyntaxNode> GetOperationRootSyntax(
        SyntaxNode declaration,
        SemanticModel semanticModel) {
        if (semanticModel.GetOperation(declaration) is not null) {
            yield return declaration;
            yield break;
        }

        switch (declaration) {
            case BaseMethodDeclarationSyntax method:
                if (method is ConstructorDeclarationSyntax { Initializer: not null } constructor) {
                    yield return constructor.Initializer;
                }
                if (method.Body is not null) {
                    yield return method.Body;
                }
                if (method.ExpressionBody is not null) {
                    yield return method.ExpressionBody.Expression;
                }
                break;
            case PropertyDeclarationSyntax property:
                foreach (var node in GetPropertyOperationRoots(
                             property.AccessorList,
                             property.ExpressionBody,
                             property.Initializer)) {
                    yield return node;
                }
                break;
            case IndexerDeclarationSyntax indexer:
                foreach (var node in GetPropertyOperationRoots(
                             indexer.AccessorList,
                             indexer.ExpressionBody,
                             null)) {
                    yield return node;
                }
                break;
            case EventDeclarationSyntax eventDeclaration:
                foreach (var node in GetPropertyOperationRoots(
                             eventDeclaration.AccessorList,
                             null,
                             null)) {
                    yield return node;
                }
                break;
            case FieldDeclarationSyntax field:
                foreach (var initializer in field.Declaration.Variables
                             .Select(variable => variable.Initializer?.Value)
                             .OfType<ExpressionSyntax>()) {
                    yield return initializer;
                }
                break;
            case EventFieldDeclarationSyntax eventField:
                foreach (var initializer in eventField.Declaration.Variables
                             .Select(variable => variable.Initializer?.Value)
                             .OfType<ExpressionSyntax>()) {
                    yield return initializer;
                }
                break;
        }
    }

    private static IEnumerable<SyntaxNode> GetPropertyOperationRoots(
        AccessorListSyntax? accessorList,
        ArrowExpressionClauseSyntax? expressionBody,
        EqualsValueClauseSyntax? initializer) {
        if (expressionBody is not null) {
            yield return expressionBody.Expression;
        }
        if (initializer is not null) {
            yield return initializer.Value;
        }
        if (accessorList is null) {
            yield break;
        }

        foreach (var accessor in accessorList.Accessors) {
            if (GetSemanticBody(accessor) is { } body) {
                yield return body;
            }
        }

        static SyntaxNode? GetSemanticBody(AccessorDeclarationSyntax accessor) {
            return accessor.Body ?? (SyntaxNode?)accessor.ExpressionBody?.Expression;
        }
    }

    private static bool IsReflectionOrExpressionDispatch(IMethodSymbol method) {
        var containingType = method.ContainingType?.ToDisplayString();
        var containingNamespace = method.ContainingNamespace?.ToDisplayString();
        return containingType is "System.Type"
            or "System.Activator"
            or "System.Delegate"
            or "System.Reflection.MethodBase"
            or "System.Reflection.MethodInfo"
            or "System.Reflection.ConstructorInfo"
            or "System.Reflection.PropertyInfo"
            or "System.Reflection.FieldInfo"
            or "System.Reflection.EventInfo"
            || containingNamespace?.StartsWith("System.Reflection", StringComparison.Ordinal) == true
            || containingNamespace?.StartsWith("System.Linq.Expressions", StringComparison.Ordinal) == true;
    }

    private sealed class RelationshipWalker : OperationWalker {
        private readonly List<TestImpactOperationTarget> _targets = [];
        private readonly HashSet<string> _hazards = new(StringComparer.Ordinal);

        public IReadOnlyList<TestImpactOperationTarget> Targets => _targets;

        public IReadOnlyCollection<string> Hazards => _hazards;

        public override void VisitInvocation(IInvocationOperation operation) {
            Add(operation.TargetMethod, TestImpactRelationshipKind.Invocation);
            if (IsReflectionOrExpressionDispatch(operation.TargetMethod)) {
                _hazards.Add($"Reflection or expression dispatch through '{operation.TargetMethod.ToDisplayString()}'.");
            }
            base.VisitInvocation(operation);
        }

        public override void VisitObjectCreation(IObjectCreationOperation operation) {
            Add(operation.Constructor, TestImpactRelationshipKind.ObjectCreation);
            base.VisitObjectCreation(operation);
        }

        public override void VisitPropertyReference(IPropertyReferenceOperation operation) {
            Add(operation.Property, TestImpactRelationshipKind.PropertyAccess);
            base.VisitPropertyReference(operation);
        }

        public override void VisitFieldReference(IFieldReferenceOperation operation) {
            Add(operation.Field, TestImpactRelationshipKind.FieldAccess);
            base.VisitFieldReference(operation);
        }

        public override void VisitEventReference(IEventReferenceOperation operation) {
            Add(operation.Event, TestImpactRelationshipKind.EventAccess);
            base.VisitEventReference(operation);
        }

        public override void VisitMethodReference(IMethodReferenceOperation operation) {
            Add(operation.Method, TestImpactRelationshipKind.MethodReference);
            base.VisitMethodReference(operation);
        }

        public override void VisitConversion(IConversionOperation operation) {
            Add(operation.OperatorMethod, TestImpactRelationshipKind.Invocation);
            base.VisitConversion(operation);
        }

        public override void VisitUnaryOperator(IUnaryOperation operation) {
            Add(operation.OperatorMethod, TestImpactRelationshipKind.Invocation);
            base.VisitUnaryOperator(operation);
        }

        public override void VisitBinaryOperator(IBinaryOperation operation) {
            Add(operation.OperatorMethod, TestImpactRelationshipKind.Invocation);
            base.VisitBinaryOperator(operation);
        }

        public override void VisitIncrementOrDecrement(IIncrementOrDecrementOperation operation) {
            Add(operation.OperatorMethod, TestImpactRelationshipKind.Invocation);
            base.VisitIncrementOrDecrement(operation);
        }

        public override void VisitCompoundAssignment(ICompoundAssignmentOperation operation) {
            Add(operation.OperatorMethod, TestImpactRelationshipKind.Invocation);
            base.VisitCompoundAssignment(operation);
        }

        public override void VisitDynamicInvocation(IDynamicInvocationOperation operation) {
            _hazards.Add("Dynamic invocation cannot be bound to a complete static target set.");
            base.VisitDynamicInvocation(operation);
        }

        public override void VisitDynamicObjectCreation(IDynamicObjectCreationOperation operation) {
            _hazards.Add("Dynamic object creation cannot be bound to a complete static constructor set.");
            base.VisitDynamicObjectCreation(operation);
        }

        public override void VisitDynamicIndexerAccess(IDynamicIndexerAccessOperation operation) {
            _hazards.Add("Dynamic indexer access cannot be bound to a complete static property set.");
            base.VisitDynamicIndexerAccess(operation);
        }

        public override void VisitDynamicMemberReference(IDynamicMemberReferenceOperation operation) {
            _hazards.Add("Dynamic member access cannot be bound to a complete static member set.");
            base.VisitDynamicMemberReference(operation);
        }

        public override void VisitFunctionPointerInvocation(IFunctionPointerInvocationOperation operation) {
            _hazards.Add("Function-pointer invocation cannot be mapped to a stable source symbol.");
            base.VisitFunctionPointerInvocation(operation);
        }

        private void Add(ISymbol? symbol, TestImpactRelationshipKind kind) {
            if (symbol is not null) {
                _targets.Add(new TestImpactOperationTarget(symbol, kind));
            }
        }
    }

    private sealed class TargetComparer : IEqualityComparer<(ISymbol Symbol, TestImpactRelationshipKind Kind)> {
        public static TargetComparer Instance { get; } = new();

        public bool Equals(
            (ISymbol Symbol, TestImpactRelationshipKind Kind) x,
            (ISymbol Symbol, TestImpactRelationshipKind Kind) y) {
            return x.Kind == y.Kind && SymbolEqualityComparer.Default.Equals(x.Symbol, y.Symbol);
        }

        public int GetHashCode((ISymbol Symbol, TestImpactRelationshipKind Kind) value) {
            return HashCode.Combine(SymbolEqualityComparer.Default.GetHashCode(value.Symbol), value.Kind);
        }
    }
}

internal sealed record TestImpactOperationCollection(
    IReadOnlyList<TestImpactOperationTarget> Targets,
    IReadOnlyList<string> Hazards,
    bool IsInitializer);

internal sealed record TestImpactOperationTarget(
    ISymbol Symbol,
    TestImpactRelationshipKind Kind);
