using CanDoItAll.CodeAnalytics.Domain.TestImpact;
using Microsoft.CodeAnalysis;

namespace CanDoItAll.CodeAnalytics.Facts.TestImpact;

internal static class TestImpactSymbolUtilities {
    private static readonly HashSet<string> TestAttributeMetadataNames = new(StringComparer.Ordinal) {
        "Xunit.FactAttribute",
        "Xunit.TheoryAttribute",
        "Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute",
        "Microsoft.VisualStudio.TestTools.UnitTesting.DataTestMethodAttribute",
        "NUnit.Framework.TestAttribute",
        "NUnit.Framework.TestCaseAttribute",
        "NUnit.Framework.TestCaseSourceAttribute",
        "TUnit.Core.TestAttribute",
    };

    public static void AddDispatchEdges(
        IReadOnlyDictionary<string, ISymbol> sourceSymbols,
        IDictionary<(string From, string To, TestImpactRelationshipKind Kind), TestImpactEdge> edges) {
        foreach (var pair in sourceSymbols) {
            foreach (var alias in GetDispatchAliases(pair.Value)) {
                if (!TryGetSymbolKey(alias.Symbol, out var aliasKey)
                    || string.Equals(pair.Key, aliasKey, StringComparison.Ordinal)) {
                    continue;
                }

                var sourceDisplay = GetDisplayName(pair.Value);
                var aliasDisplay = GetDisplayName(alias.Symbol);
                AddEdge(edges, new TestImpactEdge(pair.Key, aliasKey, alias.Kind, sourceDisplay, aliasDisplay));
                AddEdge(edges, new TestImpactEdge(aliasKey, pair.Key, alias.Kind, aliasDisplay, sourceDisplay));
            }
        }
    }

    public static void AddInitializerActivationEdges(
        IReadOnlyDictionary<string, ISymbol> sourceSymbols,
        IReadOnlyList<INamedTypeSymbol> sourceTypes,
        IReadOnlyDictionary<string, ISymbol> initializerSymbols,
        IDictionary<(string From, string To, TestImpactRelationshipKind Kind), TestImpactEdge> edges) {
        foreach (var initializer in initializerSymbols) {
            var containingType = initializer.Value.ContainingType;
            if (containingType is null) {
                continue;
            }

            var constructorActivators = sourceTypes
                .Where(type => IsSameOrDerivedFrom(type, containingType))
                .SelectMany(type => type.InstanceConstructors);
            var activators = initializer.Value.IsStatic
                ? sourceSymbols.Values
                    .Where(symbol => SymbolEqualityComparer.Default.Equals(symbol.ContainingType, containingType))
                    .Concat(constructorActivators)
                    .Concat(containingType.StaticConstructors)
                : constructorActivators;
            foreach (var activator in activators.Distinct(SymbolEqualityComparer.Default)) {
                if (!TryGetSymbolKey(activator, out var activatorKey)
                    || string.Equals(activatorKey, initializer.Key, StringComparison.Ordinal)) {
                    continue;
                }

                AddEdge(edges, new TestImpactEdge(
                    activatorKey,
                    initializer.Key,
                    TestImpactRelationshipKind.InitializerActivation,
                    GetDisplayName(activator),
                    GetDisplayName(initializer.Value)));
            }
        }
    }

    private static bool IsSameOrDerivedFrom(INamedTypeSymbol candidate, INamedTypeSymbol baseType) {
        if (!TryGetSymbolKey(baseType, out var baseTypeKey)) {
            return false;
        }

        for (var current = candidate; current is not null; current = current.BaseType) {
            if (TryGetSymbolKey(current, out var currentKey)
                && string.Equals(currentKey, baseTypeKey, StringComparison.Ordinal)) {
                return true;
            }
        }

        return false;
    }

    public static bool TryGetSymbolKey(ISymbol symbol, out string key) {
        var normalized = NormalizeSymbol(symbol);
        var documentationId = normalized.GetDocumentationCommentId();
        var assemblyName = normalized.ContainingAssembly?.Identity.Name;
        if (string.IsNullOrWhiteSpace(documentationId) || string.IsNullOrWhiteSpace(assemblyName)) {
            key = string.Empty;
            return false;
        }

        key = $"{assemblyName}|{documentationId}";
        return true;
    }

