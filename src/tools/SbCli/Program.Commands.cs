#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;

namespace StarBreaker.Tools.SbCli;

public static partial class Program
{
        public static int RunQueryCommand(
                string[] rawArgs,
                ParsedCommand parsed,
                TextReader stdin,
                TextWriter stdout,
                TextWriter stderr,
                RoslynWorkspaceHost? hostOverride
        )
        {
                if (hostOverride is not null)
                        return RunQueryInProcess(hostOverride, parsed, stdin, stdout, stderr);

                string? bufferedStdin = string.Equals(parsed.Command, CliNames.Batch, StringComparison.OrdinalIgnoreCase)
                        ? stdin.ReadToEnd()
                        : null;

                if (!parsed.NoDaemon && TryExecuteQueryViaDaemon(rawArgs, parsed, bufferedStdin, stdout, stderr, out int daemonExit))
                        return daemonExit;

                RoslynWorkspaceHost host = RoslynWorkspaceHost.CreateFromDisk(parsed.RepoRoot);
                using var effectiveStdin = new StringReader(bufferedStdin ?? string.Empty);
                return RunQueryInProcess(host, parsed, effectiveStdin, stdout, stderr);
        }

        public static int RunQueryInProcess(
                RoslynWorkspaceHost host,
                ParsedCommand parsed,
                TextReader stdin,
                TextWriter stdout,
                TextWriter stderr
        )
        {
                if (parsed.ExpectRev.HasValue && parsed.ExpectRev.Value != host.Revision)
                        stdout.WriteLine("[stale]");

                if (string.Equals(parsed.Command, CliNames.Batch, StringComparison.OrdinalIgnoreCase))
                        return ExecuteBatch(host, parsed, stdin, stdout, stderr);

                return ExecuteSingleCommand(host, parsed, stdout, stderr);
        }

        public static bool TryExecuteQueryViaDaemon(
                string[] rawArgs,
                ParsedCommand parsed,
                string? bufferedStdin,
                TextWriter stdout,
                TextWriter stderr,
                out int exitCode
        )
        {
                string repoRoot = ResolveRepoRoot(parsed.RepoRoot);
                string socketPath = DaemonProtocol.ResolveSocketPath(repoRoot, parsed.SocketPath);
                int idleSeconds = parsed.IdleSeconds ?? DaemonProtocol.DefaultIdleSeconds;

                DaemonResponse? response = DaemonClient.TryExecute(
                        repoRoot,
                        socketPath,
                        rawArgs,
                        bufferedStdin,
                        parsed.ExpectRev,
                        forceRefreshPaths: null,
                        idleSeconds: idleSeconds
                );
                if (response is null)
                {
                        exitCode = 0;
                        return false;
                }

                if (response.Stdout.Length > 0)
                        stdout.Write(response.Stdout);

                if (response.Stderr.Length > 0)
                        stderr.Write(response.Stderr);

                exitCode = response.ExitCode;
                return true;
        }

        public static int RunRecordedApply(
                string[] args, ParsedCommand parsed, TextWriter stdout, TextWriter stderr, RoslynWorkspaceHost? host
        )
        {
                string root = ResolveApplyRepoRoot(parsed, host);
                using var output = new StringWriter(CultureInfo.InvariantCulture);
                using var errors = new StringWriter(CultureInfo.InvariantCulture);
                int code;
                try
                {
                        code = RunApplyCommand(parsed, output, errors, host);
                }
                catch (Exception ex) when (ex is IOException or InvalidOperationException or UnauthorizedAccessException)
                {
                        errors.WriteLine(ex.Message);
                        code = 1;
                }

                stdout.Write(output.ToString());
                stderr.Write(errors.ToString());
                if (code != 0)
                        FailureMemory.Record(root, args, errors.ToString() + output.ToString(), stderr);

                return code == 1 && !parsed.StrictExit && errors.GetStringBuilder().Length == 0 && output.GetStringBuilder().Length > 0 ? 0 : code;
        }

