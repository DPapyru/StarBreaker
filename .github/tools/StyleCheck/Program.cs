using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace StarBreaker.Tools.StyleCheck;

public readonly record struct StyleViolation(string FilePath, int Line, string RuleId, string Message);

public static class Program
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

        public static int Main(string[] args)
        {
                IEnumerable<string> targets = args.Length > 0
                        ? args
                        : ["src/game", "src/tests", "src/tools", ".github/tools"];
                List<string> files = CollectFiles(targets);
                if (files.Count == 0)
                {
                        Console.WriteLine("No C# files to check.");
                        return 0;
                }

                var violations = new List<StyleViolation>();
                foreach (string file in files)
                {
                        violations.AddRange(CheckFile(file));
                }

                foreach (StyleViolation violation in violations)
                {
                        Console.Error.WriteLine($"{violation.FilePath}({violation.Line}): error {violation.RuleId}: {violation.Message}");
                }

                Console.WriteLine($"Checked {files.Count} files ({violations.Count} violations).");
                return violations.Count > 0 ? 1 : 0;
        }

        public static List<string> CollectFiles(IEnumerable<string> targets)
        {
                var files = new List<string>();
                foreach (string target in targets)
                {
                        if (File.Exists(target) && target.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
                        {
                                files.Add(target);
                                continue;
                        }

                        if (Directory.Exists(target))
                                files.AddRange(EnumerateCsFiles(target));
                }

                return files.Distinct(StringComparer.Ordinal).OrderBy(x => x, StringComparer.Ordinal).ToList();
        }

        public static IEnumerable<string> EnumerateCsFiles(string root)
        {
                foreach (string path in Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories))
                {
                        string normalized = path.Replace('\\', '/');
                        if (normalized.Contains("/obj/", StringComparison.Ordinal) || normalized.Contains("/bin/", StringComparison.Ordinal))
                                continue;

                        yield return path;
                }
        }

        public static IReadOnlyList<StyleViolation> CheckFile(string filePath) =>
                CheckSourceText(File.ReadAllText(filePath), filePath);

        public static IReadOnlyList<StyleViolation> CheckSourceText(string source, string filePath = "<memory>")
        {
                var sourceText = SourceText.From(source);
                SyntaxTree tree = CSharpSyntaxTree.ParseText(sourceText, path: filePath);
                SyntaxNode root = tree.GetRoot();
                var violations = new List<StyleViolation>();

                foreach (SyntaxNode node in root.DescendantNodes())
                {
                        if (TryGetLoopBody(node, out StatementSyntax? loopBody))
                                CheckLoopBody(sourceText, filePath, loopBody!, violations);
                        else if (node is IfStatementSyntax ifStatement)
                                CheckIfStatement(sourceText, filePath, ifStatement, violations);
                        else if (node is ElseClauseSyntax elseClause && elseClause.Statement is not IfStatementSyntax)
                                CheckElseClause(sourceText, filePath, elseClause, violations);
                }

                return violations;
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
                List<StyleViolation> violations
        )
        {
                if (body is not BlockSyntax)
                        violations.Add(new StyleViolation(filePath, GetLineNumber(text, body.SpanStart), "SB0002", "Loop statement must always use braces '{ ... }'."));
        }

        public static void CheckIfStatement(
                SourceText text,
                string filePath,
                IfStatementSyntax ifStatement,
                List<StyleViolation> violations
        )
        {
                bool isHeaderSingleLine = IsSingleLineSpan(text, ifStatement.IfKeyword.Span, ifStatement.CloseParenToken.Span);
                SyntaxToken headerLineToken = ifStatement.Parent is ElseClauseSyntax parentElse
                        && GetLineNumber(text, parentElse.ElseKeyword.SpanStart) == GetLineNumber(text, ifStatement.IfKeyword.SpanStart)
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
                        violations
                );
        }

        public static void CheckElseClause(
                SourceText text,
                string filePath,
                ElseClauseSyntax elseClause,
                List<StyleViolation> violations
        ) =>
                CheckBranch(
                        text,
                        filePath,
                        elseClause.ElseKeyword,
                        elseClause.ElseKeyword,
                        elseClause.Statement,
                        isHeaderSingleLine: true,
                        isDanglingElseHazardous: false,
                        violations
                );

        public static void CheckBranch(
                SourceText text,
                string filePath,
                SyntaxToken headerLineToken,
                SyntaxToken headerEndToken,
                StatementSyntax body,
                bool isHeaderSingleLine,
                bool isDanglingElseHazardous,
                List<StyleViolation> violations
        )
        {
                if (body is BlockSyntax block)
                {
                        if (ShouldOmitBraces(text, block, isHeaderSingleLine, isDanglingElseHazardous))
                                violations.Add(new StyleViolation(filePath, GetLineNumber(text, block.OpenBraceToken.SpanStart), "SB0003", "Single-line if/else branch must omit braces '{ ... }'."));

                        return;
                }

                if (body is EmptyStatementSyntax)
                {
                        violations.Add(new StyleViolation(filePath, GetLineNumber(text, body.SpanStart), "SB0004", "if/else branch must not use a bare empty statement ';'."));
                        return;
                }

                if (!isHeaderSingleLine)
                {
                        violations.Add(new StyleViolation(filePath, GetLineNumber(text, body.SpanStart), "SB0004", "if/else with a multi-line condition must keep braces '{ ... }'."));
                        return;
                }

                if (IsDisallowedEmbeddedStatement(body))
                {
                        violations.Add(new StyleViolation(filePath, GetLineNumber(text, body.SpanStart), "SB0004", "if/else containing a compound or declaration statement must keep braces '{ ... }'."));
                        return;
                }

                if (!IsSingleLineSpan(text, body.Span, body.Span))
                {
                        violations.Add(new StyleViolation(filePath, GetLineNumber(text, body.SpanStart), "SB0004", "if/else with a multi-line body statement must keep braces '{ ... }'."));
                        return;
                }

                CheckBracelessFormatting(text, filePath, headerLineToken, headerEndToken, body, violations);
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
                List<StyleViolation> violations
        )
        {
                int headerEndLine = GetLineNumber(text, headerEndToken.SpanStart);
                int bodyStartLine = GetLineNumber(text, body.SpanStart);
                if (bodyStartLine <= headerEndLine)
                {
                        violations.Add(new StyleViolation(filePath, bodyStartLine, "SB0005", "Single-line if/else body must be on a new line indented 8 spaces."));
                        return;
                }

                TextLine headerLine = text.Lines.GetLineFromPosition(headerLineToken.SpanStart);
                TextLine bodyLine = text.Lines.GetLineFromPosition(body.SpanStart);
                if (!TryGetSpaceIndent(headerLine, headerLineToken.SpanStart, out int headerIndent))
                        return;

                if (!TryGetSpaceIndent(bodyLine, body.SpanStart, out int bodyIndent))
                {
                        violations.Add(new StyleViolation(filePath, bodyStartLine, "SB0005", "Single-line if/else body must use space indentation (8 spaces)."));
                        return;
                }

                if (bodyIndent != headerIndent + 8)
                        violations.Add(new StyleViolation(filePath, bodyStartLine, "SB0005", $"Single-line if/else body must be indented 8 spaces relative to header (expected {headerIndent + 8}, actual {bodyIndent})."));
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

        public static int GetLineNumber(SourceText text, int position) =>
                text.Lines.GetLineFromPosition(position).LineNumber + 1;
}