    public static string GetDisplayName(ISymbol symbol) {
        return NormalizeSymbol(symbol).ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat);
    }

    public static bool IsTestMethod(IMethodSymbol method) {
        return method.GetAttributes().Any(attribute => IsTestAttribute(attribute.AttributeClass));
    }

    public static bool IsPublicApi(ISymbol symbol) {
        if (symbol.DeclaredAccessibility is not (Accessibility.Public
            or Accessibility.Protected
            or Accessibility.ProtectedOrInternal)) {
            return false;
        }

        for (var containingType = symbol.ContainingType;
             containingType is not null;
             containingType = containingType.ContainingType) {
            if (containingType.DeclaredAccessibility is not (Accessibility.Public
                or Accessibility.Protected
                or Accessibility.ProtectedOrInternal)) {
                return false;
            }
        }

        return true;
    }

    public static void AddEdge(
        IDictionary<(string From, string To, TestImpactRelationshipKind Kind), TestImpactEdge> edges,
        TestImpactEdge edge) {
        edges.TryAdd((edge.FromSymbolKey, edge.ToSymbolKey, edge.Kind), edge);
    }

    private static ISymbol NormalizeSymbol(ISymbol symbol) {
        return symbol switch {
            IMethodSymbol method when method.MethodKind is MethodKind.PropertyGet or MethodKind.PropertySet
                && method.AssociatedSymbol is not null => NormalizeSymbol(method.AssociatedSymbol),
            IMethodSymbol method when method.ReducedFrom is not null => method.ReducedFrom.OriginalDefinition,
            IMethodSymbol method => method.OriginalDefinition,
            IPropertySymbol property => property.OriginalDefinition,
            IEventSymbol @event => @event.OriginalDefinition,
            IFieldSymbol field => field.OriginalDefinition,
            _ => symbol.OriginalDefinition,
        };
    }

    private static IEnumerable<TestImpactOperationTarget> GetDispatchAliases(ISymbol symbol) {
        if (symbol is IMethodSymbol method) {
            if (method.OverriddenMethod is not null) {
                yield return new TestImpactOperationTarget(method.OverriddenMethod, TestImpactRelationshipKind.OverrideDispatch);
            }
            foreach (var interfaceMethod in method.ExplicitInterfaceImplementations) {
                yield return new TestImpactOperationTarget(interfaceMethod, TestImpactRelationshipKind.InterfaceDispatch);
            }
        }
        else if (symbol is IPropertySymbol property) {
            if (property.OverriddenProperty is not null) {
                yield return new TestImpactOperationTarget(property.OverriddenProperty, TestImpactRelationshipKind.OverrideDispatch);
            }
            foreach (var interfaceProperty in property.ExplicitInterfaceImplementations) {
                yield return new TestImpactOperationTarget(interfaceProperty, TestImpactRelationshipKind.InterfaceDispatch);
            }
        }
        else if (symbol is IEventSymbol @event) {
            if (@event.OverriddenEvent is not null) {
                yield return new TestImpactOperationTarget(@event.OverriddenEvent, TestImpactRelationshipKind.OverrideDispatch);
            }
            foreach (var interfaceEvent in @event.ExplicitInterfaceImplementations) {
                yield return new TestImpactOperationTarget(interfaceEvent, TestImpactRelationshipKind.InterfaceDispatch);
            }
        }

        var containingType = symbol.ContainingType;
        if (containingType is null) {
            yield break;
        }

        foreach (var @interface in containingType.AllInterfaces) {
            foreach (var interfaceMember in @interface.GetMembers()) {
                var implementation = containingType.FindImplementationForInterfaceMember(interfaceMember);
                if (implementation is not null
                    && SymbolEqualityComparer.Default.Equals(
                        NormalizeSymbol(implementation),
                        NormalizeSymbol(symbol))) {
                    yield return new TestImpactOperationTarget(interfaceMember, TestImpactRelationshipKind.InterfaceDispatch);
                }
            }
        }
    }

    private static bool IsTestAttribute(INamedTypeSymbol? attributeType) {
        for (var current = attributeType; current is not null; current = current.BaseType) {
            if (TestAttributeMetadataNames.Contains(current.ToDisplayString())) {
                return true;
            }
        }

        return false;
    }
}