        public static int RunApplyCommand(
                ParsedCommand parsed,
                TextWriter stdout,
                TextWriter stderr,
                RoslynWorkspaceHost? hostOverride
        )
        {
                if (parsed.Positionals.Count == 0)
                {
                        return WriteCommandError(
                                stderr,
                                "Usage: sb apply <draft-file-or-dir...> [--worktree] [--keep-drafts] [--strict-exit] [--no-diag] [--no-lint] [--no-daemon]"
                        );
                }

                string repoRoot = ResolveApplyRepoRoot(parsed, hostOverride);
                string? branch = parsed.Worktree ? null : BatchGit.Branch(repoRoot);
                string baseline = branch is null ? string.Empty : BatchGit.Run(repoRoot, "rev-parse", "HEAD");
                var options = new DraftApplyOptions
                {
                        RepoRoot = repoRoot,
                        UseWorktree = parsed.Worktree,
                        KeepDrafts = parsed.KeepDrafts || branch is not null,
                };
                DraftApplyResult applyResult = DraftEditApplier.Apply(parsed.Positionals, options);
                if (!applyResult.Success)
                {
                        foreach (string error in applyResult.Errors)
                        {
                                stderr.WriteLine(error);
                        }

                        return 2;
                }

                if (branch is not null)
                {
                        try
                        {
                                BatchGit.Commit(repoRoot, branch, baseline, applyResult);
                        }
                        catch (IOException ex)
                        {
                                stderr.WriteLine($"ERR files written, commit failed; inspect git status before retrying: {ex.Message}");
                                return 1;
                        }
                }

                if (branch is not null && !parsed.KeepDrafts)
                        DraftEditApplier.DeleteDrafts(applyResult);

                if (parsed.NoDiag)
                        return 0;

                return RunPostApplyDiagnostics(repoRoot, parsed, applyResult, stdout, stderr, hostOverride);
        }

        public static int RunPostApplyDiagnostics(
                string repoRoot,
                ParsedCommand parsed,
                DraftApplyResult applyResult,
                TextWriter stdout,
                TextWriter stderr,
                RoslynWorkspaceHost? hostOverride
        )
        {
                List<string> csRelativePaths = applyResult.AppliedTargetRelativePaths
                        .Where(IsCSharpPath)
                        .ToList();
                if (csRelativePaths.Count == 0)
                        return 0;

                List<string> csFullPaths = applyResult.AppliedTargetFullPaths
                        .Where(IsCSharpPath)
                        .ToList();
                QueryScope diagScope = ResolveApplyDiagScope(parsed, csRelativePaths);

                if (hostOverride is not null)
                {
                        hostOverride.RefreshFromDisk(csFullPaths);
                        return ExecuteInProcessApplyDiag(hostOverride, csRelativePaths, diagScope, parsed, stdout);
                }

                if (
                        !parsed.NoDaemon
                        && TryRunApplyDiagViaDaemon(repoRoot, parsed, csRelativePaths, csFullPaths, diagScope, stdout, stderr, out int daemonExit)
                )
                {
                        return daemonExit;
                }

                RoslynWorkspaceHost host = RoslynWorkspaceHost.CreateFromDisk(repoRoot);
                return ExecuteInProcessApplyDiag(host, csRelativePaths, diagScope, parsed, stdout);
        }

        public static bool TryRunApplyDiagViaDaemon(
                string repoRoot,
                ParsedCommand parsed,
                IReadOnlyList<string> csRelativePaths,
                IReadOnlyList<string> csFullPaths,
                QueryScope diagScope,
                TextWriter stdout,
                TextWriter stderr,
                out int exitCode
        )
        {
                string socketPath = DaemonProtocol.ResolveSocketPath(repoRoot, parsed.SocketPath);
                int idleSeconds = parsed.IdleSeconds ?? DaemonProtocol.DefaultIdleSeconds;
                string[] diagArgs = BuildDiagArgs(csRelativePaths, diagScope, parsed.Limit, parsed.NoLint);

                DaemonResponse? response = DaemonClient.TryExecute(
                        repoRoot,
                        socketPath,
                        diagArgs,
                        stdinText: null,
                        expectRev: null,
                        forceRefreshPaths: csFullPaths.ToArray(),
                        idleSeconds: idleSeconds
                );
                if (response is null)
                {
                        exitCode = 0;
                        return false;
                }

                if (response.Stdout.Length > 0)
                        stdout.Write(response.Stdout);

                if (response.Stderr.Length > 0)
                        stderr.Write(response.Stderr);

                exitCode = response.ExitCode;
                return true;
        }

        public static int ExecuteInProcessApplyDiag(
                RoslynWorkspaceHost host,
                IReadOnlyList<string> csRelativePaths,
                QueryScope diagScope,
                ParsedCommand parsed,
                TextWriter stdout
        )
        {
                var engine = new SymbolQueryEngine(host);
                List<DiagnosticHit> diagnostics = engine.QueryDiagnostics(
                        csRelativePaths,
                        diagScope,
                        includeLint: !parsed.NoLint
                );
                string formatted = CompactFormatter.FormatDiagnostics(diagnostics, parsed.Limit);
                if (formatted.Length > 0)
                        stdout.Write(formatted);

                bool hasErrors = diagnostics.Any(d => d.Severity == DiagnosticSeverity.Error);
                return hasErrors ? 1 : 0;
        }

