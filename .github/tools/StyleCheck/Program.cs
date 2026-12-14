#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using StarBreaker.Tools.SbLint;

namespace StarBreaker.Tools.StyleCheck;

public readonly record struct StyleViolation(
        string FilePath,
        int Line,
        string RuleId,
        string Message,
        LintSeverity Severity = LintSeverity.Error
);

public static class Program
{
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

                int errorCount = 0;
                int warningCount = 0;
                foreach (StyleViolation violation in violations)
                {
                        if (violation.Severity == LintSeverity.Warning)
                        {
                                Console.WriteLine($"{violation.FilePath}({violation.Line}): warning {violation.RuleId}: {violation.Message}");
                                warningCount++;
                                continue;
                        }

                        Console.Error.WriteLine($"{violation.FilePath}({violation.Line}): error {violation.RuleId}: {violation.Message}");
                        errorCount++;
                }

                Console.WriteLine($"Checked {files.Count} files ({errorCount} errors, {warningCount} warnings).");
                return errorCount > 0 ? 1 : 0;
        }

        public static List<string> CollectFiles(IEnumerable<string> targets) =>
                LintRunner.CollectCsFiles(targets);

        public static IEnumerable<string> EnumerateCsFiles(string root) =>
                LintRunner.EnumerateCsFiles(root);

        public static IReadOnlyList<StyleViolation> CheckFile(string filePath) =>
                CheckSourceText(File.ReadAllText(filePath), filePath);

        public static IReadOnlyList<StyleViolation> CheckSourceText(string source, string filePath = "<memory>")
        {
                return LintRunner.CheckStyleAndConventions(source, filePath)
                        .Select(static d => new StyleViolation(d.FilePath, d.Line, d.RuleId, d.Message, d.Severity))
                        .ToList();
        }
}
