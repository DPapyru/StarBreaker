#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;

namespace StarBreaker.Tools.SbCli;

public sealed class ParsedCommand
{
        public string Command { get; set; } = string.Empty;
        public List<string> Positionals { get; } = new();
        public QueryScope Scope { get; set; } = QueryScope.All;
        public bool HasExplicitScope { get; set; }
        public int Limit { get; set; } = CompactFormatter.DefaultLimit;
        public string? KindValue { get; set; }
        public string? RepoRoot { get; set; }
        public string? Error { get; set; }
}

public static class Program
{
        public static int Main(string[] args)
        {
                return Run(args, Console.In, Console.Out, Console.Error);
        }

        public static int Run(
                string[] args,
                TextReader stdin,
                TextWriter stdout,
                TextWriter stderr,
                RoslynWorkspaceHost? hostOverride = null
        )
        {
                ArgumentNullException.ThrowIfNull(args);
                ArgumentNullException.ThrowIfNull(stdin);
                ArgumentNullException.ThrowIfNull(stdout);
                ArgumentNullException.ThrowIfNull(stderr);

                if (args.Length == 0 || IsHelpArg(args[0]))
                {
                        WriteUsage(stdout);
                        return 0;
                }

                ParsedCommand parsed = ParseArguments(args, QueryScope.All);
                if (parsed.Error is not null)
                {
                        stderr.WriteLine(parsed.Error);
                        return 2;
                }

                try
                {
                        RoslynWorkspaceHost host = hostOverride ?? RoslynWorkspaceHost.CreateFromDisk(parsed.RepoRoot);
                        if (string.Equals(parsed.Command, "batch", StringComparison.OrdinalIgnoreCase))
                        {
                                return ExecuteBatch(host, parsed, stdin, stdout, stderr);
                        }

                        return ExecuteSingleCommand(host, parsed, stdout, stderr);
                }
                catch (Exception ex) when (ex is IOException or InvalidOperationException or DirectoryNotFoundException)
                {
                        stderr.WriteLine(ex.Message);
                        return 1;
                }
        }

        public static int ExecuteBatch(
                RoslynWorkspaceHost host,
                ParsedCommand batchCommand,
                TextReader stdin,
                TextWriter stdout,
                TextWriter stderr
        )
        {
                ArgumentNullException.ThrowIfNull(host);
                ArgumentNullException.ThrowIfNull(batchCommand);
                ArgumentNullException.ThrowIfNull(stdin);
                ArgumentNullException.ThrowIfNull(stdout);
                ArgumentNullException.ThrowIfNull(stderr);

                int exitCode = 0;
                string? rawLine;
                while ((rawLine = stdin.ReadLine()) is not null)
                {
                        string trimmed = rawLine.Trim();
                        if (trimmed.Length == 0 || trimmed.StartsWith('#'))
                        {
                                continue;
                        }

                        int lineCode = ExecuteBatchLine(host, batchCommand, trimmed, stdout, stderr);
                        if (lineCode != 0 && exitCode == 0)
                        {
                                exitCode = lineCode;
                        }
                }

                return exitCode;
        }

        public static int ExecuteBatchLine(
                RoslynWorkspaceHost host,
                ParsedCommand batchCommand,
                string line,
                TextWriter stdout,
                TextWriter stderr
        )
        {
                string[] tokens = SplitCommandLine(line);
                if (tokens.Length == 0)
                {
                        return 0;
                }

                ParsedCommand parsed = ParseArguments(tokens, batchCommand.Scope);
                if (parsed.Error is not null)
                {
                        stderr.WriteLine($"[{line}] {parsed.Error}");
                        return 2;
                }

                if (string.Equals(parsed.Command, "batch", StringComparison.OrdinalIgnoreCase))
                {
                        stderr.WriteLine("Nested batch command is not supported.");
                        return 2;
                }

                stdout.WriteLine($"=== {line} ===");
                return ExecuteSingleCommand(host, parsed, stdout, stderr);
        }

        public static int ExecuteSingleCommand(
                RoslynWorkspaceHost host,
                ParsedCommand parsed,
                TextWriter stdout,
                TextWriter stderr
        )
        {
                var engine = new SymbolQueryEngine(host);
                return parsed.Command switch
                {
                        "def" => RunDef(engine, parsed, stdout, stderr),
                        "refs" => RunRefs(engine, parsed, stdout, stderr),
                        "instances" => RunInstances(engine, parsed, stdout, stderr),
                        "members" => RunMembers(engine, parsed, stdout, stderr),
                        "diag" => RunDiag(engine, parsed, stdout),
                        _ => WriteCommandError(stderr, $"Unknown command '{parsed.Command}'."),
                };
        }

