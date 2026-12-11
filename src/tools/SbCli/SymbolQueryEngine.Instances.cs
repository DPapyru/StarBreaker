#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace StarBreaker.Tools.SbCli;

public sealed class InstanceHitBuckets
{
        public List<QueryHit> NewHits { get; } = new();
        public List<QueryHit> ProdHits { get; } = new();
        public List<QueryHit> CallHits { get; } = new();
        public List<QueryHit> VarHits { get; } = new();
        public HashSet<string> SeenKeys { get; } = new(StringComparer.Ordinal);
        public HashSet<string> SeenVarLines { get; } = new(StringComparer.Ordinal);
}

public sealed partial class SymbolQueryEngine
{
        public List<QueryHit> QueryInstances(string typeName, QueryScope scope)
        {
                ArgumentException.ThrowIfNullOrWhiteSpace(typeName);
                IReadOnlyList<LoadedProject> allProjects = Host.GetAllProjects(scope);
                HashSet<INamedTypeSymbol> targetTypes = ResolveTargetTypes(typeName, allProjects);
                if (targetTypes.Count == 0)
                {
                        return new List<QueryHit>();
                }

                HashSet<ISymbol> producerMethods = CollectProducerMethods(allProjects, targetTypes);
                var buckets = new InstanceHitBuckets();

                foreach (LoadedProject project in Host.GetTargetProjects(scope))
                {
                        ScanProjectInstances(project.Compilation, targetTypes, producerMethods, buckets);
                }

                return CombineInstanceBuckets(buckets);
        }

        public static HashSet<INamedTypeSymbol> ResolveTargetTypes(string typeName, IReadOnlyList<LoadedProject> projects)
        {
                List<ISymbol> matches = ResolveSymbols(typeName, projects, typesOnly: true);
                var result = new HashSet<INamedTypeSymbol>(SymbolEqualityComparer.Default);
                foreach (INamedTypeSymbol namedType in matches.OfType<INamedTypeSymbol>())
                {
                        result.Add(namedType.OriginalDefinition);
                }

                return result;
        }

        public static HashSet<ISymbol> CollectProducerMethods(
                IReadOnlyList<LoadedProject> projects,
                HashSet<INamedTypeSymbol> targetTypes
        )
        {
                var producers = new HashSet<ISymbol>(SymbolEqualityComparer.Default);
                foreach (LoadedProject project in projects)
                {
                        CollectProducersInNamespace(project.Compilation.Assembly.GlobalNamespace, targetTypes, producers);
                }

                return producers;
        }

        public static void CollectProducersInNamespace(
                INamespaceSymbol namespaceSymbol,
                HashSet<INamedTypeSymbol> targetTypes,
                HashSet<ISymbol> producers
        )
        {
                foreach (INamedTypeSymbol type in namespaceSymbol.GetTypeMembers())
                {
                        CollectProducersInType(type, targetTypes, producers);
                }

                foreach (INamespaceSymbol child in namespaceSymbol.GetNamespaceMembers())
                {
                        CollectProducersInNamespace(child, targetTypes, producers);
                }
        }

        public static void CollectProducersInType(
                INamedTypeSymbol type,
                HashSet<INamedTypeSymbol> targetTypes,
                HashSet<ISymbol> producers
        )
        {
                foreach (INamedTypeSymbol nested in type.GetTypeMembers())
                {
                        CollectProducersInType(nested, targetTypes, producers);
                }

                foreach (IMethodSymbol method in type.GetMembers().OfType<IMethodSymbol>())
                {
                        if (IsProducerCandidate(method) && TryGetProducedType(method, targetTypes, out _))
                        {
                                producers.Add(NormalizeSymbol(method));
                        }
                }
        }

        public static bool IsProducerCandidate(IMethodSymbol method)
        {
                return !method.IsImplicitlyDeclared && method.MethodKind == MethodKind.Ordinary;
        }

