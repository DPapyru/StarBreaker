#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace StarBreaker.Tools.SbLint;

public static partial class RepoConventionRules
{
        public const int GameWarningLineLimit = 400;
        public const int ToolsWarningLineLimit = 500;
        public const int MaxErrorLineLimit = 700;
        public const string SuppressCategory = "StarBreaker";

        public static IReadOnlyList<LintDiagnostic> CheckFile(string filePath) =>
                CheckSourceText(File.ReadAllText(filePath), filePath);

        public static IReadOnlyList<LintDiagnostic> CheckSourceText(string source, string filePath = "<memory>")
        {
                SyntaxTree tree = CSharpSyntaxTree.ParseText(SourceText.From(source), path: filePath);
                return CheckTree(tree, filePath);
        }

        public static IReadOnlyList<LintDiagnostic> CheckTree(SyntaxTree tree, string filePath)
        {
                SourceText text = tree.GetText();
                SyntaxNode root = tree.GetRoot();
                var diagnostics = new List<LintDiagnostic>();
                LintFileCategory category = LintRunner.ClassifyFilePath(filePath);
                if (category == LintFileCategory.Tests)
                {
                        CheckTestXmlComments(text, root, filePath, diagnostics);
                        return diagnostics;
                }

                CheckFileLineCount(text, filePath, category, diagnostics);
                CheckComments(text, root, filePath, diagnostics);
                CheckPublicAccessibility(text, root, filePath, diagnostics);
                CheckReadOnlyPropertySetterMethods(text, root, filePath, diagnostics);

                return diagnostics;
        }

        public static void CheckFileLineCount(
                SourceText text,
                string filePath,
                LintFileCategory category,
                List<LintDiagnostic> diagnostics
        )
        {
                int lineCount = LintRunner.CountLines(text);
                int warnLimit = category == LintFileCategory.Tools ? ToolsWarningLineLimit : GameWarningLineLimit;
                if (lineCount > MaxErrorLineLimit)
                {
                        diagnostics.Add(
                                new LintDiagnostic(
                                        filePath,
                                        1,
                                        "SB0009",
                                        LintSeverity.Error,
                                        $"File has {lineCount} lines (error limit <= {MaxErrorLineLimit}); split into cohesive partial classes or modules."
                                )
                        );
                        return;
                }

                if (lineCount > warnLimit)
                {
                        diagnostics.Add(
                                new LintDiagnostic(
                                        filePath,
                                        1,
                                        "SB0009",
                                        LintSeverity.Warning,
                                        $"File has {lineCount} lines (warning limit <= {warnLimit}, error > {MaxErrorLineLimit}); consider splitting into partial classes."
                                )
                        );
                }
        }

        public static void CheckComments(
                SourceText text,
                SyntaxNode root,
                string filePath,
                List<LintDiagnostic> diagnostics
        )
        {
                foreach (SyntaxTrivia trivia in root.DescendantTrivia(descendIntoTrivia: false))
                {
                        if (!IsCommentTrivia(trivia.Kind()) || IsAllowedTodoComment(trivia))
                                continue;

                        diagnostics.Add(
                                new LintDiagnostic(
                                        filePath,
                                        LintRunner.GetLineNumber(text, trivia.SpanStart),
                                        "SB0006",
                                        LintSeverity.Error,
                                        "Regular comments are forbidden outside tests; only TODO(#N) or trigger-linked TODO(...) comments are allowed."
                                )
                        );
                }
        }

        public static bool IsCommentTrivia(SyntaxKind kind)
        {
                return kind is SyntaxKind.SingleLineCommentTrivia
                        or SyntaxKind.MultiLineCommentTrivia
                        or SyntaxKind.SingleLineDocumentationCommentTrivia
                        or SyntaxKind.MultiLineDocumentationCommentTrivia;
        }

        public static bool IsAllowedTodoComment(SyntaxTrivia trivia)
        {
                if (!trivia.IsKind(SyntaxKind.SingleLineCommentTrivia))
                        return false;

                string raw = trivia.ToString().Trim();
                if (!raw.StartsWith("//", StringComparison.Ordinal))
                        return false;

                string body = raw[2..].TrimStart();
                if (!body.StartsWith("TODO(", StringComparison.Ordinal))
                        return false;

                int closeParen = body.IndexOf(')', 5);
                if (closeParen <= 5)
                        return false;

                if (string.IsNullOrWhiteSpace(body[5..closeParen]))
                        return false;

                string remainder = body[(closeParen + 1)..].TrimStart();
                if (remainder.StartsWith(':') || remainder.StartsWith('：'))
                        remainder = remainder[1..].TrimStart();

                return remainder.Length > 0;
        }