        public static int RunDef(SymbolQueryEngine engine, ParsedCommand parsed, TextWriter stdout, TextWriter stderr)
        {
                if (parsed.Positionals.Count < 1)
                {
                        return WriteCommandError(stderr, "Usage: sb def <Symbol> [--scope game|tests|all] [--limit 30]");
                }

                List<QueryHit> hits = engine.QueryDefinitions(parsed.Positionals[0], parsed.Scope);
                stdout.Write(CompactFormatter.FormatHits(hits, parsed.Limit));
                return 0;
        }

        public static int RunRefs(SymbolQueryEngine engine, ParsedCommand parsed, TextWriter stdout, TextWriter stderr)
        {
                if (parsed.Positionals.Count < 1)
                {
                        return WriteCommandError(stderr, "Usage: sb refs <Symbol> [--kind all|call|type|read|write] [--scope game|tests|all] [--limit 30]");
                }

                if (!TryParseRefKind(parsed.KindValue, out RefKindFilter kindFilter))
                {
                        return WriteCommandError(stderr, $"Invalid refs --kind '{parsed.KindValue}'. Expected: all|call|type|read|write.");
                }

                List<QueryHit> hits = engine.QueryReferences(parsed.Positionals[0], kindFilter, parsed.Scope);
                stdout.Write(CompactFormatter.FormatHits(hits, parsed.Limit));
                return 0;
        }

        public static int RunInstances(SymbolQueryEngine engine, ParsedCommand parsed, TextWriter stdout, TextWriter stderr)
        {
                if (parsed.Positionals.Count < 1)
                {
                        return WriteCommandError(stderr, "Usage: sb instances <TypeName> [--scope game|tests|all] [--limit 30]");
                }

                List<QueryHit> hits = engine.QueryInstances(parsed.Positionals[0], parsed.Scope);
                stdout.Write(CompactFormatter.FormatHits(hits, parsed.Limit));
                return 0;
        }

        public static int RunMembers(SymbolQueryEngine engine, ParsedCommand parsed, TextWriter stdout, TextWriter stderr)
        {
                if (parsed.Positionals.Count < 1)
                {
                        return WriteCommandError(stderr, "Usage: sb members <TypeName> [--kind all|method|field|prop] [--scope game|tests|all] [--limit 30]");
                }

                if (!TryParseMemberKind(parsed.KindValue, out MemberKindFilter kindFilter))
                {
                        return WriteCommandError(stderr, $"Invalid members --kind '{parsed.KindValue}'. Expected: all|method|field|prop.");
                }

                List<QueryHit> hits = engine.QueryMembers(parsed.Positionals[0], kindFilter, parsed.Scope);
                stdout.Write(CompactFormatter.FormatHits(hits, parsed.Limit));
                return 0;
        }

        public static int RunDiag(SymbolQueryEngine engine, ParsedCommand parsed, TextWriter stdout)
        {
                List<DiagnosticHit> diagnostics = engine.QueryDiagnostics(parsed.Positionals, parsed.Scope);
                string formatted = CompactFormatter.FormatDiagnostics(diagnostics, parsed.Limit);
                if (formatted.Length > 0)
                {
                        stdout.Write(formatted);
                }

                return diagnostics.Any(d => d.Severity == DiagnosticSeverity.Error) ? 1 : 0;
        }

        public static ParsedCommand ParseArguments(string[] args, QueryScope defaultScope)
        {
                var parsed = new ParsedCommand
                {
                        Command = args[0].ToLowerInvariant(),
                        Scope = defaultScope,
                };

                for (int i = 1; i < args.Length; ++i)
                {
                        if (!TryConsumeOption(args, ref i, parsed))
                        {
                                parsed.Positionals.Add(args[i]);
                        }

                        if (parsed.Error is not null)
                        {
                                return parsed;
                        }
                }

                return parsed;
        }

        public static bool TryConsumeOption(string[] args, ref int index, ParsedCommand parsed)
        {
                string token = args[index];
                if (!token.StartsWith("--", StringComparison.Ordinal))
                {
                        return false;
                }

                if (index + 1 >= args.Length)
                {
                        parsed.Error = $"Missing value for option '{token}'.";
                        return true;
                }

                string value = args[++index];
                ApplyOptionValue(token, value, parsed);
                return true;
        }

