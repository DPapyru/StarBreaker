#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using Microsoft.CodeAnalysis;
using StarBreaker.Tools.SbLint;

namespace StarBreaker.Tools;

public static class Program
{
        public static int Main(string[] args)
        {
                (int maxAllowed, List<string> targets) = ParseArgs(args);
                List<string> files = CollectFiles(targets);
                if (files.Count == 0)
                {
                        Console.WriteLine($"No C# files to check (limit <= {maxAllowed}).");
                        return 0;
                }

                int violations = 0;
                int checkedMembers = 0;
                int peakComplexity = 0;

                foreach (string file in files)
                {
                        (int fileMembers, int fileViolations, int filePeak) = CheckFile(file, maxAllowed);
                        checkedMembers += fileMembers;
                        violations += fileViolations;
                        if (filePeak > peakComplexity)
                                peakComplexity = filePeak;
                }

                Console.WriteLine(
                        $"Checked {checkedMembers} members across {files.Count} files (max={peakComplexity}, limit<={maxAllowed})."
                );
                return violations > 0 ? 1 : 0;
        }

        public static (int MaxAllowed, List<string> Targets) ParseArgs(string[] args)
        {
                int? changedCount = null;
                int? explicitMax = null;
                var targets = new List<string>();

                for (int i = 0; i < args.Length; ++i)
                {
                        if (args[i] == "--changed-count" && i + 1 < args.Length)
                        {
                                changedCount = int.Parse(args[++i], CultureInfo.InvariantCulture);
                                continue;
                        }

                        if (args[i] == "--max" && i + 1 < args.Length)
                        {
                                explicitMax = int.Parse(args[++i], CultureInfo.InvariantCulture);
                                continue;
                        }

                        targets.Add(args[i]);
                }

                int maxAllowed = explicitMax ?? ResolveLimit(changedCount);
                return (maxAllowed, targets);
        }

        public static int ResolveLimit(int? changedCount) => ComplexityRules.ResolveLimit(changedCount);

        public static List<string> CollectFiles(List<string> targets) => LintRunner.CollectCsFiles(targets);

        public static IEnumerable<string> EnumerateCsFiles(string root) => LintRunner.EnumerateCsFiles(root);

        public static (int CheckedMembers, int Violations, int Peak) CheckFile(string filePath, int maxAllowed)
        {
                ComplexityFileResult result = ComplexityRules.CheckFile(filePath, maxAllowed);
                int errors = 0;
                foreach (LintDiagnostic diagnostic in result.Diagnostics)
                {
                        if (diagnostic.Severity == LintSeverity.Warning)
                        {
                                Console.WriteLine($"{diagnostic.FilePath}({diagnostic.Line}): warning {diagnostic.RuleId}: {diagnostic.Message}");
                                continue;
                        }

                        Console.Error.WriteLine($"{diagnostic.FilePath}({diagnostic.Line}): error {diagnostic.RuleId}: {diagnostic.Message}");
                        errors++;
                }

                return (result.CheckedMembers, errors, result.PeakComplexity);
        }

        public static bool TryGetMemberBody(SyntaxNode node, out string name, out SyntaxNode? body) =>
                ComplexityRules.TryGetMemberBody(node, out name, out body);

        public static int CalculateComplexity(SyntaxNode body) => ComplexityRules.CalculateComplexity(body);

        public static bool IsBranchNode(SyntaxNode node) => ComplexityRules.IsBranchNode(node);
}