        public static bool TryGetProducedType(
                IMethodSymbol method,
                HashSet<INamedTypeSymbol> targetTypes,
                out ITypeSymbol? producedType
        )
        {
                if (IsAssignableToAnyTarget(method.ReturnType, targetTypes))
                {
                        producedType = method.ReturnType;
                        return true;
                }

                foreach (IParameterSymbol parameter in method.Parameters)
                {
                        if (parameter.RefKind == RefKind.Out && IsAssignableToAnyTarget(parameter.Type, targetTypes))
                        {
                                producedType = parameter.Type;
                                return true;
                        }
                }

                producedType = null;
                return false;
        }

        public void ScanProjectInstances(
                CSharpCompilation compilation,
                HashSet<INamedTypeSymbol> targetTypes,
                HashSet<ISymbol> producerMethods,
                InstanceHitBuckets buckets
        )
        {
                foreach (SyntaxTree tree in compilation.SyntaxTrees)
                {
                        if (!Host.IsWithinRepo(tree.FilePath))
                        {
                                continue;
                        }

                        SemanticModel model = compilation.GetSemanticModel(tree);
                        ScanTreeInstances(tree, tree.GetRoot(), model, targetTypes, producerMethods, buckets);
                }
        }

        public void ScanTreeInstances(
                SyntaxTree tree,
                SyntaxNode root,
                SemanticModel model,
                HashSet<INamedTypeSymbol> targetTypes,
                HashSet<ISymbol> producerMethods,
                InstanceHitBuckets buckets
        )
        {
                foreach (SyntaxNode node in root.DescendantNodes())
                {
                        InspectInstanceNode(tree, node, model, targetTypes, producerMethods, buckets);
                }
        }

        public void InspectInstanceNode(
                SyntaxTree tree,
                SyntaxNode node,
                SemanticModel model,
                HashSet<INamedTypeSymbol> targetTypes,
                HashSet<ISymbol> producerMethods,
                InstanceHitBuckets buckets
        )
        {
                if (node is BaseObjectCreationExpressionSyntax creation)
                {
                        TryAddNewInstanceHit(tree, creation, model, targetTypes, buckets);
                        return;
                }

                if (node is MethodDeclarationSyntax methodDecl)
                {
                        TryAddProducerHit(tree, methodDecl, model, targetTypes, producerMethods, buckets);
                        return;
                }

                if (node is InvocationExpressionSyntax invocation)
                {
                        TryAddProducerCallHit(tree, invocation, model, targetTypes, producerMethods, buckets);
                        return;
                }

                TryAddVariableInstanceHit(tree, node, model, targetTypes, buckets);
        }

        public void TryAddNewInstanceHit(
                SyntaxTree tree,
                BaseObjectCreationExpressionSyntax creation,
                SemanticModel model,
                HashSet<INamedTypeSymbol> targetTypes,
                InstanceHitBuckets buckets
        )
        {
                ITypeSymbol? createdType = model.GetTypeInfo(creation).Type;
                if (!IsAssignableToAnyTarget(createdType, targetTypes))
                {
                        return;
                }

                string label = $"[{CompactFormatter.FormatShortType(createdType!)}]";
                AddInstanceHit(tree, creation.GetLocation(), "NEW", label, includeSnippet: true, buckets.NewHits, buckets.SeenKeys);
        }

        public void TryAddProducerHit(
                SyntaxTree tree,
                MethodDeclarationSyntax methodDecl,
                SemanticModel model,
                HashSet<INamedTypeSymbol> targetTypes,
                HashSet<ISymbol> producerMethods,
                InstanceHitBuckets buckets
        )
        {
                IMethodSymbol? method = model.GetDeclaredSymbol(methodDecl);
                if (method is null || !producerMethods.Contains(NormalizeSymbol(method)))
                {
                        return;
                }

                if (!TryGetProducedType(method, targetTypes, out ITypeSymbol? producedType) || producedType is null)
                {
                        return;
                }

                string label = $"[{CompactFormatter.FormatShortType(producedType)}] {CompactFormatter.FormatSymbolSignature(method)}";
                AddInstanceHit(tree, methodDecl.Identifier.GetLocation(), "PROD", label, includeSnippet: false, buckets.ProdHits, buckets.SeenKeys);
        }

