#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace StarBreaker.Tools.SbLint;

public static partial class RepoConventionRules
{
        public static void CheckTestXmlComments(
                SourceText text,
                SyntaxNode root,
                string filePath,
                List<LintDiagnostic> diagnostics
        )
        {
                if (HasAssemblySuppressMessage(root, "SB0010"))
                        return;

                foreach (SyntaxTrivia trivia in root.DescendantTrivia(descendIntoTrivia: false))
                {
                        if (!IsDocumentationCommentTrivia(trivia.Kind()))
                                continue;

                        if (!TryExtractSummaryBody(trivia.ToString(), out string summaryBody, out int relativeOffset))
                                continue;

                        if (ContainsChineseCharacter(summaryBody))
                                continue;

                        if (trivia.Token.Parent is SyntaxNode owner && HasSuppressMessage(owner, "SB0010"))
                                continue;

                        diagnostics.Add(
                                new LintDiagnostic(
                                        filePath,
                                        LintRunner.GetLineNumber(text, trivia.SpanStart + relativeOffset),
                                        "SB0010",
                                        LintSeverity.Error,
                                        "Test XML <summary> comments must be written in Chinese (or explicitly marked with [SuppressMessage(\"StarBreaker\", \"SB0010\")])."
                                )
                        );
                }
        }

        public static bool IsDocumentationCommentTrivia(SyntaxKind kind) =>
                kind is SyntaxKind.SingleLineDocumentationCommentTrivia or SyntaxKind.MultiLineDocumentationCommentTrivia;

        public static bool TryExtractSummaryBody(string rawDocComment, out string summaryBody, out int relativeOffset)
        {
                const string openTag = "<summary>";
                const string closeTag = "</summary>";
                int start = rawDocComment.IndexOf(openTag, StringComparison.OrdinalIgnoreCase);
                if (start < 0)
                {
                        summaryBody = string.Empty;
                        relativeOffset = 0;
                        return false;
                }

                int contentStart = start + openTag.Length;
                int end = rawDocComment.IndexOf(closeTag, contentStart, StringComparison.OrdinalIgnoreCase);
                if (end < 0)
                {
                        summaryBody = string.Empty;
                        relativeOffset = 0;
                        return false;
                }

                summaryBody = rawDocComment[contentStart..end];
                relativeOffset = start;
                return !string.IsNullOrWhiteSpace(StripDocCommentPrefixes(summaryBody));
        }

        public static string StripDocCommentPrefixes(string text) =>
                text.Replace("///", string.Empty, StringComparison.Ordinal)
                        .Replace("*", string.Empty, StringComparison.Ordinal);

        public static bool ContainsChineseCharacter(string text)
        {
                for (int i = 0; i < text.Length; ++i)
                {
                        if (text[i] is >= '\u4E00' and <= '\u9FFF')
                                return true;
                }

                return false;
        }

        public static void CheckReadOnlyPropertySetterMethods(
                SourceText text,
                SyntaxNode root,
                string filePath,
                List<LintDiagnostic> diagnostics
        )
        {
                if (HasAssemblySuppressMessage(root, "SB0011"))
                        return;

                foreach (TypeDeclarationSyntax typeDecl in root.DescendantNodes().OfType<TypeDeclarationSyntax>())
                {
                        CheckTypeSetterMethods(text, typeDecl, filePath, diagnostics);
                }
        }

        public static void CheckTypeSetterMethods(
                SourceText text,
                TypeDeclarationSyntax typeDecl,
                string filePath,
                List<LintDiagnostic> diagnostics
        )
        {
                if (HasSuppressMessage(typeDecl, "SB0011"))
                        return;

                HashSet<string> readOnlyProperties = CollectReadOnlyPropertyNames(typeDecl);
                if (readOnlyProperties.Count == 0)
                        return;

                foreach (MethodDeclarationSyntax method in typeDecl.Members.OfType<MethodDeclarationSyntax>())
                {
                        if (!TryGetDuplicatedPropertyName(method, readOnlyProperties, out string propertyName))
                                continue;

                        if (HasSuppressMessage(method, "SB0011"))
                                continue;

                        diagnostics.Add(
                                new LintDiagnostic(
                                        filePath,
                                        LintRunner.GetLineNumber(text, method.Identifier.SpanStart),
                                        "SB0011",
                                        LintSeverity.Warning,
                                        $"Method '{method.Identifier.Text}' duplicates read-only property '{propertyName}'; prefer adding a property setter instead of a single-parameter SetXxx method."
                                )
                        );
                }
        }

        public static HashSet<string> CollectReadOnlyPropertyNames(TypeDeclarationSyntax typeDecl)
        {
                var names = new HashSet<string>(StringComparer.Ordinal);
                foreach (PropertyDeclarationSyntax property in typeDecl.Members.OfType<PropertyDeclarationSyntax>())
                {
                        if (IsReadOnlyProperty(property))
                                names.Add(property.Identifier.Text);
                }

                return names;
        }

        public static bool IsReadOnlyProperty(PropertyDeclarationSyntax property)
        {
                if (property.ExpressionBody is not null)
                        return true;

                if (property.AccessorList is null)
                        return false;

                return !property.AccessorList.Accessors.Any(
                        static a => a.Kind() is SyntaxKind.SetAccessorDeclaration or SyntaxKind.InitAccessorDeclaration
                );
        }

        public static bool TryGetDuplicatedPropertyName(
                MethodDeclarationSyntax method,
                HashSet<string> readOnlyProperties,
                out string propertyName
        )
        {
                propertyName = string.Empty;
                if (method.Modifiers.Any(SyntaxKind.OverrideKeyword) || method.ExplicitInterfaceSpecifier is not null)
                        return false;

                if (method.ParameterList.Parameters.Count != 1)
                        return false;

                if (method.ReturnType is not PredefinedTypeSyntax predefined || !predefined.Keyword.IsKind(SyntaxKind.VoidKeyword))
                        return false;

                string name = method.Identifier.Text;
                if (!name.StartsWith("Set", StringComparison.Ordinal) || name.Length <= 3)
                        return false;

                string candidate = name[3..];
                if (!readOnlyProperties.Contains(candidate))
                        return false;

                propertyName = candidate;
                return true;
        }
}
