#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;

namespace StarBreaker.Tools.SbCli;

public sealed class ParsedCommand
{
        public string Command { get; set; } = string.Empty;
        public List<string> Positionals { get; } = new();
        public QueryScope Scope { get; set; } = QueryScope.All;
        public bool HasExplicitScope { get; set; }
        public int Limit { get; set; } = CompactFormatter.DefaultLimit;
        public bool HasExplicitLimit { get; set; }
        public string? KindValue { get; set; }
        public string? RepoRoot { get; set; }
        public string? SocketPath { get; set; }
        public string? MemoryFile { get; set; }
        public string? MemoryHead { get; set; }
        public bool Worktree { get; set; }
        public bool KeepDrafts { get; set; }
        public bool StrictExit { get; set; }
        public bool NoDiag { get; set; }
        public bool NoLint { get; set; }
        public bool NoDaemon { get; set; }
        public bool Foreground { get; set; }
        public int? IdleSeconds { get; set; }
        public long? ExpectRev { get; set; }
        public string? Error { get; set; }
}

public static partial class Program
{
        public static int Main(string[] args) => Run(args, Console.In, Console.Out, Console.Error);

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
                        return DispatchCommand(args, parsed, stdin, stdout, stderr, hostOverride);
                }
                catch (Microsoft.EntityFrameworkCore.DbUpdateException ex)
                {
                        stderr.WriteLine(ex.GetBaseException().Message);
                        return 1;
                }
                catch (Exception ex) when (ex is IOException or InvalidOperationException or Microsoft.Data.Sqlite.SqliteException or UnauthorizedAccessException)
                {
                        stderr.WriteLine(ex.Message);
                        return 1;
                }
        }

        public static int DispatchCommand(
                string[] rawArgs,
                ParsedCommand parsed,
                TextReader stdin,
                TextWriter stdout,
                TextWriter stderr,
                RoslynWorkspaceHost? hostOverride
        )
        {
                if (string.Equals(parsed.Command, CliNames.Daemon, StringComparison.OrdinalIgnoreCase))
                        return RunDaemonCommand(parsed, stdout, stderr);

                if (string.Equals(parsed.Command, CliNames.Apply, StringComparison.OrdinalIgnoreCase))
                        return RunRecordedApply(rawArgs, parsed, stdout, stderr, hostOverride);

                if (parsed.Command == CliNames.Memory)
                        return FailureMemory.Execute(ResolveApplyRepoRoot(parsed, hostOverride), parsed, stdout, stderr);

                if (!IsQueryCommand(parsed.Command))
                        return WriteCommandError(stderr, $"Unknown command '{parsed.Command}'.");

                return RunQueryCommand(rawArgs, parsed, stdin, stdout, stderr, hostOverride);
        }

        public static int ExecuteDaemonPayload(
                RoslynWorkspaceHost host,
                string[] args,
                string stdinText,
                TextWriter stdout,
                TextWriter stderr
        )
        {
                ArgumentNullException.ThrowIfNull(host);
                ArgumentNullException.ThrowIfNull(args);
                ArgumentNullException.ThrowIfNull(stdout);
                ArgumentNullException.ThrowIfNull(stderr);

                if (args.Length == 0)
                        return WriteCommandError(stderr, "Empty daemon command.");

                ParsedCommand parsed = ParseArguments(args, QueryScope.All);
                if (parsed.Error is not null)
                        return WriteCommandError(stderr, parsed.Error);

                try
                {
                        if (string.Equals(parsed.Command, CliNames.Batch, StringComparison.OrdinalIgnoreCase))
                        {
                                using var reader = new StringReader(stdinText);
                                return ExecuteBatch(host, parsed, reader, stdout, stderr);
                        }

                        return ExecuteSingleCommand(host, parsed, stdout, stderr);
                }
                catch (Exception ex) when (ex is IOException or InvalidOperationException or Microsoft.Data.Sqlite.SqliteException or UnauthorizedAccessException)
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
                                continue;

                        int lineCode = ExecuteBatchLine(host, batchCommand, trimmed, stdout, stderr);
                        if (lineCode != 0 && exitCode == 0)
                                exitCode = lineCode;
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
                        return 0;

                ParsedCommand parsed = ParseArguments(tokens, batchCommand.Scope);
                if (parsed.Error is not null)
                {
                        stderr.WriteLine($"[{line}] {parsed.Error}");
                        return 2;
                }

                if (string.Equals(parsed.Command, CliNames.Batch, StringComparison.OrdinalIgnoreCase))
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
                if (!QueryHandlers.TryGetValue(parsed.Command, out var handler))
                        return WriteCommandError(stderr, $"Unknown command '{parsed.Command}'.");

                return handler(new SymbolQueryEngine(host), parsed, stdout, stderr);
        }

        public delegate int QueryHandler(SymbolQueryEngine engine, ParsedCommand parsed, TextWriter stdout, TextWriter stderr);

        public static readonly IReadOnlyDictionary<string, QueryHandler> QueryHandlers = new Dictionary<string, QueryHandler>(StringComparer.Ordinal)
        {
                [CliNames.Query] = (engine, parsed, stdout, stderr) => engine.QueryExamples(parsed, stdout, stderr),
                [CliNames.Def] = RunDef,
                [CliNames.Refs] = RunRefs,
                [CliNames.Instances] = RunInstances,
                [CliNames.Members] = RunMembers,
                [CliNames.Show] = RunShow,
                [CliNames.Diag] = (engine, parsed, stdout, _) => RunDiag(engine, parsed, stdout),
        };

        public static int RunDef(SymbolQueryEngine engine, ParsedCommand parsed, TextWriter stdout, TextWriter stderr)
        {
                if (parsed.Positionals.Count < 1)
                        return WriteCommandError(stderr, "Usage: sb def <Symbol> [--scope game|tests|all] [--limit 30]");

                List<QueryHit> hits = engine.QueryDefinitions(parsed.Positionals[0], parsed.Scope);
                stdout.Write(CompactFormatter.FormatHits(hits, parsed.Limit));
                return 0;
        }

        public static int RunRefs(SymbolQueryEngine engine, ParsedCommand parsed, TextWriter stdout, TextWriter stderr)
        {
                if (parsed.Positionals.Count < 1)
                        return WriteCommandError(stderr, "Usage: sb refs <Symbol> [--kind all|call|type|read|write] [--scope game|tests|all] [--limit 30]");

                if (!TryParseRefKind(parsed.KindValue, out RefKindFilter kindFilter))
                        return WriteCommandError(stderr, $"Invalid refs --kind '{parsed.KindValue}'. Expected: all|call|type|read|write.");

                List<QueryHit> hits = engine.QueryReferences(parsed.Positionals[0], kindFilter, parsed.Scope);
                stdout.Write(CompactFormatter.FormatHits(hits, parsed.Limit));
                return 0;
        }

        public static int RunInstances(SymbolQueryEngine engine, ParsedCommand parsed, TextWriter stdout, TextWriter stderr)
        {
                if (parsed.Positionals.Count < 1)
                        return WriteCommandError(stderr, "Usage: sb instances <TypeName> [--scope game|tests|all] [--limit 30]");

                List<QueryHit> hits = engine.QueryInstances(parsed.Positionals[0], parsed.Scope);
                stdout.Write(CompactFormatter.FormatHits(hits, parsed.Limit));
                return 0;
        }

        public static int RunMembers(SymbolQueryEngine engine, ParsedCommand parsed, TextWriter stdout, TextWriter stderr)
        {
                if (parsed.Positionals.Count < 1)
                        return WriteCommandError(stderr, "Usage: sb members <TypeName> [--kind all|method|field|prop] [--scope game|tests|all] [--limit 30]");

                if (!TryParseMemberKind(parsed.KindValue, out MemberKindFilter kindFilter))
                        return WriteCommandError(stderr, $"Invalid members --kind '{parsed.KindValue}'. Expected: all|method|field|prop.");

                List<QueryHit> hits = engine.QueryMembers(parsed.Positionals[0], kindFilter, parsed.Scope);
                stdout.Write(CompactFormatter.FormatHits(hits, parsed.Limit));
                return 0;
        }

        public static int RunShow(SymbolQueryEngine engine, ParsedCommand parsed, TextWriter stdout, TextWriter stderr)
        {
                if (parsed.Positionals.Count < 1)
                        return WriteCommandError(stderr, "Usage: sb show <Symbol> [fileFilter] [--scope game|tests|all] [--limit N]");

                string? fileFilter = parsed.Positionals.Count > 1 ? parsed.Positionals[1] : null;
                List<ShowDeclaration> declarations = engine.QueryShow(parsed.Positionals[0], fileFilter, parsed.Scope);
                stdout.Write(SymbolQueryEngine.FormatShowResult(declarations, parsed.Positionals[0], parsed.Limit, parsed.HasExplicitLimit));
                return 0;
        }

        public static int RunDiag(SymbolQueryEngine engine, ParsedCommand parsed, TextWriter stdout)
        {
                List<DiagnosticHit> diagnostics = engine.QueryDiagnostics(
                        parsed.Positionals,
                        parsed.Scope,
                        includeLint: !parsed.NoLint
                );
                string formatted = CompactFormatter.FormatDiagnostics(diagnostics, parsed.Limit);
                if (formatted.Length > 0)
                        stdout.Write(formatted);

                return diagnostics.Any(d => d.Severity == DiagnosticSeverity.Error) ? 1 : 0;
        }

        public static void WriteUsage(TextWriter stdout)
        {
                stdout.WriteLine("Usage: sb <command> [args] [options]");
                stdout.WriteLine("Commands:");
                stdout.WriteLine("  def <Symbol> [--scope game|tests|all] [--limit 30] [--no-daemon]");
                stdout.WriteLine("  refs <Symbol> [--kind all|call|type|read|write] [--scope game|tests|all] [--limit 30] [--no-daemon]");
                stdout.WriteLine("  instances <TypeName> [--scope game|tests|all] [--limit 30] [--no-daemon]");
                stdout.WriteLine("  members <TypeName> [--kind all|method|field|prop] [--scope game|tests|all] [--limit 30] [--no-daemon]");
                stdout.WriteLine("  show <Symbol> [fileFilter] [--scope game|tests|all] [--limit N] [--no-daemon]");
                stdout.WriteLine("  diag [file...] [--scope game|tests|all] [--limit 30] [--no-lint] [--no-daemon]");
                stdout.WriteLine("  batch [--scope game|tests|all] [--no-daemon]");
                stdout.WriteLine("  query <keyword> [--limit N]  Find test usages and source locations");
                stdout.WriteLine("  memory query [keyword] [--file path] [--head hash] [--limit N]");
                stdout.WriteLine("  memory show <repair-id>  Print recorded Git diff");
                stdout.WriteLine("  memory resolve <id> <summary>");
                stdout.WriteLine("  apply <draft-file-or-dir...> [--worktree] [--keep-drafts] [--strict-exit] [--no-diag] [--no-lint] [--no-daemon]");
                stdout.WriteLine("  daemon <start|stop|status> [--idle-seconds N | --idle-minutes N] [--foreground] [--socket path]");
        }
}