        public void TryAddProducerCallHit(
                SyntaxTree tree,
                InvocationExpressionSyntax invocation,
                SemanticModel model,
                HashSet<INamedTypeSymbol> targetTypes,
                HashSet<ISymbol> producerMethods,
                InstanceHitBuckets buckets
        )
        {
                if (model.GetSymbolInfo(invocation).Symbol is not IMethodSymbol invoked)
                {
                        return;
                }

                bool isKnownProducer = producerMethods.Contains(NormalizeSymbol(invoked));
                bool isSourceGenericProducer = invoked.IsGenericMethod
                        && invoked.Locations.Any(l => l.IsInSource)
                        && TryGetProducedType(invoked, targetTypes, out _);
                if (!isKnownProducer && !isSourceGenericProducer)
                {
                        return;
                }

                if (!TryGetProducedType(invoked, targetTypes, out ITypeSymbol? producedType) || producedType is null)
                {
                        return;
                }

                string methodLabel = $"{invoked.ContainingType.Name}.{invoked.Name}";
                string label = $"[{CompactFormatter.FormatShortType(producedType)}] {methodLabel}";
                AddInstanceHit(tree, invocation.GetLocation(), "CALL", label, includeSnippet: true, buckets.CallHits, buckets.SeenKeys);
        }

        public void TryAddVariableInstanceHit(
                SyntaxTree tree,
                SyntaxNode node,
                SemanticModel model,
                HashSet<INamedTypeSymbol> targetTypes,
                InstanceHitBuckets buckets
        )
        {
                if (!TryResolveVariableNodeType(node, model, out ITypeSymbol? varType, out Location? location))
                {
                        return;
                }

                if (!IsAssignableToAnyTarget(varType, targetTypes) || location is null)
                {
                        return;
                }

                FileLinePositionSpan span = location.GetLineSpan();
                string relPath = Host.ToRepoRelativePath(tree.FilePath);
                int line = span.StartLinePosition.Line + 1;
                string lineKey = $"{relPath}|{line}";
                if (!buckets.SeenVarLines.Add(lineKey))
                {
                        return;
                }

                string label = $"[{CompactFormatter.FormatShortType(varType!)}]";
                string snippet = CompactFormatter.ExtractLineSnippet(tree, span.StartLinePosition.Line);
                buckets.VarHits.Add(new QueryHit("VAR", label, relPath, line, span.StartLinePosition.Character + 1, snippet));
        }

        public static bool TryResolveVariableNodeType(
                SyntaxNode node,
                SemanticModel model,
                out ITypeSymbol? type,
                out Location? location
        )
        {
                if (node is VariableDeclaratorSyntax declarator)
                {
                        type = GetDeclaredValueType(model.GetDeclaredSymbol(declarator));
                        location = declarator.Identifier.GetLocation();
                        return type is not null;
                }

                if (node is PropertyDeclarationSyntax property)
                {
                        type = model.GetDeclaredSymbol(property)?.Type;
                        location = property.Identifier.GetLocation();
                        return type is not null;
                }

                if (node is ParameterSyntax parameter)
                {
                        type = model.GetDeclaredSymbol(parameter)?.Type;
                        location = parameter.Identifier.GetLocation();
                        return type is not null;
                }

                return TryResolveSecondaryVariableNodeType(node, model, out type, out location);
        }