        public static void ApplyOptionValue(string option, string value, ParsedCommand parsed)
        {
                if (option == "--scope")
                {
                        if (!TryParseScope(value, out QueryScope scope))
                        {
                                parsed.Error = $"Invalid --scope '{value}'. Expected: game|tests|all.";
                                return;
                        }

                        parsed.Scope = scope;
                        parsed.HasExplicitScope = true;
                        return;
                }

                if (option == "--limit")
                {
                        if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int limit) || limit <= 0)
                        {
                                parsed.Error = $"Invalid --limit '{value}'. Expected a positive integer.";
                                return;
                        }

                        parsed.Limit = limit;
                        return;
                }

                ApplySecondaryOptionValue(option, value, parsed);
        }

        public static void ApplySecondaryOptionValue(string option, string value, ParsedCommand parsed)
        {
                if (option == "--kind")
                {
                        parsed.KindValue = value;
                        return;
                }

                if (option == "--repo")
                {
                        parsed.RepoRoot = value;
                        return;
                }

                parsed.Error = $"Unknown option '{option}'.";
        }

        public static bool TryParseScope(string value, out QueryScope scope)
        {
                if (string.Equals(value, "game", StringComparison.OrdinalIgnoreCase))
                {
                        scope = QueryScope.Game;
                        return true;
                }

                if (string.Equals(value, "tests", StringComparison.OrdinalIgnoreCase))
                {
                        scope = QueryScope.Tests;
                        return true;
                }

                if (string.Equals(value, "all", StringComparison.OrdinalIgnoreCase))
                {
                        scope = QueryScope.All;
                        return true;
                }

                scope = QueryScope.All;
                return false;
        }

        public static bool TryParseRefKind(string? value, out RefKindFilter kind)
        {
                if (string.IsNullOrWhiteSpace(value) || string.Equals(value, "all", StringComparison.OrdinalIgnoreCase))
                {
                        kind = RefKindFilter.All;
                        return true;
                }

                kind = value.ToLowerInvariant() switch
                {
                        "call" => RefKindFilter.Call,
                        "type" => RefKindFilter.Type,
                        "read" => RefKindFilter.Read,
                        "write" => RefKindFilter.Write,
                        _ => (RefKindFilter)(-1),
                };
                return (int)kind >= 0;
        }

        public static bool TryParseMemberKind(string? value, out MemberKindFilter kind)
        {
                if (string.IsNullOrWhiteSpace(value) || string.Equals(value, "all", StringComparison.OrdinalIgnoreCase))
                {
                        kind = MemberKindFilter.All;
                        return true;
                }

                kind = value.ToLowerInvariant() switch
                {
                        "method" => MemberKindFilter.Method,
                        "field" => MemberKindFilter.Field,
                        "prop" => MemberKindFilter.Prop,
                        _ => (MemberKindFilter)(-1),
                };
                return (int)kind >= 0;
        }

        public static string[] SplitCommandLine(string line)
        {
                var tokens = new List<string>();
                var current = new StringBuilder();
                char quote = '\0';

                foreach (char ch in line)
                {
                        ProcessCommandLineChar(ch, ref quote, current, tokens);
                }

                if (current.Length > 0)
                {
                        tokens.Add(current.ToString());
                }

                return tokens.ToArray();
        }

        public static void ProcessCommandLineChar(char ch, ref char quote, StringBuilder current, List<string> tokens)
        {
                if (quote != '\0')
                {
                        if (ch == quote)
                        {
                                quote = '\0';
                                return;
                        }

                        current.Append(ch);
                        return;
                }

                if (ch is '"' or '\'')
                {
                        quote = ch;
                        return;
                }

                if (char.IsWhiteSpace(ch))
                {
                        if (current.Length > 0)
                        {
                                tokens.Add(current.ToString());
                                current.Clear();
                        }

                        return;
                }

                current.Append(ch);
        }

        public static bool IsHelpArg(string arg)
        {
                return arg is "-h" or "--help" or "help";
        }

        public static int WriteCommandError(TextWriter stderr, string message)
        {
                stderr.WriteLine(message);
                return 2;
        }

        public static void WriteUsage(TextWriter stdout)
        {
                stdout.WriteLine("Usage: sb <command> [args] [options]");
                stdout.WriteLine("Commands:");
                stdout.WriteLine("  def <Symbol> [--scope game|tests|all] [--limit 30]");
                stdout.WriteLine("  refs <Symbol> [--kind all|call|type|read|write] [--scope game|tests|all] [--limit 30]");
                stdout.WriteLine("  instances <TypeName> [--scope game|tests|all] [--limit 30]");
                stdout.WriteLine("  members <TypeName> [--kind all|method|field|prop] [--scope game|tests|all] [--limit 30]");
                stdout.WriteLine("  diag [file...] [--scope game|tests|all] [--limit 30]");
                stdout.WriteLine("  batch [--scope game|tests|all]");
        }
}
