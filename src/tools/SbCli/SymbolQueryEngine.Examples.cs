#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace StarBreaker.Tools.SbCli;

public sealed partial class SymbolQueryEngine
{
        public int QueryExamples(ParsedCommand parsed, TextWriter stdout, TextWriter stderr)
        {
                if (parsed.Positionals.Count != 1 || string.IsNullOrWhiteSpace(parsed.Positionals[0]))
                        return Program.WriteCommandError(stderr, "Usage: sb query <keyword> [--limit N]");

                string keyword = parsed.Positionals[0].Trim() switch
                {
                        "实体" => "Entity",
                        "组件" => "Component",
                        "对象池" => "Pool",
                        "回收" => "Despawn",
                        "生成" => "Spawn",
                        var term => term,
                };
                CSharpCompilation? tests = Host.GetTestsCompilation();
                if (tests is null)
                        return 0;

                foreach (string example in FindExamples(tests, keyword).Take(parsed.Limit))
                {
                        stdout.WriteLine(example);
                }

                return 0;
        }

        public IEnumerable<string> FindExamples(CSharpCompilation tests, string keyword)
        {
                foreach (SyntaxTree tree in tests.SyntaxTrees
                        .OrderByDescending(t => Path.GetFileName(t.FilePath).Contains(keyword, StringComparison.OrdinalIgnoreCase))
                        .ThenBy(t => t.FilePath, StringComparer.Ordinal))
                {
                        SemanticModel model = tests.GetSemanticModel(tree);
                        foreach (MethodDeclarationSyntax method in tree.GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>())
                        {
                                string name = (method.Parent as TypeDeclarationSyntax)?.Identifier.ValueText + "." + method.Identifier.ValueText;
                                bool named = name.Contains(keyword, StringComparison.OrdinalIgnoreCase);
                                if (!named && !method.ToString().Contains(keyword, StringComparison.OrdinalIgnoreCase))
                                        continue;

                                string[] calls = ExampleCalls(model, method, keyword, named)
                                        .OrderByDescending(hit => hit.Matches).Select(hit => hit.Text).Distinct().Take(3).ToArray();
                                if (named || calls.Length > 0)
                                        yield return $"TEST {name} @ {ExampleLocation(method.GetLocation())}" + string.Concat(calls);
                        }
                }
        }

        public IEnumerable<(bool Matches, string Text)> ExampleCalls(SemanticModel model, MethodDeclarationSyntax method, string keyword, bool named)
        {
                foreach (ExpressionSyntax call in method.DescendantNodes().OfType<ExpressionSyntax>()
                        .Where(node => node is InvocationExpressionSyntax or BaseObjectCreationExpressionSyntax))
                {
                        ISymbol? symbol = model.GetSymbolInfo(call).Symbol;
                        Location? source = symbol?.Locations.FirstOrDefault(loc => loc.IsInSource);
                        if (source is null || symbol is null)
                                continue;

                        string signature = CompactFormatter.FormatSymbolSignature(symbol);
                        bool matches = signature.Contains(keyword, StringComparison.OrdinalIgnoreCase);
                        if (named || matches)
                        {
                                string usage = string.Join(" ", call.ToString().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
                                yield return (matches, $"\n  {usage[..Math.Min(usage.Length, 160)]} @ {ExampleLocation(call.GetLocation())} -> {signature} @ {ExampleLocation(source)}");
                        }
                }
        }

        public string ExampleLocation(Location location)
        {
                FileLinePositionSpan span = location.GetLineSpan();
                return $"{Host.ToRepoRelativePath(span.Path)}:{span.StartLinePosition.Line + 1}";
        }
}