        public static bool TryResolveSecondaryVariableNodeType(
                SyntaxNode node,
                SemanticModel model,
                out ITypeSymbol? type,
                out Location? location
        )
        {
                if (node is ForEachStatementSyntax forEach)
                {
                        type = model.GetDeclaredSymbol(forEach)?.Type;
                        location = forEach.Identifier.GetLocation();
                        return type is not null;
                }

                if (node is SingleVariableDesignationSyntax designation)
                {
                        type = GetDeclaredValueType(model.GetDeclaredSymbol(designation));
                        location = designation.Identifier.GetLocation();
                        return type is not null;
                }

                if (node is IdentifierNameSyntax identifier && !identifier.IsVar)
                {
                        ISymbol? symbol = model.GetSymbolInfo(identifier).Symbol;
                        type = GetValueSymbolType(symbol);
                        location = identifier.GetLocation();
                        return type is not null;
                }

                type = null;
                location = null;
                return false;
        }

        public static ITypeSymbol? GetDeclaredValueType(ISymbol? symbol)
        {
                return symbol switch
                {
                        ILocalSymbol local => local.Type,
                        IFieldSymbol field => field.Type,
                        _ => null,
                };
        }

        public static ITypeSymbol? GetValueSymbolType(ISymbol? symbol)
        {
                return symbol switch
                {
                        ILocalSymbol local => local.Type,
                        IParameterSymbol parameter => parameter.Type,
                        IFieldSymbol field => field.Type,
                        IPropertySymbol property => property.Type,
                        _ => null,
                };
        }

        public void AddInstanceHit(
                SyntaxTree tree,
                Location location,
                string category,
                string label,
                bool includeSnippet,
                List<QueryHit> targetList,
                HashSet<string> seenKeys
        )
        {
                FileLinePositionSpan span = location.GetLineSpan();
                string relPath = Host.ToRepoRelativePath(tree.FilePath);
                int line = span.StartLinePosition.Line + 1;
                int column = span.StartLinePosition.Character + 1;
                string key = $"{category}|{label}|{relPath}|{line}|{column}";
                if (!seenKeys.Add(key))
                {
                        return;
                }

                string snippet = includeSnippet
                        ? CompactFormatter.ExtractLineSnippet(tree, span.StartLinePosition.Line)
                        : string.Empty;
                targetList.Add(new QueryHit(category, label, relPath, line, column, snippet));
        }

        public static bool IsAssignableToAnyTarget(ITypeSymbol? candidate, HashSet<INamedTypeSymbol> targetTypes)
        {
                if (candidate is not INamedTypeSymbol named)
                {
                        return false;
                }

                INamedTypeSymbol unwrapped = UnwrapNullableValueType(named);
                if (IsTypeOrBaseMatch(unwrapped, targetTypes))
                {
                        return true;
                }

                foreach (INamedTypeSymbol iface in unwrapped.AllInterfaces)
                {
                        if (targetTypes.Contains(iface.OriginalDefinition))
                        {
                                return true;
                        }
                }

                return false;
        }

        public static bool IsTypeOrBaseMatch(INamedTypeSymbol type, HashSet<INamedTypeSymbol> targetTypes)
        {
                INamedTypeSymbol? current = type;
                while (current is not null)
                {
                        if (targetTypes.Contains(current.OriginalDefinition))
                        {
                                return true;
                        }

                        current = current.BaseType;
                }

                return false;
        }

        public static INamedTypeSymbol UnwrapNullableValueType(INamedTypeSymbol named)
        {
                if (
                        named.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T
                        && named.TypeArguments.Length == 1
                        && named.TypeArguments[0] is INamedTypeSymbol inner
                )
                {
                        return inner;
                }

                return named;
        }

        public static List<QueryHit> CombineInstanceBuckets(InstanceHitBuckets buckets)
        {
                var combined = new List<QueryHit>(
                        buckets.NewHits.Count
                                + buckets.ProdHits.Count
                                + buckets.CallHits.Count
                                + buckets.VarHits.Count
                );
                combined.AddRange(SortHits(buckets.NewHits));
                combined.AddRange(SortHits(buckets.ProdHits));
                combined.AddRange(SortHits(buckets.CallHits));
                combined.AddRange(SortHits(buckets.VarHits));
                return combined;
        }
}