        public static int RunDaemonCommand(ParsedCommand parsed, TextWriter stdout, TextWriter stderr)
        {
                if (parsed.Positionals.Count < 1)
                {
                        return WriteCommandError(
                                stderr,
                                "Usage: sb daemon <start|stop|status> [--idle-seconds N | --idle-minutes N] [--foreground] [--socket path]"
                        );
                }

                string subCommand = parsed.Positionals[0].ToLowerInvariant();
                string repoRoot = ResolveRepoRoot(parsed.RepoRoot);
                string socketPath = DaemonProtocol.ResolveSocketPath(repoRoot, parsed.SocketPath);

                if (subCommand == CliNames.Start)
                        return RunDaemonStart(repoRoot, socketPath, parsed, stdout, stderr);

                if (subCommand == CliNames.Stop)
                        return RunDaemonStop(socketPath, stdout);

                if (subCommand == CliNames.Status)
                        return RunDaemonStatus(socketPath, stdout);

                return WriteCommandError(stderr, $"Unknown daemon subcommand '{subCommand}'. Expected: start|stop|status.");
        }

        public static int RunDaemonStart(
                string repoRoot,
                string socketPath,
                ParsedCommand parsed,
                TextWriter stdout,
                TextWriter stderr
        )
        {
                int idleSeconds = parsed.IdleSeconds ?? DaemonProtocol.DefaultIdleSeconds;
                if (parsed.Foreground)
                        return DaemonServer.RunForeground(repoRoot, socketPath, idleSeconds);

                DaemonResponse? status = DaemonClient.EnsureRunning(repoRoot, socketPath, idleSeconds);
                if (status is null)
                {
                        stderr.WriteLine($"Failed to start daemon at '{socketPath}'.");
                        return 1;
                }

                stdout.WriteLine(DaemonProtocol.FormatStatusLine(status));
                return 0;
        }

        public static int RunDaemonStop(string socketPath, TextWriter stdout)
        {
                bool stopped = DaemonClient.Stop(socketPath);
                stdout.WriteLine(stopped ? "stopped" : "not running");
                return 0;
        }

        public static int RunDaemonStatus(string socketPath, TextWriter stdout)
        {
                DaemonResponse? status = DaemonClient.GetStatus(socketPath);
                if (status is null)
                {
                        stdout.WriteLine("stopped");
                        return 0;
                }

                stdout.WriteLine(DaemonProtocol.FormatStatusLine(status));
                return 0;
        }

        public static string ResolveApplyRepoRoot(ParsedCommand parsed, RoslynWorkspaceHost? hostOverride)
        {
                if (!string.IsNullOrWhiteSpace(parsed.RepoRoot))
                        return Path.GetFullPath(parsed.RepoRoot);

                if (hostOverride is not null && !string.IsNullOrWhiteSpace(hostOverride.RepoRoot))
                        return hostOverride.RepoRoot;

                return ProjectMetadataLoader.FindRepoRoot();
        }

        public static string ResolveRepoRoot(string? repoRootOverride)
        {
                return string.IsNullOrWhiteSpace(repoRootOverride)
                        ? ProjectMetadataLoader.FindRepoRoot()
                        : Path.GetFullPath(repoRootOverride);
        }

        public static QueryScope ResolveApplyDiagScope(ParsedCommand parsed, IReadOnlyList<string> csRelativePaths)
        {
                if (parsed.HasExplicitScope)
                        return parsed.Scope;

                bool allGame = csRelativePaths.All(p => p.StartsWith("src/game/", StringComparison.OrdinalIgnoreCase));
                if (allGame)
                        return QueryScope.Game;

                bool allTests = csRelativePaths.All(p => p.StartsWith("src/tests/", StringComparison.OrdinalIgnoreCase));
                if (allTests)
                        return QueryScope.Tests;

                return QueryScope.All;
        }

        public static string[] BuildDiagArgs(
                IReadOnlyList<string> csRelativePaths,
                QueryScope scope,
                int limit,
                bool noLint = false
        )
        {
                var args = new List<string>(csRelativePaths.Count + 6)
                {
                        CliNames.Diag,
                };
                args.AddRange(csRelativePaths);
                args.Add(CliNames.Scope);
                args.Add(FormatScopeName(scope));
                args.Add(CliNames.Limit);
                args.Add(limit.ToString(CultureInfo.InvariantCulture));
                if (noLint)
                        args.Add(CliNames.NoLint);

                return args.ToArray();
        }

        public static string FormatScopeName(QueryScope scope)
        {
                return scope switch
                {
                        QueryScope.Game => "game",
                        QueryScope.Tests => "tests",
                        _ => "all",
                };
        }

        public static bool IsCSharpPath(string path) => path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase);
}
