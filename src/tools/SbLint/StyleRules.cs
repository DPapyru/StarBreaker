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

public static class StyleRules
{
        public static readonly HashSet<SyntaxKind> DisallowedEmbeddedKinds = new()
        {
                SyntaxKind.LocalDeclarationStatement,
                SyntaxKind.LocalFunctionStatement,
                SyntaxKind.LabeledStatement,
                SyntaxKind.Block,
                SyntaxKind.EmptyStatement,
                SyntaxKind.IfStatement,
                SyntaxKind.ForStatement,
                SyntaxKind.ForEachStatement,
                SyntaxKind.ForEachVariableStatement,
                SyntaxKind.WhileStatement,
                SyntaxKind.DoStatement,
                SyntaxKind.SwitchStatement,
                SyntaxKind.TryStatement,
                SyntaxKind.UsingStatement,
                SyntaxKind.LockStatement,
                SyntaxKind.FixedStatement,
                SyntaxKind.CheckedStatement,
                SyntaxKind.UncheckedStatement,
                SyntaxKind.UnsafeStatement,
        };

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

                foreach (SyntaxNode node in root.DescendantNodes())
                {
                        CheckNode(text, filePath, node, diagnostics);
                }

                return diagnostics;
        }

        public static void CheckNode(
                SourceText text,
                string filePath,
                SyntaxNode node,
                List<LintDiagnostic> diagnostics
        )
        {
                CheckKeywordSpacing(text, filePath, node, diagnostics);

                if (TryGetLoopBody(node, out StatementSyntax? loopBody))
                        CheckLoopBody(text, filePath, loopBody!, diagnostics);
                else if (node is IfStatementSyntax ifStatement)
                        CheckIfStatement(text, filePath, ifStatement, diagnostics);
                else if (node is ElseClauseSyntax elseClause && elseClause.Statement is not IfStatementSyntax)
                        CheckElseClause(text, filePath, elseClause, diagnostics);
        }

        public static void CheckKeywordSpacing(
                SourceText text,
                string filePath,
                SyntaxNode node,
                List<LintDiagnostic> diagnostics
        )
        {
                if (!TryGetKeywordParenTokens(node, out SyntaxToken keyword, out SyntaxToken openParen))
                        return;

                if (keyword.IsMissing || openParen.IsMissing)
                        return;

                TextSpan gapSpan = TextSpan.FromBounds(keyword.Span.End, openParen.SpanStart);
                if (text.ToString(gapSpan) == " ")
                        return;

                diagnostics.Add(
                        new LintDiagnostic(
                                filePath,
                                LintRunner.GetLineNumber(text, keyword.SpanStart),
                                "SB0008",
                                LintSeverity.Error,
                                $"Keyword '{keyword.Text}' must be followed by a single space before '('."
                        )
                );
        }

        public static bool TryGetKeywordParenTokens(SyntaxNode node, out SyntaxToken keyword, out SyntaxToken openParen)
        {
                if (TryGetLoopOrBranchKeywordParen(node, out keyword, out openParen))
                        return true;

                return TryGetOtherKeywordParen(node, out keyword, out openParen);
        }

        public static bool TryGetLoopOrBranchKeywordParen(
                SyntaxNode node,
                out SyntaxToken keyword,
                out SyntaxToken openParen
        )
        {
                (SyntaxToken Keyword, SyntaxToken OpenParen)? pair = node switch
                {
                        IfStatementSyntax s => (s.IfKeyword, s.OpenParenToken),
                        ForStatementSyntax s => (s.ForKeyword, s.OpenParenToken),
                        ForEachStatementSyntax s => (s.ForEachKeyword, s.OpenParenToken),
                        ForEachVariableStatementSyntax s => (s.ForEachKeyword, s.OpenParenToken),
                        WhileStatementSyntax s => (s.WhileKeyword, s.OpenParenToken),
                        _ => null,
                };
                if (pair is null)
                {
                        keyword = default;
                        openParen = default;
                        return false;
                }

                keyword = pair.Value.Keyword;
                openParen = pair.Value.OpenParen;
                return true;
        }

        public static bool TryGetOtherKeywordParen(
                SyntaxNode node,
                out SyntaxToken keyword,
                out SyntaxToken openParen
        )
        {
                (SyntaxToken Keyword, SyntaxToken OpenParen)? pair = node switch
                {
                        DoStatementSyntax s => (s.WhileKeyword, s.OpenParenToken),
                        SwitchStatementSyntax s => (s.SwitchKeyword, s.OpenParenToken),
                        CatchClauseSyntax s when s.Declaration is not null => (s.CatchKeyword, s.Declaration.OpenParenToken),
                        UsingStatementSyntax s => (s.UsingKeyword, s.OpenParenToken),
                        LockStatementSyntax s => (s.LockKeyword, s.OpenParenToken),
                        _ => null,
                };
                if (pair is null)
                {
                        keyword = default;
                        openParen = default;
                        return false;
                }

                keyword = pair.Value.Keyword;
                openParen = pair.Value.OpenParen;
                return true;
        }

        public static bool TryGetLoopBody(SyntaxNode node, out StatementSyntax? body)
        {
                body = node switch
                {
                        ForStatementSyntax forStmt => forStmt.Statement,
                        ForEachStatementSyntax foreachStmt => foreachStmt.Statement,
                        ForEachVariableStatementSyntax foreachVarStmt => foreachVarStmt.Statement,
                        WhileStatementSyntax whileStmt => whileStmt.Statement,
                        DoStatementSyntax doStmt => doStmt.Statement,
                        _ => null,
                };
                return body is not null;
        }

        public static void CheckLoopBody(
                SourceText text,
                string filePath,
                StatementSyntax body,
                List<LintDiagnostic> diagnostics
        )
        {
                if (body is not BlockSyntax)
                {
                        diagnostics.Add(
                                new LintDiagnostic(
                                        filePath,
                                        LintRunner.GetLineNumber(text, body.SpanStart),
                                        "SB0002",
                                        LintSeverity.Error,
                                        "Loop statement must always use braces '{ ... }'."
                                )
                        );
                }
        }

        public static void CheckIfStatement(
                SourceText text,
                string filePath,
                IfStatementSyntax ifStatement,
                List<LintDiagnostic> diagnostics
        )
        {
                bool isHeaderSingleLine = IsSingleLineSpan(text, ifStatement.IfKeyword.Span, ifStatement.CloseParenToken.Span);
                SyntaxToken headerLineToken = ifStatement.Parent is ElseClauseSyntax parentElse
                        && LintRunner.GetLineNumber(text, parentElse.ElseKeyword.SpanStart) == LintRunner.GetLineNumber(text, ifStatement.IfKeyword.SpanStart)
                        ? parentElse.ElseKeyword
                        : ifStatement.IfKeyword;

                CheckBranch(
                        text,
                        filePath,
                        headerLineToken,
                        ifStatement.CloseParenToken,
                        ifStatement.Statement,
                        isHeaderSingleLine,
                        IsDanglingElseHazard(ifStatement),
                        diagnostics
                );
        }

        public static void CheckElseClause(
                SourceText text,
                string filePath,
                ElseClauseSyntax elseClause,
                List<LintDiagnostic> diagnostics
        ) =>
                CheckBranch(
                        text,
                        filePath,
                        elseClause.ElseKeyword,
                        elseClause.ElseKeyword,
                        elseClause.Statement,
                        isHeaderSingleLine: true,
                        isDanglingElseHazardous: false,
                        diagnostics
                );

        public static void CheckBranch(
                SourceText text,
                string filePath,
                SyntaxToken headerLineToken,
                SyntaxToken headerEndToken,
                StatementSyntax body,
                bool isHeaderSingleLine,
                bool isDanglingElseHazardous,
                List<LintDiagnostic> diagnostics
        )
        {
                if (body is BlockSyntax block)
                {
                        if (ShouldOmitBraces(text, block, isHeaderSingleLine, isDanglingElseHazardous))
                        {
                                diagnostics.Add(
                                        new LintDiagnostic(
                                                filePath,
                                                LintRunner.GetLineNumber(text, block.OpenBraceToken.SpanStart),
                                                "SB0003",
                                                LintSeverity.Error,
                                                "Single-line if/else branch must omit braces '{ ... }'."
                                        )
                                );
                        }

                        return;
                }

                string? sb0004Message = GetBracelessBranchError(text, body, isHeaderSingleLine);
                if (sb0004Message is not null)
                {
                        diagnostics.Add(
                                new LintDiagnostic(
                                        filePath,
                                        LintRunner.GetLineNumber(text, body.SpanStart),
                                        "SB0004",
                                        LintSeverity.Error,
                                        sb0004Message
                                )
                        );
                        return;
                }

                CheckBracelessFormatting(text, filePath, headerLineToken, headerEndToken, body, diagnostics);
        }

        public static string? GetBracelessBranchError(SourceText text, StatementSyntax body, bool isHeaderSingleLine)
        {
                if (body is EmptyStatementSyntax)
                        return "if/else branch must not use a bare empty statement ';'.";

                if (!isHeaderSingleLine)
                        return "if/else with a multi-line condition must keep braces '{ ... }'.";

                if (IsDisallowedEmbeddedStatement(body))
                        return "if/else containing a compound or declaration statement must keep braces '{ ... }'.";

                if (!IsSingleLineSpan(text, body.Span, body.Span))
                        return "if/else with a multi-line body statement must keep braces '{ ... }'.";

                return null;
        }

        public static bool ShouldOmitBraces(
                SourceText text,
                BlockSyntax block,
                bool isHeaderSingleLine,
                bool isDanglingElseHazardous
        )
        {
                if (!isHeaderSingleLine || isDanglingElseHazardous || block.Statements.Count != 1)
                        return false;

                if (block.DescendantTrivia().Any(static t => t.IsDirective))
                        return false;

                StatementSyntax statement = block.Statements[0];
                if (IsDisallowedEmbeddedStatement(statement) || HasEmbeddedVariableDesignation(statement))
                        return false;

                return IsSingleLineSpan(text, statement.Span, statement.Span);
        }

        public static bool IsDisallowedEmbeddedStatement(StatementSyntax statement) =>
                DisallowedEmbeddedKinds.Contains(statement.Kind());

        public static bool HasEmbeddedVariableDesignation(StatementSyntax statement) =>
                statement.DescendantNodes(static n => n is not AnonymousFunctionExpressionSyntax)
                        .OfType<SingleVariableDesignationSyntax>()
                        .Any();

        public static bool IsDanglingElseHazard(IfStatementSyntax outerIf)
        {
                if (outerIf.Else is null || outerIf.Statement is not BlockSyntax block || block.Statements.Count != 1)
                        return false;

                if (block.Statements[0] is not IfStatementSyntax innerIf)
                        return false;

                IfStatementSyntax current = innerIf;
                while (current.Else?.Statement is IfStatementSyntax chainedIf)
                {
                        current = chainedIf;
                }

                return current.Else is null;
        }

        public static void CheckBracelessFormatting(
                SourceText text,
                string filePath,
                SyntaxToken headerLineToken,
                SyntaxToken headerEndToken,
                StatementSyntax body,
                List<LintDiagnostic> diagnostics
        )
        {
                int headerEndLine = LintRunner.GetLineNumber(text, headerEndToken.SpanStart);
                int bodyStartLine = LintRunner.GetLineNumber(text, body.SpanStart);
                if (bodyStartLine <= headerEndLine)
                {
                        diagnostics.Add(
                                new LintDiagnostic(
                                        filePath,
                                        bodyStartLine,
                                        "SB0005",
                                        LintSeverity.Error,
                                        "Single-line if/else body must be on a new line indented 8 spaces."
                                )
                        );
                        return;
                }

                TextLine headerLine = text.Lines.GetLineFromPosition(headerLineToken.SpanStart);
                TextLine bodyLine = text.Lines.GetLineFromPosition(body.SpanStart);
                if (!TryGetSpaceIndent(headerLine, headerLineToken.SpanStart, out int headerIndent))
                        return;

                if (!TryGetSpaceIndent(bodyLine, body.SpanStart, out int bodyIndent))
                {
                        diagnostics.Add(
                                new LintDiagnostic(
                                        filePath,
                                        bodyStartLine,
                                        "SB0005",
                                        LintSeverity.Error,
                                        "Single-line if/else body must use space indentation (8 spaces)."
                                )
                        );
                        return;
                }

                if (bodyIndent != headerIndent + 8)
                {
                        diagnostics.Add(
                                new LintDiagnostic(
                                        filePath,
                                        bodyStartLine,
                                        "SB0005",
                                        LintSeverity.Error,
                                        $"Single-line if/else body must be indented 8 spaces relative to header (expected {headerIndent + 8}, actual {bodyIndent})."
                                )
                        );
                }
        }

        public static bool TryGetSpaceIndent(TextLine line, int tokenStart, out int indentWidth)
        {
                int offset = tokenStart - line.Start;
                string raw = line.ToString();
                if (offset < 0 || offset > raw.Length)
                {
                        indentWidth = 0;
                        return false;
                }

                for (int i = 0; i < offset; ++i)
                {
                        if (raw[i] != ' ')
                        {
                                indentWidth = 0;
                                return false;
                        }
                }

                indentWidth = offset;
                return true;
        }

        public static bool IsSingleLineSpan(SourceText text, TextSpan startSpan, TextSpan endSpan)
        {
                int endPos = Math.Max(startSpan.Start, endSpan.End - 1);
                return text.Lines.GetLineFromPosition(startSpan.Start).LineNumber
                        == text.Lines.GetLineFromPosition(endPos).LineNumber;
        }
}