        public static void CheckPublicAccessibility(
                SourceText text,
                SyntaxNode root,
                string filePath,
                List<LintDiagnostic> diagnostics
        )
        {
                if (HasAssemblySuppressMessage(root, "SB0007"))
                        return;

                foreach (SyntaxNode node in root.DescendantNodes())
                {
                        if (node is BaseTypeDeclarationSyntax or DelegateDeclarationSyntax)
                                CheckTypeOrDelegateAccessibility(text, (MemberDeclarationSyntax)node, filePath, diagnostics);
                        else if (node is MemberDeclarationSyntax member && IsTrackedMemberDeclaration(member))
                                CheckMemberAccessibility(text, member, filePath, diagnostics);
                        else if (node is AccessorDeclarationSyntax accessor)
                                CheckAccessorAccessibility(text, accessor, filePath, diagnostics);
                }
        }

        public static bool IsTrackedMemberDeclaration(MemberDeclarationSyntax member)
        {
                return member is BaseFieldDeclarationSyntax
                        or MethodDeclarationSyntax
                        or ConstructorDeclarationSyntax
                        or BasePropertyDeclarationSyntax
                        or OperatorDeclarationSyntax
                        or ConversionOperatorDeclarationSyntax;
        }

        public static void CheckTypeOrDelegateAccessibility(
                SourceText text,
                MemberDeclarationSyntax declaration,
                string filePath,
                List<LintDiagnostic> diagnostics
        )
        {
                if (declaration.Modifiers.Any(SyntaxKind.PublicKeyword) || HasSuppressMessage(declaration, "SB0007"))
                        return;

                diagnostics.Add(
                        new LintDiagnostic(
                                filePath,
                                LintRunner.GetLineNumber(text, declaration.SpanStart),
                                "SB0007",
                                LintSeverity.Error,
                                "Type declarations outside tests must be public (or explicitly marked with [SuppressMessage(\"StarBreaker\", \"SB0007\")])."
                        )
                );
        }

        public static void CheckMemberAccessibility(
                SourceText text,
                MemberDeclarationSyntax member,
                string filePath,
                List<LintDiagnostic> diagnostics
        )
        {
                if (member.Modifiers.Any(SyntaxKind.PublicKeyword) || IsExemptMember(member) || HasSuppressMessage(member, "SB0007"))
                        return;

                diagnostics.Add(
                        new LintDiagnostic(
                                filePath,
                                LintRunner.GetLineNumber(text, member.SpanStart),
                                "SB0007",
                                LintSeverity.Error,
                                "Member declarations outside tests must be public unless required by C#/framework or marked with [SuppressMessage(\"StarBreaker\", \"SB0007\")]."
                        )
                );
        }

        public static void CheckAccessorAccessibility(
                SourceText text,
                AccessorDeclarationSyntax accessor,
                string filePath,
                List<LintDiagnostic> diagnostics
        )
        {
                if (!HasNonPublicModifier(accessor.Modifiers))
                        return;

                if (IsOverrideParentMember(accessor) || HasSuppressMessage(accessor, "SB0007"))
                        return;

                diagnostics.Add(
                        new LintDiagnostic(
                                filePath,
                                LintRunner.GetLineNumber(text, accessor.SpanStart),
                                "SB0007",
                                LintSeverity.Error,
                                "Property/event accessors outside tests must not restrict visibility unless marked with [SuppressMessage(\"StarBreaker\", \"SB0007\")]."
                        )
                );
        }

        public static bool IsExemptMember(MemberDeclarationSyntax member)
        {
                if (member.Modifiers.Any(SyntaxKind.OverrideKeyword) || IsExplicitInterfaceMember(member))
                        return true;

                if (member is ConstructorDeclarationSyntax ctor)
                        return ctor.Modifiers.Any(SyntaxKind.StaticKeyword) || IsAbstractProtectedConstructor(ctor);

                if (IsOptionalPartialVoidMethod(member))
                        return true;

                return member.Parent is InterfaceDeclarationSyntax && !HasNonPublicModifier(member.Modifiers);
        }

        public static bool IsOptionalPartialVoidMethod(MemberDeclarationSyntax member)
        {
                if (member is not MethodDeclarationSyntax method || !method.Modifiers.Any(SyntaxKind.PartialKeyword))
                        return false;

                if (HasNonPublicModifier(method.Modifiers))
                        return false;

                return method.ReturnType is PredefinedTypeSyntax predefined
                        && predefined.Keyword.IsKind(SyntaxKind.VoidKeyword);
        }

        public static bool IsExplicitInterfaceMember(MemberDeclarationSyntax member)
        {
                return member switch
                {
                        MethodDeclarationSyntax m => m.ExplicitInterfaceSpecifier is not null,
                        PropertyDeclarationSyntax p => p.ExplicitInterfaceSpecifier is not null,
                        IndexerDeclarationSyntax i => i.ExplicitInterfaceSpecifier is not null,
                        EventDeclarationSyntax e => e.ExplicitInterfaceSpecifier is not null,
                        OperatorDeclarationSyntax o => o.ExplicitInterfaceSpecifier is not null,
                        ConversionOperatorDeclarationSyntax c => c.ExplicitInterfaceSpecifier is not null,
                        _ => false,
                };
        }

        public static bool IsAbstractProtectedConstructor(ConstructorDeclarationSyntax ctor)
        {
                if (ctor.Parent is not TypeDeclarationSyntax owner || !owner.Modifiers.Any(SyntaxKind.AbstractKeyword))
                        return false;

                return ctor.Modifiers.Any(SyntaxKind.ProtectedKeyword)
                        && !ctor.Modifiers.Any(SyntaxKind.PrivateKeyword)
                        && !ctor.Modifiers.Any(SyntaxKind.InternalKeyword);
        }

        public static bool IsOverrideParentMember(AccessorDeclarationSyntax accessor)
        {
                SyntaxNode? parent = accessor.Parent?.Parent;
                return parent is MemberDeclarationSyntax member && member.Modifiers.Any(SyntaxKind.OverrideKeyword);
        }

        public static bool HasNonPublicModifier(SyntaxTokenList modifiers)
        {
                foreach (SyntaxToken modifier in modifiers)
                {
                        if (
                                modifier.Kind() is SyntaxKind.PrivateKeyword
                                or SyntaxKind.InternalKeyword
                                or SyntaxKind.ProtectedKeyword
                                or SyntaxKind.FileKeyword
                        )
                        {
                                return true;
                        }
                }

                return false;
        }

        public static bool HasAssemblySuppressMessage(SyntaxNode root, string ruleId)
        {
                if (root is not CompilationUnitSyntax unit)
                        return false;

                return HasSuppressMessageAttribute(unit.AttributeLists, ruleId);
        }

        public static bool HasSuppressMessage(SyntaxNode node, string ruleId)
        {
                for (SyntaxNode? current = node; current is not null; current = current.Parent)
                {
                        if (current is AccessorDeclarationSyntax accessor && HasSuppressMessageAttribute(accessor.AttributeLists, ruleId))
                                return true;

                        if (current is MemberDeclarationSyntax member && HasSuppressMessageAttribute(member.AttributeLists, ruleId))
                                return true;
                }

                return false;
        }

        public static bool HasSuppressMessageAttribute(SyntaxList<AttributeListSyntax> attributeLists, string ruleId)
        {
                foreach (AttributeListSyntax list in attributeLists)
                {
                        foreach (AttributeSyntax attribute in list.Attributes)
                        {
                                if (MatchesSuppressMessage(attribute, ruleId))
                                        return true;
                        }
                }

                return false;
        }

        public static bool MatchesSuppressMessage(AttributeSyntax attribute, string ruleId)
        {
                string name = GetAttributeSimpleName(attribute.Name);
                if (!string.Equals(name, "SuppressMessage", StringComparison.Ordinal) && !string.Equals(name, "SuppressMessageAttribute", StringComparison.Ordinal))
                        return false;

                (string? category, string? checkId) = ExtractSuppressArguments(attribute.ArgumentList);
                if (!string.Equals(category, SuppressCategory, StringComparison.OrdinalIgnoreCase) || string.IsNullOrWhiteSpace(checkId))
                        return false;

                return string.Equals(checkId, ruleId, StringComparison.OrdinalIgnoreCase)
                        || checkId.StartsWith($"{ruleId}:", StringComparison.OrdinalIgnoreCase);
        }

        public static string GetAttributeSimpleName(NameSyntax name)
        {
                return name switch
                {
                        IdentifierNameSyntax id => id.Identifier.Text,
                        QualifiedNameSyntax q => q.Right.Identifier.Text,
                        AliasQualifiedNameSyntax a => a.Name.Identifier.Text,
                        _ => name.ToString(),
                };
        }

        public static (string? Category, string? CheckId) ExtractSuppressArguments(AttributeArgumentListSyntax? list)
        {
                if (list is null || list.Arguments.Count < 2)
                        return (null, null);

                string? category = null;
                string? checkId = null;
                int positionalIndex = 0;
                foreach (AttributeArgumentSyntax arg in list.Arguments)
                {
                        AssignSuppressArgument(arg, ref positionalIndex, ref category, ref checkId);
                }

                return (category, checkId);
        }

        public static void AssignSuppressArgument(
                AttributeArgumentSyntax arg,
                ref int positionalIndex,
                ref string? category,
                ref string? checkId
        )
        {
                if (arg.NameEquals is not null)
                        return;

                string? literal = TryGetStringLiteral(arg.Expression);
                if (arg.NameColon is not null)
                {
                        string paramName = arg.NameColon.Name.Identifier.Text;
                        if (string.Equals(paramName, "category", StringComparison.OrdinalIgnoreCase))
                                category = literal;
                        else if (string.Equals(paramName, "checkId", StringComparison.OrdinalIgnoreCase))
                                checkId = literal;

                        return;
                }

                if (positionalIndex == 0)
                        category = literal;
                else if (positionalIndex == 1)
                        checkId = literal;

                positionalIndex++;
        }

        public static string? TryGetStringLiteral(ExpressionSyntax expression)
        {
                if (expression is LiteralExpressionSyntax literal && literal.IsKind(SyntaxKind.StringLiteralExpression))
                        return literal.Token.ValueText;

                return null;
        }
}
